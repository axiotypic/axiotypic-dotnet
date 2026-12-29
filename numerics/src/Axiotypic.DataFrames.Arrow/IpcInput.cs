// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;

namespace Axiotypic.DataFrames.Arrow;

// Apache.Arrow rents buffers from lengths in the message and footer and sizes lists from
// FlatBuffers vectors. Check those counts before passing the same bytes to the reader.
// Field numbers follow https://github.com/apache/arrow/tree/main/format (Message, Schema and File).
internal static class IpcInput
{
    private const int MaxBytes = 256 << 20;
    private const int MaxMetadata = 8 << 20;
    private const int MaxMessages = 65536;
    private static ReadOnlySpan<byte> Magic => "ARROW1"u8;

    internal static void Copy(Stream source, MemoryStream buffer, bool file)
    {
        if (file && source.CanSeek && source.Length - source.Position > MaxBytes)
        {
            throw new InvalidDataException("The Arrow file exceeds 256 MiB.");
        }

        if (file && !Take(source, buffer, 8).StartsWith(Magic))
        {
            throw new InvalidDataException("Missing Arrow file signature.");
        }

        var dictionaries = new List<Block>();
        var records = new List<Block>();
        int fields = -1;
        long rows = 0;
        while (true)
        {
            long start = buffer.Length;
            int size = BinaryPrimitives.ReadInt32LittleEndian(Take(source, buffer, 4));
            if (size == -1)
            {
                size = BinaryPrimitives.ReadInt32LittleEndian(Take(source, buffer, 4));
            }

            if (size == 0 && fields >= 0)
            {
                break;
            }

            if (size is <= 0 or > MaxMetadata || dictionaries.Count + records.Count >= MaxMessages)
            {
                throw new InvalidDataException("Invalid Arrow message length or too many messages.");
            }

            var message = Table.Root(Take(source, buffer, size));
            var header = message.Child(2);
            long body = message.Long(3);
            var block = new Block(start, buffer.Length - start, body);
            switch (message.Byte(1))
            {
                case 1 when fields < 0 && body == 0:
                    fields = CheckSchema(header);
                    break;
                case 2 when fields >= 0 && header.Byte(2) == 0:
                    if (CheckBatch(header.Child(1), 1, body) > ArrowFrame.MaxLevels)
                    {
                        throw new InvalidDataException("Too many dictionary levels.");
                    }

                    dictionaries.Add(block);
                    break;
                case 3 when fields >= 0:
                    rows += CheckBatch(header, fields, body);
                    ArrowFrame.CheckSize(fields, rows);
                    records.Add(block);
                    break;
                default:
                    throw new InvalidDataException("Expected a schema, a full dictionary or a record batch.");
            }

            Take(source, buffer, checked((int)body));
        }

        if (file)
        {
            CheckFooter(source, buffer, fields, dictionaries, records);
        }
    }

    private static int CheckSchema(Table schema)
    {
        int count = schema.Count(1, 4, ArrowFrame.MaxFields);
        int budget = MaxMetadata;
        schema.CheckMetadata(2, ref budget);
        var nested = new List<string>();
        for (int i = 0; i < count; i++)
        {
            var field = schema.Element(1, i);
            var name = field.Text(0, ref budget);
            field.CheckMetadata(6, ref budget);
            if (field.Count(5, 4, ArrowFrame.MaxFields) > 0)
            {
                nested.Add($"Field {i} '{System.Text.Json.JsonEncodedText.Encode(name[..Math.Min(name.Length, 128)])}' is nested.");
            }

            if (field.Byte(2) == 10) // Timestamp
            {
                _ = field.Child(3).Text(1, ref budget);
            }
        }

        if (nested.Count > 0)
        {
            throw new InvalidDataException(string.Join(Environment.NewLine, nested));
        }

        return count;
    }

    private static long CheckBatch(Table batch, int fields, long body)
    {
        long length = batch.Long(0);
        ArrowFrame.CheckSize(fields, length);
        if (body is < 0 or > MaxBytes || batch.Has(3) || batch.Has(4)
            || batch.Count(1, 16, ArrowFrame.MaxFields) != fields)
        {
            throw new InvalidDataException("Invalid Arrow batch or unsupported compression or variable buffers.");
        }

        var nodes = batch.Vector(1);
        for (int i = 0; i < fields; i++)
        {
            var node = nodes[(16 * i)..];
            long nulls = BinaryPrimitives.ReadInt64LittleEndian(node[8..]);
            if (BinaryPrimitives.ReadInt64LittleEndian(node) != length || nulls < 0 || nulls > length)
            {
                throw new InvalidDataException("Invalid Arrow field length or null count.");
            }
        }

        int count = batch.Count(2, 16, fields * 3);
        var buffers = batch.Vector(2);
        long end = 0;
        for (int i = 0; i < count; i++)
        {
            var item = buffers[(16 * i)..];
            long offset = BinaryPrimitives.ReadInt64LittleEndian(item);
            long size = BinaryPrimitives.ReadInt64LittleEndian(item[8..]);
            if (offset < end || size < 0 || offset > body - size)
            {
                throw new InvalidDataException("Invalid Arrow buffer range.");
            }

            end = offset + size;
        }

        return length;
    }

    private static void CheckFooter(Stream source, MemoryStream buffer, int fields, List<Block> dictionaries, List<Block> records)
    {
        int start = (int)buffer.Length;
        Span<byte> chunk = stackalloc byte[4096];
        int read;
        while ((read = source.Read(chunk)) > 0)
        {
            if (buffer.Length + read - start > MaxMetadata + 10 || buffer.Length + read > MaxBytes)
            {
                throw new InvalidDataException("The Arrow footer or file exceeds its size limit.");
            }

            buffer.Write(chunk[..read]);
        }

        var data = buffer.GetBuffer().AsSpan(start, (int)buffer.Length - start);
        if (data.Length < 10 || !data.EndsWith(Magic) || BinaryPrimitives.ReadInt32LittleEndian(data[^10..]) != data.Length - 10)
        {
            throw new InvalidDataException("Truncated or invalid Arrow file footer.");
        }

        var footer = Table.Root(data[..^10]);
        if (CheckSchema(footer.Child(1)) != fields)
        {
            throw new InvalidDataException("The file and footer have different field counts.");
        }

        CheckBlocks(footer, 2, dictionaries);
        CheckBlocks(footer, 3, records);
    }

    private readonly record struct Block(long Offset, long Metadata, long Body);

    private static void CheckBlocks(Table footer, int slot, List<Block> blocks)
    {
        if (footer.Count(slot, 24, MaxMessages) != blocks.Count)
        {
            throw new InvalidDataException("Invalid Arrow file block count.");
        }

        var vector = footer.Vector(slot);
        for (int i = 0; i < blocks.Count; i++)
        {
            var block = vector[(24 * i)..];
            if (blocks[i] != new Block(BinaryPrimitives.ReadInt64LittleEndian(block),
                BinaryPrimitives.ReadInt32LittleEndian(block[8..]), BinaryPrimitives.ReadInt64LittleEndian(block[16..])))
            {
                throw new InvalidDataException("The Arrow footer points to an invalid block.");
            }
        }
    }

    private static ReadOnlySpan<byte> Take(Stream source, MemoryStream buffer, int count)
    {
        int start = (int)buffer.Length;
        if (count < 0 || count > MaxBytes - start)
        {
            throw new InvalidDataException("Arrow input exceeds 256 MiB.");
        }

        // Grow only as bytes arrive. A short input with an inflated length cannot force a large allocation.
        Span<byte> chunk = stackalloc byte[8192];
        while (count > 0)
        {
            int read = source.Read(chunk[..Math.Min(count, chunk.Length)]);
            if (read == 0)
            {
                throw new EndOfStreamException();
            }

            buffer.Write(chunk[..read]);
            count -= read;
        }

        return buffer.GetBuffer().AsSpan(start, (int)buffer.Length - start);
    }

    // A FlatBuffers table starts with the signed distance to a table of 16-bit field offsets.
    // Vectors and child tables use offsets relative to the address that holds the offset.
    private readonly ref struct Table(ReadOnlySpan<byte> data, int position)
    {
        private readonly ReadOnlySpan<byte> _data = data;

        internal static Table Root(ReadOnlySpan<byte> bytes) => new(bytes, BinaryPrimitives.ReadInt32LittleEndian(bytes));

        private int Int(int address) => BinaryPrimitives.ReadInt32LittleEndian(_data[address..]);

        private int Target(int address) => checked(address + Int(address));

        private int Slot(int index)
        {
            var table = _data[checked(position - Int(position))..];
            int entry = 4 + 2 * index;
            if (entry >= BinaryPrimitives.ReadUInt16LittleEndian(table))
            {
                return 0;
            }

            int distance = BinaryPrimitives.ReadUInt16LittleEndian(table[entry..]);
            return distance == 0 ? 0 : checked(position + distance);
        }

        internal bool Has(int index) => Slot(index) != 0;
        internal byte Byte(int index) => Has(index) ? _data[Slot(index)] : (byte)0;
        internal long Long(int index) => Has(index) ? BinaryPrimitives.ReadInt64LittleEndian(_data[Slot(index)..]) : 0;
        internal Table Child(int index) => Has(index) ? new(_data, Target(Slot(index)))
            : throw new InvalidDataException("Missing Arrow metadata table.");

        internal int Count(int index, int width, int maximum)
        {
            if (!Has(index))
            {
                return 0;
            }

            int start = Target(Slot(index));
            int count = Int(start);
            if (count < 0 || count > maximum || count > (_data.Length - start - 4) / width)
            {
                throw new InvalidDataException("Invalid or excessive Arrow metadata length.");
            }

            return count;
        }

        internal ReadOnlySpan<byte> Vector(int index) => Has(index) ? _data[checked(Target(Slot(index)) + 4)..] : [];
        internal Table Element(int index, int i) => new(_data, Target(checked(Target(Slot(index)) + 4 + 4 * i)));

        internal ReadOnlySpan<byte> Text(int index, ref int budget)
        {
            int length = Count(index, 1, budget);
            budget -= length;
            var bytes = Vector(index)[..length];
            _ = ArrowFrame.Utf8.GetCharCount(bytes);
            return bytes;
        }

        internal void CheckMetadata(int index, ref int budget)
        {
            int count = Count(index, 4, Math.Min(budget / 8, MaxMessages));
            budget -= count * 8;
            for (int i = 0; i < count; i++)
            {
                var entry = Element(index, i);
                _ = entry.Text(0, ref budget);
                _ = entry.Text(1, ref budget);
            }
        }
    }
}

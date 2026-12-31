// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Buffers.Binary;

namespace Axiotypic.DataFrames.Spss;

// Collects bytes in the order of a small-endian file.
internal sealed class SavWriter
{
    // Texts that do not fit UTF-8 throw.
    internal static readonly UTF8Encoding Utf8 = new(false, true);

    private readonly ArrayBufferWriter<byte> _buffer = new();

    internal ReadOnlyMemory<byte> Written => _buffer.WrittenMemory;

    internal int Length => _buffer.WrittenCount;

    // Keeps the memory for the next bytes.
    internal void Clear() => _buffer.ResetWrittenCount();

    internal SavWriter Bytes(ReadOnlySpan<byte> bytes)
    {
        _buffer.Write(bytes);
        return this;
    }

    internal SavWriter Int32(params ReadOnlySpan<int> values)
    {
        foreach (int value in values)
        {
            BinaryPrimitives.WriteInt32LittleEndian(_buffer.GetSpan(sizeof(int)), value);
            _buffer.Advance(sizeof(int));
        }

        return this;
    }

    internal SavWriter Int64(long value)
    {
        BinaryPrimitives.WriteInt64LittleEndian(_buffer.GetSpan(sizeof(long)), value);
        _buffer.Advance(sizeof(long));
        return this;
    }

    internal SavWriter Double(params ReadOnlySpan<double> values)
    {
        foreach (double value in values)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(_buffer.GetSpan(sizeof(double)), value);
            _buffer.Advance(sizeof(double));
        }

        return this;
    }

    // The text, with spaces up to the length.
    internal SavWriter Text(string text, int length)
    {
        var target = _buffer.GetSpan(length)[..length];
        int used = Utf8.GetBytes(text, target);
        target[used..].Fill((byte)' ');
        _buffer.Advance(length);
        return this;
    }

    internal SavWriter Extension(int subtype, int size, SavWriter content) =>
        Int32(7, subtype, size, content.Length / size).Bytes(content.Written.Span);
}

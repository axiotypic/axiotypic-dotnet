// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;

namespace Axiotypic.DataFrames.Spss;

// Reads the bytes of a file in order. Every length goes through Take, which compares it with the bytes that are left.
internal sealed class SavBytes(ReadOnlyMemory<byte> data)
{
    private int _position;

    internal bool IsBigEndian { get; set; }

    internal int Remaining => data.Length - _position;

    internal ReadOnlyMemory<byte> Rest => data[_position..];

    internal ReadOnlyMemory<byte> Take(long count)
    {
        if (count < 0)
        {
            throw new InvalidDataException("The file has a negative length.");
        }

        if (count > Remaining)
        {
            throw EndsEarly();
        }

        var bytes = data.Slice(_position, (int)count);
        _position += (int)count;
        return bytes;
    }

    // Reads a record of its own, with the same order of bytes.
    internal SavBytes Part(ReadOnlyMemory<byte> bytes) => new(bytes) { IsBigEndian = IsBigEndian };

    internal int Int32() => ToInt32(Take(sizeof(int)).Span);

    internal double Double() => ToDouble(Take(sizeof(double)).Span);

    internal int ToInt32(ReadOnlySpan<byte> bytes) =>
        IsBigEndian ? BinaryPrimitives.ReadInt32BigEndian(bytes) : BinaryPrimitives.ReadInt32LittleEndian(bytes);

    internal long ToInt64(ReadOnlySpan<byte> bytes) =>
        IsBigEndian ? BinaryPrimitives.ReadInt64BigEndian(bytes) : BinaryPrimitives.ReadInt64LittleEndian(bytes);

    internal double ToDouble(ReadOnlySpan<byte> bytes) =>
        IsBigEndian ? BinaryPrimitives.ReadDoubleBigEndian(bytes) : BinaryPrimitives.ReadDoubleLittleEndian(bytes);

    internal static InvalidDataException EndsEarly() => new("The file ends early.");
}

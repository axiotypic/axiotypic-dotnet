// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

// Collects the whole file. A later check of a length that the file claims can then compare it with the bytes that exist.
internal sealed class SavBuffer
{
    private readonly long _maxBytes;
    private byte[] _data;
    private int _length;

    internal SavBuffer(Stream stream, long maxBytes)
    {
        _maxBytes = maxBytes;
        long expected = stream.CanSeek ? Math.Max(0, stream.Length - stream.Position) : 4096;
        if (stream.CanSeek)
        {
            Check(expected);
        }

        // One more byte leaves room for the read that finds the end.
        _data = new byte[Math.Min(expected + 1, Array.MaxLength)];
    }

    internal Memory<byte> Free => _data.AsMemory(_length);

    internal ReadOnlyMemory<byte> Written => _data.AsMemory(0, _length);

    // Returns false at the end of the stream.
    internal bool Add(int count)
    {
        _length += count;
        Check(_length);
        if (count > 0 && _length == _data.Length)
        {
            Array.Resize(ref _data, (int)Math.Min(Math.Max(2L * _length, 4096), Array.MaxLength));
        }

        return count > 0;
    }

    private void Check(long length)
    {
        if (length > _maxBytes)
        {
            throw new InvalidDataException($"The file exceeds the limit of {_maxBytes} bytes.");
        }

        if (length >= Array.MaxLength)
        {
            throw new InvalidDataException("The file is too large to hold in one array.");
        }
    }
}

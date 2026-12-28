// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Axiotypic.Numerics.Serialization;

/// <summary>Writes a stream in order and hashes what it writes.</summary>
internal sealed class SavedFileOutput(Stream destination, IncrementalHash hash)
{
    private const int ChunkBytes = 1 << 20;

    public void WriteLength(long length) => WriteValues<long>([length]);

    public void WriteBytes(ReadOnlySpan<byte> bytes)
    {
        hash.AppendData(bytes);
        destination.Write(bytes);
    }

    public void WriteValues<T>(ReadOnlySpan<T> values) where T : unmanaged
    {
        var size = Unsafe.SizeOf<T>();
        while (values.Length != 0)
        {
            var part = values[..Math.Min(values.Length, ChunkBytes / size)];

            // SAFETY: T is one of the 12 element types, which have no padding, and the view does not outlive the call.
            unsafe
            {
                WritePart(MemoryMarshal.AsBytes(part), size);
            }

            values = values[part.Length..];
        }
    }

    public void WriteHash()
    {
        Span<byte> checksum = stackalloc byte[SHA256.HashSizeInBytes];
        hash.GetHashAndReset(checksum);
        destination.Write(checksum);
    }

    private void WritePart(ReadOnlySpan<byte> bytes, int size)
    {
        if (BitConverter.IsLittleEndian || size == 1)
        {
            WriteBytes(bytes);
            return;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(bytes.Length);
        try
        {
            var copy = buffer.AsSpan(0, bytes.Length);
            bytes.CopyTo(copy);
            SavedElementType.ReverseBytes(copy, size);
            WriteBytes(copy);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}

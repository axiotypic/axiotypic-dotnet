// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>Reads the bytes of a font from a stream.</summary>
internal static class FontData
{
    private const int FirstBlock = 64 * 1024;

    /// <summary>Copies the rest of a stream. It stops as soon as the stream has more than <paramref name="limit"/> bytes.</summary>
    public static byte[] Read(Stream stream, int limit)
    {
        // The length is known for a file, so check it before allocating and then copy only once.
        var length = stream.CanSeek ? Math.Max(0, stream.Length - stream.Position) : FirstBlock;
        if (stream.CanSeek && length > limit)
        {
            throw TooLarge(limit);
        }

        var data = new byte[Math.Min(length, limit)];
        var count = 0;
        while (true)
        {
            if (count < data.Length)
            {
                var read = stream.Read(data, count, data.Length - count);
                if (read == 0)
                {
                    break;
                }

                count += read;
                continue;
            }

            // The array is full. One more byte tells whether the stream has ended.
            var next = stream.ReadByte();
            if (next < 0)
            {
                break;
            }

            if (count == limit)
            {
                throw TooLarge(limit);
            }

            Array.Resize(ref data, (int)Math.Min(Math.Max(2L * count, FirstBlock), limit));
            data[count++] = (byte)next;
        }

        Array.Resize(ref data, count);
        return data;
    }

    private static TypographyException TooLarge(int limit)
    {
        return FontError.TooLarge($"The font is larger than {limit} bytes.");
    }
}

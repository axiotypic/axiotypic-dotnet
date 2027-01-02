// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Axiotypic.Plot.Tests;

/// <summary>Reads the pixels of a PNG file with four bytes per pixel. The Drawing tests check the rest of the format.</summary>
internal static class PngReader
{
    public static (int Width, int Height, byte[] Pixels) Read(byte[] file)
    {
        var width = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(16));
        var height = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(20));

        // Eight bits per channel, RGBA, and no interlacing.
        Assert.Equal<byte>([8, 6, 0, 0, 0], file[24..29]);
        using var compressed = new MemoryStream();
        for (var start = 8; start < file.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(start));
            if (Encoding.ASCII.GetString(file, start + 4, 4) == "IDAT")
            {
                compressed.Write(file, start + 8, length);
            }

            start += length + 12;
        }

        compressed.Position = 0;
        using var rows = new ZLibStream(compressed, CompressionMode.Decompress);
        var stride = width * 4;
        var pixels = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            var filter = rows.ReadByte();
            var row = pixels.AsSpan(y * stride, stride);
            rows.ReadExactly(row);
            for (var x = 0; x < stride; x++)
            {
                var left = x < 4 ? 0 : row[x - 4];
                var above = y == 0 ? 0 : pixels[((y - 1) * stride) + x];
                var corner = x < 4 || y == 0 ? 0 : pixels[((y - 1) * stride) + x - 4];
                row[x] += (byte)(filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => above,
                    3 => (left + above) / 2,
                    4 => Nearest(left, above, corner),
                    _ => throw new InvalidDataException("Unknown filter."),
                });
            }
        }

        return (width, height, pixels);
    }

    private static int Nearest(int left, int above, int corner)
    {
        var estimate = left + above - corner;
        var (a, b, c) = (Math.Abs(estimate - left), Math.Abs(estimate - above), Math.Abs(estimate - corner));
        return a <= b && a <= c ? left : b <= c ? above : corner;
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Drawing.Tests;

public class PngWriterTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1)]
    [InlineData(2)]
    public void BothWritersPreserveEveryChannelAndLeaveTheStreamOpen(int scale)
    {
        var builder = new PictureBuilder(new(513, 515));
        builder.FillRectangle(new(0.5, 0.25, 511, 514.5), new(17, 31, 255, 129));
        builder.DrawLine(new(0, 0), new(513, 515), new(Colors.Red, 2));
        var picture = builder.Build();
        using var bitmap = Rasterizer.Render(picture, scale, cancellationToken: Token);
        var expected = new byte[bitmap.Width * bitmap.Height * 4];
        bitmap.CopyPixelsTo(expected, bitmap.Width * 4);

        AssertPictureMatches(picture, scale, bitmap);

        using var copy = new ForwardOnlyStream();
        PngWriter.WriteBitmap(bitmap, copy, cancellationToken: Token);
        Assert.True(copy.CanWrite);
        Assert.Equal(expected, Decode(copy.ToArray(), bitmap.Width, bitmap.Height, out _));
        Assert.Equal(expected[0], bitmap.GetRowSpan(0)[0]);
    }

    [Fact]
    public void ARepeatedRowUsesUpUnlessEveryByteIsZero()
    {
        // Before the first row the predictor sees zeros. On the first red row Sub ties with Paeth.
        byte[] clear = new byte[8];
        byte[] red = [255, 0, 0, 255, 255, 0, 0, 255];
        byte[][] rows = [clear, red, red, red, clear, clear, red];
        using var file = new ForwardOnlyStream();
        PngEncoder.Write(file, new(2, rows.Length), write =>
        {
            foreach (var row in rows)
            {
                write(row);
            }
        }, Token);

        var filters = new List<int>();
        var pixels = Decode(file.ToArray(), 2, rows.Length, out _, filters);
        Assert.Equal([0, 1, 2, 2, 0, 0, 1], filters);
        Assert.Equal(rows.SelectMany(row => row), pixels);
    }

    [Fact]
    public void IncompressibleRowsSpanChunksOfOneZlibStream()
    {
        var size = new RasterSize(257, 129);
        var expected = new byte[size.RowBytes * size.Height];
        Fill(new(42), expected);
        using var file = new ForwardOnlyStream();
        PngEncoder.Write(file, size, write =>
        {
            for (var y = 0; y < size.Height; y++)
            {
                write(expected.AsSpan(y * size.RowBytes, size.RowBytes));
            }
        }, Token);

        var encoded = file.ToArray();
        Assert.Equal(expected, Decode(encoded, size.Width, size.Height, out var chunks));
        Assert.True(chunks >= 4);
        Assert.Throws<EndOfStreamException>(() => Decode(encoded[..^1], size.Width, size.Height, out _));
        encoded[^1] ^= 1;
        Assert.Throws<InvalidDataException>(() => Decode(encoded, size.Width, size.Height, out _));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void AllFiveFiltersRoundTripWithAndWithoutAnUpperRow(byte kind)
    {
        byte[] row = [0, 255, 15, 255, 251, 0, 19, 128, 7, 9, 100, 0];
        var above = new byte[row.Length];
        var residuals = new byte[row.Length];
        for (var i = 0; i < 2; i++)
        {
            PngEncoder.Filter(kind, row, above, residuals);
            Unfilter(kind, residuals, above);
            Assert.Equal(row, residuals);
            Fill(new(43), above);
        }
    }

    [Fact]
    public void CancellationAndInvalidArgumentsDoNotPretendToCompleteAnImage()
    {
        var picture = new PictureBuilder(new(1, 1)).Build();
        using var canceled = new CancellationTokenSource();
        using var file = new ForwardOnlyStream { AfterWrite = canceled.Cancel };
        Assert.Throws<ArgumentOutOfRangeException>(() => PngWriter.Write(picture, file, scale: 0, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => PngWriter.Write(picture, file, cancellationToken: new(true)));
        Assert.Empty(file.ToArray());
        Assert.Throws<OperationCanceledException>(() => PngWriter.Write(picture, file, cancellationToken: canceled.Token));
        Assert.NotEmpty(file.ToArray());
        Assert.True(file.CanWrite);
        Assert.Throws<EndOfStreamException>(() => Decode(file.ToArray(), 1, 1, out _));
    }

    [Fact]
    public void AReadOnlyClosedOrMissingStreamIsRejected()
    {
        var picture = new PictureBuilder(new(1, 1)).Build();
        using var bitmap = Rasterizer.Render(picture, cancellationToken: Token);
        using var readOnly = new MemoryStream([], writable: false);
        var closed = new MemoryStream();
        closed.Dispose();

        Assert.All([readOnly, closed], output =>
        {
            Assert.Throws<ArgumentException>("stream", () => PngWriter.Write(picture, output, cancellationToken: Token));
            Assert.Throws<ArgumentException>("stream", () => PngWriter.WriteBitmap(bitmap, output, Token));
        });
        Assert.Throws<ArgumentNullException>("stream", () => PngWriter.Write(picture, null!, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("stream", () => PngWriter.WriteBitmap(bitmap, null!, Token));
        Assert.True(readOnly.CanRead);
        Assert.Empty(closed.ToArray());
    }

    [Fact]
    public void TheFirstFailureOfTheStreamReachesTheCallerAndLeavesItOpen()
    {
        var picture = new PictureBuilder(new(1, 1)).Build();
        using var bitmap = Rasterizer.Render(picture, cancellationToken: Token);
        Action<Stream>[] writers =
        [
            stream => PngWriter.Write(picture, stream, cancellationToken: Token),
            stream => PngWriter.WriteBitmap(bitmap, stream, Token),
        ];

        Assert.All(writers, write =>
        {
            var attempts = 0;
            using var file = new ForwardOnlyStream
            {
                OnData = () => throw new IOException($"Failure {++attempts}"),
            };

            var error = Assert.Throws<IOException>(() => write(file));

            Assert.Equal("Failure 1", error.Message);
            Assert.Equal(1, attempts);
            Assert.True(file.CanWrite);

            // The signature and the first chunks come before the image data, so the caller has a partial file.
            Assert.NotEmpty(file.ToArray());
        });
    }

    [Fact]
    public void FailedChunkIsNeverRetriedWhenClosingTheCompressor()
    {
        var attempts = 0;
        using var file = new ForwardOnlyStream
        {
            OnData = () => throw new IOException($"Failure {++attempts}"),
        };
        var row = new byte[4096];
        var random = new GeneratedNumbers(12);
        var error = Assert.Throws<IOException>(() => PngEncoder.Write(file, new(1024, 100), write =>
        {
            for (var i = 0; i < 100; i++)
            {
                Fill(random, row);
                write(row);
            }
        }, Token));
        Assert.Equal("Failure 1", error.Message);
        Assert.Equal(1, attempts);
        Assert.True(file.CanWrite);
    }

    internal static void AssertPictureMatches(Picture picture, double scale, RasterBitmap bitmap)
    {
        using var direct = new ForwardOnlyStream();
        PngWriter.Write(picture, direct, scale, cancellationToken: Token);
        Assert.True(direct.CanWrite);
        var decoded = Decode(direct.ToArray(), bitmap.Width, bitmap.Height, out _);
        var stride = bitmap.Width * 4;
        for (var y = 0; y < bitmap.Height; y++)
        {
            Assert.Equal(bitmap.GetRowSpan(y), decoded.AsSpan(y * stride, stride));
        }
    }

    private static void Fill(GeneratedNumbers numbers, Span<byte> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            buffer[i] = (byte)numbers.Next(0, 256);
        }
    }

    // An independent reader for these fixtures only. Follow PNG sections 5, 11 and 12.
    internal static byte[] Decode(byte[] file, int width, int height, out int chunks, List<int>? filters = null)
    {
        using var input = new MemoryStream(file);
        using var compressed = new MemoryStream();
        Assert.Equal<byte>([137, 80, 78, 71, 13, 10, 26, 10], Read(8));
        chunks = 0;
        var header = false;
        var srgb = false;
        while (true)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(Read(4));
            var block = Read(4 + length);
            var crc = uint.MaxValue;
            foreach (var octet in block)
            {
                crc ^= octet;
                for (var bit = 0; bit < 8; bit++)
                {
                    crc = (crc >> 1) ^ ((crc & 1) == 1 ? 0xedb88320U : 0);
                }
            }

            if (~crc != BinaryPrimitives.ReadUInt32BigEndian(Read(4)))
            {
                throw new InvalidDataException("Incorrect PNG checksum.");
            }

            var type = block.AsSpan(0, 4);
            var data = block.AsSpan(4);
            if (type.SequenceEqual("IHDR"u8))
            {
                Assert.False(header);
                Assert.Equal(width, BinaryPrimitives.ReadInt32BigEndian(data));
                Assert.Equal(height, BinaryPrimitives.ReadInt32BigEndian(data[4..]));
                Assert.Equal<byte>([8, 6, 0, 0, 0], data[8..]);
                header = true;
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                Assert.True(srgb);
                Assert.InRange(length, 1, 32 * 1024);
                compressed.Write(data);
                chunks++;
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                Assert.True(chunks > 0);
                Assert.Equal(0, length);
                Assert.Equal(input.Length, input.Position);
                break;
            }
            else
            {
                Assert.True(header);
                Assert.False(srgb);
                Assert.True(type.SequenceEqual("sRGB"u8));
                Assert.Equal<byte>([0], data);
                srgb = true;
            }
        }

        compressed.Position = 0;
        using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
        var stride = 4 * width;
        var image = new byte[stride * height];
        ReadOnlySpan<byte> above = new byte[stride];
        for (var y = 0; y < height; y++)
        {
            var kind = zlib.ReadByte();
            filters?.Add(kind);
            var row = image.AsSpan(y * stride, stride);
            zlib.ReadExactly(row);
            Unfilter(kind, row, above);
            above = row;
        }

        Assert.Equal(-1, zlib.ReadByte());
        return image;

        byte[] Read(int length)
        {
            var buffer = new byte[length];
            input.ReadExactly(buffer);
            return buffer;
        }
    }

    private static void Unfilter(int kind, Span<byte> row, ReadOnlySpan<byte> above)
    {
        for (var i = 0; i < row.Length; i++)
        {
            var left = i < 4 ? 0 : row[i - 4];
            var up = above[i];
            var diagonal = i < 4 ? 0 : above[i - 4];
            var estimate = left + up - diagonal;
            var a = Math.Abs(estimate - left);
            var b = Math.Abs(estimate - up);
            var c = Math.Abs(estimate - diagonal);
            var nearest = Math.Min(a, Math.Min(b, c));
            var value = kind switch
            {
                0 => 0,
                1 => left,
                2 => up,
                3 => (left + up) >> 1,
                4 => nearest == a ? left : nearest == b ? up : diagonal,
                _ => throw new InvalidDataException("Unknown filter."),
            };
            row[i] = unchecked((byte)(row[i] + value));
        }
    }
}

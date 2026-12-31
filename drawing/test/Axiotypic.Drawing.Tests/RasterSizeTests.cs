// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using Axiotypic.Drawing.Raster;
using Axiotypic.Testing;

namespace Axiotypic.Drawing.Tests;

public class RasterSizeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ABufferOfTheRequiredLengthHoldsTheSamePixelsAsABitmap()
    {
        var page = new PictureBuilder(new(2.1, 1.2));
        page.FillRectangle(new(0.2, 0.3, 1.7, 0.6), Colors.Red);
        var picture = page.Build();
        var size = Rasterizer.GetPixelSize(picture, scale: 2);
        Assert.Equal((5, 3, 20), (size.Width, size.Height, size.RowBytes));
        Assert.Equal(60, size.GetRequiredByteCount(20));
        Assert.Equal(66, size.GetRequiredByteCount(23));

        using var bitmap = Rasterizer.Render(picture, 2, cancellationToken: Token);
        Assert.Equal(size.RowBytes, bitmap.RowBytes);
        foreach (var stride in new[] { 20, 23 })
        {
            var pixels = new byte[size.GetRequiredByteCount(stride)];
            Rasterizer.RenderInto(picture, pixels, stride, 2, cancellationToken: Token);
            var copy = new byte[pixels.Length];
            bitmap.CopyPixelsTo(copy, stride);
            Assert.Equal(copy, pixels);
            for (var y = 0; y < size.Height; y++)
            {
                Assert.Equal(bitmap.GetRowSpan(y), pixels.AsSpan(y * stride, size.RowBytes));
            }

            Assert.Throws<ArgumentException>(
                "destination",
                () => Rasterizer.RenderInto(picture, pixels.AsSpan(1), stride, 2, cancellationToken: Token));
            Assert.Throws<ArgumentException>("destination", () => bitmap.CopyPixelsTo(copy.AsSpan(1), stride));
        }

        var untouched = new byte[66];
        Assert.Throws<ArgumentOutOfRangeException>("stride", () => bitmap.CopyPixelsTo(untouched, 19));
        Assert.Throws<ArgumentOutOfRangeException>(
            "stride",
            () => Rasterizer.RenderInto(picture, untouched, 19, 2, cancellationToken: Token));
        Assert.Equal(new byte[66], untouched);
    }

    [Theory]
    [InlineData(3, 2, 1, 3, 2)]
    [InlineData(2.1, 1.2, 2, 5, 3)]
    [InlineData(2.5, 1.5, 2, 5, 3)]
    [InlineData(1.0000000000000002, 1, 1, 2, 1)]
    [InlineData(0.25, 7, 0.5, 1, 4)]
    [InlineData(double.Epsilon, double.Epsilon, 0.5, 1, 1)]
    public void EachDimensionRoundsUpAsItDoesInTheOutput(double width, double height, double scale, int across, int down)
    {
        var picture = new PictureBuilder(new(width, height)).Build();
        var size = Rasterizer.GetPixelSize(picture, scale);
        Assert.Equal((across, down), (size.Width, size.Height));

        using var bitmap = Rasterizer.Render(picture, scale, cancellationToken: Token);
        Assert.Equal((across, down, across * 4), (bitmap.Width, bitmap.Height, bitmap.RowBytes));

        // The first chunk of a PNG holds the width and height after the signature, its length and its name.
        using var file = new MemoryStream();
        PngWriter.Write(picture, file, scale, cancellationToken: Token);
        var header = file.ToArray().AsSpan(16, 8);
        Assert.Equal(across, BinaryPrimitives.ReadInt32BigEndian(header));
        Assert.Equal(down, BinaryPrimitives.ReadInt32BigEndian(header[4..]));
    }

    [Theory]
    [InlineData(65_536, 1, 1)]
    [InlineData(1, 32_768, 2)]
    [InlineData(8000, 8000, 1)]
    public void TheLargestSizesAreAllowed(double width, double height, double scale)
    {
        var size = Rasterizer.GetPixelSize(new PictureBuilder(new(width, height)).Build(), scale);

        Assert.Equal(((int)(width * scale), (int)(height * scale)), (size.Width, size.Height));
        Assert.Equal(4L * size.Width * size.Height, size.GetRequiredByteCount(size.RowBytes));
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, 0, 1)]
    [InlineData(65_536.5, 1, 1)]
    [InlineData(1, 32_768.25, 2)]
    [InlineData(8000, 8000.5, 1)]
    [InlineData(5213, 12_277, 1)] // One pixel more than 64 million.
    [InlineData(3, 2, double.MaxValue)]
    public void AnEmptyOrOversizedPageHasNoPixelSize(double width, double height, double scale)
    {
        var picture = new PictureBuilder(new(width, height)).Build();

        _ = Assert.Throws<ArgumentOutOfRangeException>("picture", () => Rasterizer.GetPixelSize(picture, scale));
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            "picture",
            () => Rasterizer.Render(picture, scale, cancellationToken: Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void TheScaleMustBePositiveAndFinite(double scale)
    {
        var picture = new PictureBuilder(new(3, 2)).Build();

        _ = Assert.Throws<ArgumentOutOfRangeException>(nameof(scale), () => Rasterizer.GetPixelSize(picture, scale));
        _ = Assert.Throws<ArgumentNullException>("picture", () => Rasterizer.GetPixelSize(null!));
    }

    [Fact]
    public void AStrideMustHoldARowAndLeaveATotalThatFitsInASpan()
    {
        var size = Rasterizer.GetPixelSize(new PictureBuilder(new(5, 3)).Build());

        _ = Assert.Throws<ArgumentOutOfRangeException>("stride", () => size.GetRequiredByteCount(19));
        _ = Assert.Throws<ArgumentOutOfRangeException>("stride", () => size.GetRequiredByteCount(-1));

        // Two strides and one row of 20 bytes come to 2^31 - 2 bytes, and then to 2^31.
        Assert.Equal(2_147_483_646, size.GetRequiredByteCount(1_073_741_813));
        _ = Assert.Throws<ArgumentOutOfRangeException>("stride", () => size.GetRequiredByteCount(1_073_741_814));
        _ = Assert.Throws<ArgumentOutOfRangeException>("stride", () => size.GetRequiredByteCount(int.MaxValue));

        // With two rows of 20 bytes, one stride can bring the total to exactly the longest span.
        var two = Rasterizer.GetPixelSize(new PictureBuilder(new(5, 2)).Build());
        Assert.Equal(int.MaxValue, two.GetRequiredByteCount(int.MaxValue - 20));
        _ = Assert.Throws<ArgumentOutOfRangeException>("stride", () => two.GetRequiredByteCount(int.MaxValue - 19));

        // A single row needs no padding at any stride.
        var row = Rasterizer.GetPixelSize(new PictureBuilder(new(5, 1)).Build());
        Assert.Equal(20, row.GetRequiredByteCount(int.MaxValue));

        // The largest possible total passes the range of an int many times over.
        var tall = Rasterizer.GetPixelSize(new PictureBuilder(new(1, 65_536)).Build());
        _ = Assert.Throws<ArgumentOutOfRangeException>("stride", () => tall.GetRequiredByteCount(int.MaxValue));
    }

    [Fact]
    public void TheDefaultSizeNeedsNoBytes()
    {
        var size = default(RasterSize);

        Assert.Equal((0, 0, 0), (size.Width, size.Height, size.RowBytes));
        Assert.Equal(0, size.GetRequiredByteCount(0));
        Assert.Equal(0, size.GetRequiredByteCount(int.MaxValue));
        _ = Assert.Throws<ArgumentOutOfRangeException>("stride", () => size.GetRequiredByteCount(-1));
    }

    [Fact]
    public void ASizeQueryDoesNotPrepareTheGeometry()
    {
        // This curve needs more subdivision than the renderer allows.
        var curve = new PathBuilder();
        curve.MoveTo(new(0, 0));
        curve.QuadraticTo(new(1e12, 1e12), new(0, 1));
        var page = new PictureBuilder(new(4, 4));
        page.FillPath(curve.Build(), Colors.Black);
        var picture = page.Build();
        _ = Rasterizer.GetPixelSize(picture);

        var before = AllocationCounter.Start();
        var size = Rasterizer.GetPixelSize(picture);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal((4, 4), (size.Width, size.Height));
        _ = Assert.Throws<InvalidOperationException>(() => Rasterizer.Render(picture, cancellationToken: Token));
    }
}

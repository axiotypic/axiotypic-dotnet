// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing.Raster;

namespace Axiotypic.Drawing.Tests;

public class RasterizationExceptionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(RasterizationFailureReason.TooManySteps, 16_000_000L)]
    [InlineData(RasterizationFailureReason.TooManyEdges, 2_000_000L)]
    [InlineData(RasterizationFailureReason.TooMuchScanlineWork, 1_000_000_000L)]
    [InlineData(RasterizationFailureReason.TooManyMarks, 1_000_000L)]
    [InlineData(RasterizationFailureReason.TooManyVertices, 500_000L)]
    [InlineData(RasterizationFailureReason.NestingTooDeep, 256L)]
    [InlineData(RasterizationFailureReason.CurveTooLarge, 16L)]
    [InlineData(RasterizationFailureReason.PenTooWide, 65_536L)]
    [InlineData(RasterizationFailureReason.TooManyDashBoundaries, 1_000_000L)]
    [InlineData(RasterizationFailureReason.DashesTooShort, null)]
    [InlineData(RasterizationFailureReason.DashPatternTooLong, null)]
    [InlineData(RasterizationFailureReason.ClipNotInvertible, null)]
    public void EachFailureNamesItsReasonAndLimit(RasterizationFailureReason reason, long? limit)
    {
        var error = Assert.Throws<RasterizationException>(() => Rasterizer.Render(Failing(reason), cancellationToken: Token));

        Assert.Equal(reason, error.Reason);
        Assert.Equal(limit, error.Limit);
    }

    [Fact]
    public void AnEquivalentPhaseCloserToZeroPassesFewerDashes()
    {
        // Every dash is longer than the line. Only the search for the start of the pattern passes so many of them.
        var far = new Pen(Colors.Black, 1) { Dashes = [.. Enumerable.Repeat(10.0, 1_000_002)], DashPhase = 10_000_010 };
        var near = new Pen(far) { DashPhase = -10 };

        var error = Assert.Throws<RasterizationException>(() => Render(far));

        Assert.Equal(RasterizationFailureReason.TooManyDashBoundaries, error.Reason);
        Render(near);

        static void Render(Pen pen)
        {
            Rasterizer.Render(Page(page => page.DrawLine(new(0, 1), new(4, 1), pen)), cancellationToken: Token).Dispose();
        }
    }

    [Fact]
    public void AnImageWithTooManyPixelsIsAnInvalidArgument()
    {
        var wide = new PictureBuilder(new(65_537, 1)).Build();

        Assert.Throws<ArgumentOutOfRangeException>(() => PngWriter.Write(wide, Stream.Null, cancellationToken: Token));
    }

    [Theory]
    [InlineData(RasterizationFailureReason.NestingTooDeep)]
    [InlineData(RasterizationFailureReason.CurveTooLarge)]
    [InlineData(RasterizationFailureReason.DashPatternTooLong)]
    public void AFailureBeforePaintingLeavesTheDestinationAlone(RasterizationFailureReason reason)
    {
        var picture = Failing(reason);
        var pixels = Enumerable.Repeat((byte)37, 64).ToArray();
        using var file = new MemoryStream();

        var buffer = Assert.Throws<RasterizationException>(() => Rasterizer.RenderInto(picture, pixels, 16, cancellationToken: Token));
        var png = Assert.Throws<RasterizationException>(() => PngWriter.Write(picture, file, cancellationToken: Token));

        Assert.Equal((reason, reason), (buffer.Reason, png.Reason));
        Assert.All(pixels, value => Assert.Equal(37, value));
        Assert.Equal(0, file.Length);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AFailureWhilePaintingLeavesPartialOutputAndAFreshDestinationWorks()
    {
        // At scale 1 this page needs two bands of 16 rows, and the second one exceeds the limit. At half the scale, it
        // needs one band.
        var picture = Crowded(new(16_384, 32), 100_000, 6000);
        var size = Rasterizer.GetPixelSize(picture);
        var pixels = new byte[size.GetRequiredByteCount(size.RowBytes)];
        using var file = new MemoryStream();

        var buffer = Assert.Throws<RasterizationException>(() =>
            Rasterizer.RenderInto(picture, pixels, size.RowBytes, background: Colors.White, cancellationToken: Token));
        var png = Assert.Throws<RasterizationException>(() => PngWriter.Write(picture, file, cancellationToken: Token));

        var expected = RasterizationFailureReason.TooMuchScanlineWork;
        Assert.Equal((expected, expected), (buffer.Reason, png.Reason));
        Assert.Equal((255, 0), (pixels[size.RowBytes - 1], pixels[^1]));
        Assert.NotEqual(0, file.Length);

        var half = Rasterizer.GetPixelSize(picture, 0.5);
        var fresh = new byte[half.GetRequiredByteCount(half.RowBytes)];
        Rasterizer.RenderInto(picture, fresh, half.RowBytes, 0.5, Colors.White, Token);
        Assert.Equal((255, 255), (fresh[half.RowBytes - 1], fresh[^1]));
        using var complete = new MemoryStream();
        PngWriter.Write(picture, complete, 0.5, cancellationToken: Token);
        Assert.True(EndsImage(complete));
        Assert.False(EndsImage(file));
    }

    [Theory]
    [InlineData(RasterizationFailureReason.CurveTooLarge, 1e-6, true)]
    [InlineData(RasterizationFailureReason.PenTooWide, 1e-6, true)]
    [InlineData(RasterizationFailureReason.NestingTooDeep, 1e-6, false)]
    [InlineData(RasterizationFailureReason.TooManyDashBoundaries, 1e-6, false)]
    [InlineData(RasterizationFailureReason.DashesTooShort, 1e-6, false)]
    [InlineData(RasterizationFailureReason.DashPatternTooLong, 1e-6, false)]
    public void ALowerScaleHelpsOnlySomeReasons(RasterizationFailureReason reason, double scale, bool helps)
    {
        var picture = Failing(reason);

        var error = Record.Exception(() => Rasterizer.Render(picture, scale, cancellationToken: Token).Dispose());

        Assert.Equal(helps ? null : reason, (error as RasterizationException)?.Reason);
        Assert.Equal(helps, error is null);
    }

    [Fact]
    public void ASmallChangeOfScaleCanBeEnough()
    {
        // At scale 1 the curve becomes one straight piece, and the first dash ends exactly where it does.
        var curve = new PathBuilder();
        curve.MoveTo(new(0, 0));
        curve.QuadraticTo(new(0.015, 0.5), new(0, 1));
        var dashed = Page(page => page.DrawPath(curve.Build(), new(Colors.Black, 1) { Dashes = [1, double.Epsilon] }));

        // One curve after many straight segments takes the last free vertex at scale 1 and needs more at scale 2.
        var line = new PathBuilder();
        line.MoveTo(new(0, -499_998));
        for (var i = -499_997; i <= 0; i++)
        {
            line.LineTo(new(0, i));
        }

        line.QuadraticTo(new(0.015, 0.5), new(0, 1));
        var large = Page(page => page.DrawPath(line.Build(), new(Colors.Black, 1)));
        var wide = Page(page => page.DrawLine(new(0, 1), new(4, 1), new(Colors.Black, 34_800_000) { Cap = LineCap.Round }));

        AssertFailsOnlyAbove(dashed, 2, RasterizationFailureReason.DashesTooShort);
        AssertFailsOnlyAbove(large, 2, RasterizationFailureReason.TooManyVertices);
        AssertFailsOnlyAbove(wide, 1.01, RasterizationFailureReason.PenTooWide);

        static void AssertFailsOnlyAbove(Picture picture, double scale, RasterizationFailureReason reason)
        {
            var error = Assert.Throws<RasterizationException>(() => Rasterizer.Render(picture, scale, cancellationToken: Token));
            Assert.Equal(reason, error.Reason);
            Rasterizer.Render(picture, cancellationToken: Token).Dispose();
        }
    }

    [Fact]
    public void ACatchOfTheBaseTypeStillWorks()
    {
        var picture = Failing(RasterizationFailureReason.NestingTooDeep);

        try
        {
            using var bitmap = Rasterizer.Render(picture, cancellationToken: Token);
            Assert.Fail("The picture was rendered.");
        }
        catch (InvalidOperationException error)
        {
            Assert.IsType<RasterizationException>(error);
        }
    }

    [Fact]
    public void OtherFailuresKeepTheirOwnTypes()
    {
        var picture = Failing(RasterizationFailureReason.NestingTooDeep);
        var pixels = new byte[64];
        var canceled = new CancellationToken(true);

        Assert.Throws<OperationCanceledException>(() => Rasterizer.Render(picture, cancellationToken: canceled));
        Assert.Throws<OperationCanceledException>(() => Rasterizer.RenderInto(picture, pixels, 16, cancellationToken: canceled));
        Assert.Throws<OperationCanceledException>(() => PngWriter.Write(picture, Stream.Null, cancellationToken: canceled));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rasterizer.Render(picture, 0, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => Rasterizer.RenderInto(picture, [], 16, cancellationToken: Token));

        var overflow = Page(page => page.DrawLine(
            new(0, 0), new(1.5e308, 1.5e308), new(Colors.Black, 1) { Dashes = [1e307] }));
        Assert.Throws<OverflowException>(() => Rasterizer.Render(overflow, cancellationToken: Token));
    }

    private static bool EndsImage(MemoryStream file)
    {
        // The type and the checksum of the last chunk of every PNG file.
        return file.ToArray().AsSpan().EndsWith((ReadOnlySpan<byte>)[73, 69, 78, 68, 174, 66, 96, 130]);
    }

    private static Picture Failing(RasterizationFailureReason reason)
    {
        return reason switch
        {
            RasterizationFailureReason.TooManySteps => Repeated(Level(200_000), 50),
            RasterizationFailureReason.TooManyEdges => Repeated(Zigzag(200_000), 11),
            RasterizationFailureReason.TooMuchScanlineWork => Crowded(new(4, 4), 100_000, 10_001),
            RasterizationFailureReason.TooManyMarks =>
                Page(page => page.DrawSymbols(Zigzag(3), new PointD[1_000_001], Colors.Black)),
            RasterizationFailureReason.TooManyVertices =>
                Page(page => page.DrawPath(Zigzag(500_001), new(Colors.Black, 1))),
            RasterizationFailureReason.NestingTooDeep => Nested(257),
            RasterizationFailureReason.CurveTooLarge => Page(page =>
            {
                var curve = new PathBuilder();
                curve.MoveTo(new(0, 0));
                curve.QuadraticTo(new(1e12, 1e12), new(0, 1));
                page.FillPath(curve.Build(), Colors.Black);
            }),
            RasterizationFailureReason.PenTooWide =>
                Page(page => page.DrawLine(new(0, 1), new(4, 1), new(Colors.Black, 1e9) { Cap = LineCap.Round })),
            // An upright dash has two edges. A level one has four, so many of them reach the limit on edges first.
            RasterizationFailureReason.TooManyDashBoundaries =>
                Page(page => page.DrawLine(new(1, 0), new(1, 4), new(Colors.Black, 1) { Dashes = [1e-6] })),
            RasterizationFailureReason.DashesTooShort => Page(page =>
                page.DrawLine(new(0, 1), new(4, 1), new(Colors.Black, 1) { Dashes = [1, double.Epsilon] })),
            RasterizationFailureReason.DashPatternTooLong =>
                Page(page => page.DrawLine(new(0, 1), new(4, 1), new(Colors.Black, 1) { Dashes = [1e308] })),
            RasterizationFailureReason.ClipNotInvertible => Flattened(),
            _ => throw new ArgumentOutOfRangeException(nameof(reason)),
        };
    }

    private static Picture Page(Action<PictureBuilder> draw, SizeD? size = null)
    {
        var page = new PictureBuilder(size ?? new(4, 4));
        draw(page);
        return page.Build();
    }

    /// <summary>Makes a triangle with many points on its level side. They add no edges, but each takes steps.</summary>
    private static Path2D Level(int points)
    {
        var path = new PathBuilder();
        path.MoveTo(new(0, 1));
        for (var i = 0; i < points; i++)
        {
            path.LineTo(new(i, 0));
        }

        return path.Build();
    }

    private static Path2D Zigzag(int points)
    {
        var path = new PathBuilder();
        path.MoveTo(new(0, 0));
        for (var i = 1; i < points; i++)
        {
            path.LineTo(new(i, i % 2));
        }

        return path.Build();
    }

    private static Picture Repeated(Path2D path, int count)
    {
        return Page(page =>
        {
            for (var i = 0; i < count; i++)
            {
                page.FillPath(path, Colors.Black);
            }
        });
    }

    private static Picture Nested(int levels)
    {
        var picture = Page(page => page.FillRectangle(new(0, 0, 1, 1), Colors.Black));
        for (var i = 0; i < levels; i++)
        {
            var child = picture;
            picture = Page(page => page.DrawPicture(child, Affine2D.Identity));
        }

        return picture;
    }

    /// <summary>Repeats a thin symbol that covers the height of the page and has most of its edges far below it.</summary>
    private static Picture Crowded(SizeD size, int edges, int copies)
    {
        var symbol = new PathBuilder();
        symbol.MoveTo(new(0, 0));
        for (var i = 0; i < edges; i++)
        {
            symbol.LineTo(new(1, 1000 + (i % 2)));
        }

        return Page(page => page.DrawSymbols(symbol.Build(), new PointD[copies], Colors.Black), size);
    }

    /// <summary>Each step has an inverse, but the product of both is too small for one.</summary>
    private static Picture Flattened()
    {
        var inner = Page(page => page.FillRectangle(new(0, 0, 1, 1), Colors.Black));
        var middle = Page(page => page.DrawPicture(inner, Affine2D.CreateScale(1e-100), new(0, 0, 1, 1)));
        return Page(page => page.DrawPicture(middle, Affine2D.CreateScale(1e-100)));
    }
}

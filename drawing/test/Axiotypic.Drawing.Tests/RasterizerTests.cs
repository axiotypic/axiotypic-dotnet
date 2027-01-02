// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Drawing.Tests;

public class RasterizerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(FillRule.EvenOdd, 0)]
    [InlineData(FillRule.NonZero, 255)]
    public void OpenContoursAndHolesUseTheSelectedRule(FillRule rule, int alpha)
    {
        var path = new PathBuilder(rule);
        foreach (var inset in new[] { 0, 2 })
        {
            path.MoveTo(new(inset, inset));
            path.LineTo(new(8 - inset, inset));
            path.LineTo(new(8 - inset, 8 - inset));
            path.LineTo(new(inset, 8 - inset));
        }

        var page = new PictureBuilder(new(8, 8));
        page.FillPath(path.Build(), Colors.Black);
        using var bitmap = Rasterizer.Render(page.Build(), cancellationToken: Token);
        Assert.Equal(alpha, bitmap.GetRowSpan(3)[15]);
        Assert.Equal(255, bitmap.GetRowSpan(3)[3]);
    }

    [Theory]
    [InlineData(FillRule.NonZero)]
    [InlineData(FillRule.EvenOdd)]
    public void SelfIntersectionsAgreeWithIndependentSamples(FillRule rule)
    {
        var path = new PathBuilder(rule);
        path.MoveTo(new(1, 1));
        path.LineTo(new(8, 8));
        path.LineTo(new(8, 1));
        path.LineTo(new(1, 8));
        var page = new PictureBuilder(new(9, 9));
        page.FillPath(path.Build(), Colors.Blue);
        var picture = page.Build();
        using var bitmap = Rasterizer.Render(picture, cancellationToken: Token);
        AssertMatches(PixelImage.Render(picture, 1), bitmap, 1.0 / 255);
    }

    [Theory]
    [InlineData(LineCap.Butt, LineJoin.Miter, 4)]
    [InlineData(LineCap.Round, LineJoin.Bevel, 4)]
    [InlineData(LineCap.Square, LineJoin.Round, 4)]
    [InlineData(LineCap.Square, LineJoin.Miter, 1.1)]
    public void StrokesAndDashesFollowTheTransformedPath(LineCap cap, LineJoin join, double miterLimit)
    {
        var child = new PictureBuilder(new(24, 18));
        var pen = new Pen(Colors.SteelBlue, 2.5) { Cap = cap, Join = join, MiterLimit = miterLimit };
        child.DrawPolyline([new(2, 6), new(7, 1), new(12, 6), new(16, 3)], pen);
        var curve = new PathBuilder();
        curve.MoveTo(new(1, 12));
        curve.QuadraticTo(new(5, 3), new(10, 12));
        curve.CubicTo(new(12, 16), new(14, 16), new(19, 11));
        child.DrawPath(curve.Build(), pen);
        child.DrawLine(new(2, 17), new(22, 17), new(Colors.Red, 1.5) { Dashes = [3, 1, 2], DashPhase = -5, Cap = cap });
        var page = new PictureBuilder(new(29, 25));
        page.DrawPicture(child.Build(), new(1.15, 0.2, -0.15, 1, 4, 1), new(1, 0, 20, 18));
        Compare(page.Build());
    }

    [Fact]
    public void ALongDiagonalKeepsItsWidthWhenScaledDown()
    {
        // Each component fits in a double, but the length of the diagonal does not.
        var page = new PictureBuilder(new(2e307, 2e307));
        page.DrawLine(new(-7e307, -7e307), new(7e307, 7e307), new(Colors.Black, 2e307));
        using var image = Rasterizer.Render(page.Build(), scale: 1e-307, cancellationToken: Token);
        Assert.Equal(255, image.GetRowSpan(0)[3]);
        Assert.Equal(255, image.GetRowSpan(1)[7]);
    }

    [Fact]
    public void DashingAnUnrepresentableDistanceReportsOverflow()
    {
        var page = new PictureBuilder(new(2e307, 2e307));
        page.DrawLine(new(-7e307, -7e307), new(7e307, 7e307),
            new(Colors.Black, 2e307) { Dashes = [1e308, 5e307] });
        Assert.Throws<OverflowException>(() => Rasterizer.Render(page.Build(), scale: 1e-307, cancellationToken: Token));
    }

    [Fact]
    public void ADashCanCrossACornerWhenTheTotalDistanceOverflows()
    {
        // In pixels the second dash starts at 14, turns at 15 and ends at 22, seven pixels down the second side.
        // Its distance from the start in path units would overflow.
        var page = new PictureBuilder(new(1.7e308, 1.4e308));
        page.DrawPolyline([new(0, 1e307), new(1.5e308, 1e307), new(1.5e308, 1.3e308)],
            new(Colors.Black, 2e307) { Dashes = [8e307, 6e307], Join = LineJoin.Bevel });
        using var image = Rasterizer.Render(page.Build(), scale: 1e-307, cancellationToken: Token);
        Assert.Equal(255, image.GetRowSpan(7)[(15 * 4) + 3]);
        Assert.Equal(0, image.GetRowSpan(8)[(15 * 4) + 3]);
    }

    [Fact]
    public void ARoundDotCanBeEnlargedFromSubnormalCoordinates()
    {
        var page = new PictureBuilder(new(3e-308, 3e-308));
        var center = new PointD(1.5e-308, 1.5e-308);
        page.DrawLine(center, center, new(Colors.Black, 2e-308) { Cap = LineCap.Round });
        using var image = Rasterizer.Render(page.Build(), scale: 1e308, cancellationToken: Token);
        // A circle of radius one centered in the middle pixel covers all of it.
        Assert.Equal(255, image.GetRowSpan(1)[7]);
    }

    [Fact]
    public void ASubnormalTangentDoesNotStretchASquareCap()
    {
        var path = new PathBuilder();
        path.MoveTo(default);
        path.CubicTo(new(double.Epsilon, double.Epsilon), new(1, 1), new(2, 2));
        var child = new PictureBuilder(new(2, 2));
        child.DrawPath(path.Build(), new(Colors.Black, 6) { Cap = LineCap.Square });
        var page = new PictureBuilder(new(12, 12));
        page.DrawPicture(child.Build(), Affine2D.CreateTranslation(7.5, 7.5));
        using var image = Rasterizer.Render(page.Build(), cancellationToken: Token);
        // The cap reaches three units back along the diagonal, ending at x + y = 15 - 3 sqrt(2).
        Assert.Equal(0, image.GetRowSpan(4)[(4 * 4) + 3]);
        Assert.Equal(255, image.GetRowSpan(6)[(6 * 4) + 3]);
    }

    [Fact]
    public void AClosedDashCanJoinAcrossSeveralSides()
    {
        var path = new PathBuilder();
        path.MoveTo(new(2, 2));
        path.LineTo(new(10, 2));
        path.LineTo(new(10, 10));
        path.LineTo(new(2, 10));
        path.Close();
        var page = new PictureBuilder(new(12, 12));
        page.DrawPath(path.Build(), new(Colors.Black, 2) { Dashes = [12, 9] });
        using var bitmap = Rasterizer.Render(page.Build(), cancellationToken: Token);
        Assert.Equal(255, bitmap.GetRowSpan(1)[7]);
        Assert.Equal(0, bitmap.GetRowSpan(8)[43]);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1.0000000000000002, 255)]
    [InlineData(1.000000000001, 255)]
    public void RoundingAGapDoesNotAddADotAtTheEndOfTheLine(double end, int alpha)
    {
        // Ten gaps of 0.1 end at 1. The next dot appears only if the line goes farther.
        var page = new PictureBuilder(new(1.1, 0.1));
        page.DrawLine(new(0, 0.05), new(end, 0.05),
            new(Colors.Black, 0.04) { Dashes = [0, 0.1], Cap = LineCap.Square });
        using var image = Rasterizer.Render(page.Build(), scale: 100, cancellationToken: Token);
        Assert.Equal(255, image.GetRowSpan(5)[(90 * 4) + 3]);
        Assert.Equal(alpha, image.GetRowSpan(5)[(100 * 4) + 3]);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1.0000000000000002, 255)]
    public void SplittingALineInsideAGapKeepsTheLastDotInPlace(double end, int alpha)
    {
        // The gap runs from 0 to 1, across eight intermediate vertices.
        var path = new PathBuilder();
        path.MoveTo(new(0, 0.05));
        for (var i = 1; i < 9; i++)
        {
            path.LineTo(new(i / 9.0, 0.05));
        }

        path.LineTo(new(end, 0.05));
        var page = new PictureBuilder(new(1.1, 0.1));
        page.DrawPath(path.Build(), new(Colors.Black, 0.04) { Dashes = [0, 1], Cap = LineCap.Square });
        using var image = Rasterizer.Render(page.Build(), scale: 100, cancellationToken: Token);
        Assert.Equal(255, image.GetRowSpan(5)[3]);
        Assert.Equal(alpha, image.GetRowSpan(5)[(100 * 4) + 3]);
    }

    [Fact]
    public void TheDashCycleIncludesShortGapsAfterALongOne()
    {
        // Each short gap is half the distance from 1 to the next double. Together they complete the cycle.
        var gap = Math.ScaleB(1, -53);
        var pen = new Pen(Colors.Black, 2)
        {
            Dashes = [0, 1, 0, gap, 0, gap],
            DashPhase = Math.BitIncrement(1),
            Cap = LineCap.Square,
        };
        var page = new PictureBuilder(new(2, 2));
        page.DrawLine(new(1, 1), new(1, 1), pen);
        using var image = Rasterizer.Render(page.Build(), cancellationToken: Token);
        Assert.Equal(255, image.GetRowSpan(0)[3]);
    }

    [Theory]
    [InlineData(1, 255)]
    [InlineData(-1, 255)]
    [InlineData(1.0000000000000002, 0)]
    [InlineData(-1.0000000000000002, 0)]
    public void APhaseAtADotKeepsItFromEitherDirection(double phase, int alpha)
    {
        // The first three gaps add up to exactly 1, as do the last three. Subtracting either of the two
        // short gaps from 1 rounds back to 1. The dot at either end of the middle gap has only its caps.
        var shortGap = Math.ScaleB(1, -54);
        var longGap = Math.BitDecrement(1);
        var pen = new Pen(Colors.Black, 2)
        {
            Dashes = [0, shortGap, 0, shortGap, 0, longGap, 0, 1, 0, longGap, 0, shortGap, 0, shortGap],
            DashPhase = phase,
            Cap = LineCap.Square,
        };
        var page = new PictureBuilder(new(2, 2));
        page.DrawLine(new(1, 1), new(1, 1), pen);
        using var image = Rasterizer.Render(page.Build(), cancellationToken: Token);
        Assert.Equal(alpha, image.GetRowSpan(0)[3]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ARoundedBoundaryDoesNotStartTheNextDash(double phase)
    {
        // After the first gap the distance rounds up to 1. Only the following dash reaches it.
        var step = Math.ScaleB(1, -54);
        var pen = new Pen(Colors.Black, 2)
        {
            Dashes = [Math.BitDecrement(1), step, step, 1],
            DashPhase = phase,
            Cap = LineCap.Square,
        };
        var page = new PictureBuilder(new(2, 2));
        page.DrawLine(new(1, 1), new(1.5, 1), pen);
        using var image = Rasterizer.Render(page.Build(), cancellationToken: Token);
        Assert.Equal(0, image.GetRowSpan(0)[3]);
    }

    [Theory]
    [InlineData(1, 1, 255)]
    [InlineData(1, 3, 0)]
    [InlineData(-1, 1, 0)]
    [InlineData(-1, 3, 255)]
    public void ADotCanFallOnEitherSideOfARoundedBoundary(double phase, int steps, int alpha)
    {
        // From either end the second boundary is 1 ± 2^-54. Both distances round to 1.
        // The pattern starts with a dash and ends with a gap after the second pass.
        var longer = Math.BitDecrement(1);
        var shorter = Math.ScaleB(steps, -54);
        var pen = new Pen(Colors.Black, 2)
        {
            Dashes = [longer, shorter, 1, shorter, longer],
            DashPhase = phase,
            Cap = LineCap.Square,
        };
        var page = new PictureBuilder(new(2, 2));
        page.DrawLine(new(1, 1), new(1, 1), pen);
        using var image = Rasterizer.Render(page.Build(), cancellationToken: Token);
        Assert.Equal(alpha, image.GetRowSpan(0)[3]);
    }

    [Fact]
    public void ANegativePhaseKeepsTheLastUnitOfALongGap()
    {
        // Both patterns end with a gap too long to subtract one from its length in double precision.
        var page = new PictureBuilder(new(6, 2));
        page.DrawLine(new(0, 0.5), new(6, 0.5), new(Colors.Black, 1) { Dashes = [4, 1e20], DashPhase = -1 });
        page.DrawLine(new(0, 1.5), new(6, 1.5), new(Colors.Black, 1) { Dashes = [1e20], DashPhase = -1 });
        using var image = Rasterizer.Render(page.Build(), cancellationToken: Token);
        for (var x = 0; x < 6; x++)
        {
            Assert.Equal(x is 0 or 5 ? 0 : 255, image.GetRowSpan(0)[(x * 4) + 3]);
            Assert.Equal(x == 0 ? 0 : 255, image.GetRowSpan(1)[(x * 4) + 3]);
        }
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(-4, 0)]
    public void ZeroLengthDashesRestartAtEachContourBeforeClipping(double phase, int clipStart)
    {
        var lines = new PathBuilder();
        for (var y = 2; y <= 6; y += 4)
        {
            lines.MoveTo(new(0, y));
            lines.LineTo(new(16, y));
        }

        var child = new PictureBuilder(new(16, 8));
        // Both phases land on a zero-length dash. Its two caps make a square.
        child.DrawPath(lines.Build(), new(Colors.Black, 2) { Dashes = [0, 4, 0, 4], DashPhase = phase, Cap = LineCap.Square });
        var page = new PictureBuilder(new(16, 8));
        page.DrawPicture(child.Build(), Affine2D.Identity, new(clipStart, 0, 13 - clipStart, 8));
        using var bitmap = Rasterizer.Render(page.Build(), cancellationToken: Token);
        foreach (var y in new[] { 2, 6 })
        {
            for (var x = 0; x < 16; x++)
            {
                var covered = x >= clipStart && x is 0 or 3 or 4 or 7 or 8 or 11 or 12;
                Assert.Equal(covered ? 255 : 0, bitmap.GetRowSpan(y)[(x * 4) + 3]);
            }
        }
    }

    [Fact]
    public void IntersectingClipsAndOverlappingSymbolsRespectPaintOrder()
    {
        var shape = new PathBuilder();
        shape.AddEllipse(default, 4, 3);
        var group = new PictureBuilder(new(20, 14));
        group.DrawSymbols(shape.Build(), [new(4, 6), new(9, 6), new(14, 6)], Colors.White, new(Colors.Black, 2));
        var child = new PictureBuilder(new(20, 14));
        child.DrawPicture(group.Build(), new(-1, 0, 0.25, 1, 17, 0), new(3, 3, 14, 7));
        var page = new PictureBuilder(new(24, 24));
        page.DrawPicture(
            child.Build(),
            Affine2D.CreateRotationDegrees(20).Then(Affine2D.CreateTranslation(5, 0)),
            new(6, 0, 12, 8));
        Compare(page.Build());
    }

    [Fact]
    public void ADistantSymbolOriginDoesNotMoveItsDiagonal()
    {
        // The translation puts the diagonal on x = y. The fill includes samples on its left boundary.
        const double distance = 1e20;
        var triangle = new PathBuilder();
        triangle.MoveTo(new(-distance, -distance));
        triangle.LineTo(default);
        triangle.LineTo(new(0, -distance));
        var page = new PictureBuilder(new(8, 8));
        page.DrawSymbols(triangle.Build(), [new(distance, distance)], Colors.Black);
        using var image = Rasterizer.Render(page.Build(), cancellationToken: Token);
        var row = image.GetRowSpan(6);
        Assert.Equal(0, row[(5 * 4) + 3]);
        Assert.Equal(143, row[(6 * 4) + 3]); // 36 of the 64 samples.
        Assert.Equal(255, row[(7 * 4) + 3]);
    }

    [Fact]
    public void CoverageAndOpacityComposeOnceInEncodedSrgb()
    {
        var page = new PictureBuilder(new(4, 1));
        page.FillRectangles([new(0, 0, 1.5, 1), new(0.5, 0, 1.5, 1)], new(255, 0, 0, 128));
        page.FillRectangle(new(1, 0, 1, 1), new(0, 0, 255, 128));
        page.FillRectangle(new(2, 0, 0.5, 1), Colors.Black);
        page.FillRectangle(new(3, 0, 0.125, 1), new(255, 255, 255, 1));
        var picture = page.Build();
        using var bitmap = Rasterizer.Render(picture, cancellationToken: Token);
        Assert.Equal<byte>([255, 0, 0, 128, 85, 0, 170, 192, 0, 0, 0, 128, 0, 0, 0, 0], bitmap.GetRowSpan(0));
        using var opaque = Rasterizer.Render(picture, background: Colors.White, cancellationToken: Token);
        Assert.Equal<byte>([128, 128, 128, 255], opaque.GetRowSpan(0).Slice(8, 4));
    }

    [Fact]
    public void OddStrideLeavesPaddingAloneAndDoesNotNeedItAfterTheLastRow()
    {
        var page = new PictureBuilder(new(2.1, 1.2));
        page.FillRectangle(new(0, 0, 2, 1), Colors.Red);
        var picture = page.Build();
        using var bitmap = Rasterizer.Render(picture, 2, cancellationToken: Token);
        Assert.Equal((5, 3), (bitmap.Width, bitmap.Height));
        var copy = Enumerable.Repeat((byte)73, 66).ToArray();
        var direct = copy.ToArray();
        bitmap.CopyPixelsTo(copy, 23);
        Rasterizer.RenderInto(picture, direct, 23, 2, cancellationToken: Token);
        Assert.Equal(copy, direct);
        Assert.Equal<byte>([73, 73, 73], direct.AsSpan(20, 3));
        Assert.Equal<byte>([73, 73, 73], direct.AsSpan(43, 3));
        Assert.Equal<byte>([255, 0, 0, 255], direct.AsSpan(0, 4));
        Assert.Equal(new byte[20], direct[46..]);
        Assert.Throws<ArgumentOutOfRangeException>(() => bitmap.GetRowSpan(3));
        bitmap.Dispose();
        bitmap.Dispose();
        Assert.Equal((5, 3, 20), (bitmap.Width, bitmap.Height, bitmap.RowBytes));
        Assert.Throws<ObjectDisposedException>(() => bitmap.GetRowSpan(0));
        Assert.Throws<ObjectDisposedException>(() => bitmap.CopyPixelsTo(copy, 23));
    }

    [Fact]
    public async Task CompetingDisposalsReturnTheOwnerOnlyOnce()
    {
        using var owner = new BlockingOwner();
        using var bitmap = new RasterBitmap(new(1, 1), owner);
        try
        {
            var first = Task.Run(bitmap.Dispose, Token);
            await owner.FirstDisposalStarted.Task.WaitAsync(Token);
            var second = Task.Run(bitmap.Dispose, Token);

            try
            {
                await second.WaitAsync(Token);
            }
            finally
            {
                owner.ReleaseFirstDisposal.TrySetResult();
            }

            await first.WaitAsync(Token);

            Assert.Equal(1, owner.Disposals);
        }
        finally
        {
            owner.ReleaseFirstDisposal.TrySetResult();
        }
    }

    [Fact]
    public void WholeRowsGiveTheSameCoverageAsIndividuallyClippedSamples()
    {
        var page = new PictureBuilder(new(19, 13));
        page.FillRectangles([new(0.375, 1, 7, 7), new(3, 3, 9.5, 8), new(12.5, 3, 7, 8)], new(10, 20, 30, 127));
        var picture = page.Build();
        var clipped = new PictureBuilder(picture.Size);
        clipped.DrawPicture(picture, Affine2D.Identity, new(0, 0, 19, 13));
        using var fast = Rasterizer.Render(picture, cancellationToken: Token);
        using var general = Rasterizer.Render(clipped.Build(), cancellationToken: Token);
        for (var y = 0; y < fast.Height; y++)
        {
            Assert.Equal(general.GetRowSpan(y), fast.GetRowSpan(y));
        }
    }

    [Fact]
    public void LargeOffPageEdgesAndBandBoundariesDoNotMoveMarks()
    {
        var page = new PictureBuilder(new(1024, 260));
        page.FillRectangle(new(-1e20, 255.5, 2e20, 1), Colors.Red);
        using var bitmap = Rasterizer.Render(page.Build(), cancellationToken: Token);
        foreach (var y in new[] { 254, 255, 256, 257 })
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                Assert.Equal(y is 255 or 256 ? 128 : 0, bitmap.GetRowSpan(y)[(4 * x) + 3]);
            }
        }
    }

    [Fact]
    public void APositivePageStillOccupiesOnePixelWhenTheScaledSizeUnderflows()
    {
        var picture = new PictureBuilder(new(double.Epsilon, double.Epsilon)).Build();
        using var bitmap = Rasterizer.Render(picture, 0.5, Colors.White, Token);

        Assert.Equal(1, bitmap.Width);
        Assert.Equal(1, bitmap.Height);
        Assert.Equal<byte>([255, 255, 255, 255], bitmap.GetRowSpan(0));
    }

    [Fact]
    public void InvalidDimensionsAndBuffersFailBeforeWriting()
    {
        var picture = new PictureBuilder(new(3, 2)).Build();
        var bytes = Enumerable.Repeat((byte)37, 24).ToArray();
        foreach (var scale in new[] { 0, -1, double.NaN, double.PositiveInfinity, double.MaxValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Rasterizer.Render(picture, scale, cancellationToken: Token));
        }

        foreach (var size in new SizeD[] { new(0, 1), new(1, 0), new(9000, 9000), new(1, 65537) })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Rasterizer.Render(new PictureBuilder(size).Build(), cancellationToken: Token));
        }

        Assert.Throws<ArgumentException>(() => Rasterizer.RenderInto(picture, bytes, int.MaxValue, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => Rasterizer.RenderInto(picture, bytes, 13, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rasterizer.RenderInto(picture, bytes, 11, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() =>
            Rasterizer.RenderInto(picture, bytes, 12, cancellationToken: new(true)));
        Assert.All(bytes, value => Assert.Equal(37, value));
    }

    [Fact]
    public void GeometryThatCannotBeSubdividedOrDashedIsRejected()
    {
        var curve = new PathBuilder();
        curve.MoveTo(new(0, 0));
        curve.QuadraticTo(new(1e12, 1e12), new(0, 1));
        var page = new PictureBuilder(new(4, 4));
        page.FillPath(curve.Build(), Colors.Black);
        Assert.Throws<RasterizationException>(() => Rasterizer.Render(page.Build(), cancellationToken: Token));

        var line = new PictureBuilder(new(4, 4));
        line.DrawLine(new(0, 1), new(4, 1), new(Colors.Black, 1) { Dashes = [1, double.Epsilon] });
        Assert.Throws<RasterizationException>(() => Rasterizer.Render(line.Build(), cancellationToken: Token));
    }

    [Fact]
    public void AReflectedClipIncludesItsStartAndExcludesItsEnd()
    {
        var child = new PictureBuilder(new(2, 1));
        child.FillRectangle(new(0, 0, 2, 1), Colors.Red);
        var page = new PictureBuilder(new(2, 1));
        // Both edges land on sample centers. The left pixel loses the sample at 0.9375.
        page.DrawPicture(child.Build(), new(-1, 0, 0, 1, 2, 0), new(0.0625, 0, 1, 1));
        using var image = Rasterizer.Render(page.Build(), cancellationToken: Token);
        Assert.Equal<byte>([0, 0, 0, 0, 255, 0, 0, 255], image.GetRowSpan(0));
    }

    [Fact]
    public void ExcessiveNestingIsRejectedBeforeStackExhaustion()
    {
        var page = new PictureBuilder(new(1, 1));
        page.FillRectangle(new(0, 0, 1, 1), Colors.Red);
        for (var i = 0; i < 300; i++)
        {
            var child = page.Build();
            page = new(new(1, 1));
            page.DrawPicture(child, Affine2D.Identity);
        }

        Assert.Throws<RasterizationException>(() => Rasterizer.Render(page.Build(), cancellationToken: Token));
    }

    internal static void AssertMatches(PixelImage expected, RasterBitmap bitmap, double tolerance)
    {
        Assert.Equal((expected.Width, expected.Height), (bitmap.Width, bitmap.Height));
        for (var y = 0; y < bitmap.Height; y++)
        {
            var row = bitmap.GetRowSpan(y);
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = row.Slice(x * 4, 4);
                var alpha = pixel[3] / 255f;
                var actual = new Vector4(pixel[0] / 255f, pixel[1] / 255f, pixel[2] / 255f, 1) * alpha;
                expected.AssertPixel(x, y, actual, tolerance);
            }
        }
    }

    private static void Compare(Picture picture)
    {
        var expected = PixelImage.Render(picture, 1);
        using var bitmap = Rasterizer.Render(picture, cancellationToken: Token);
        // Independent subdivisions can move the boundary across one row of samples, plus RGBA rounding.
        AssertMatches(expected, bitmap, (1.0 / PixelImage.PointsAcross) + (1.0 / 255));
    }

    private sealed class BlockingOwner : IMemoryOwner<byte>
    {
        private int _disposals;

        public Memory<byte> Memory => new byte[4];
        public int Disposals => _disposals;
        public TaskCompletionSource FirstDisposalStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseFirstDisposal { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Dispose()
        {
            if (Interlocked.Increment(ref _disposals) == 1)
            {
                FirstDisposalStarted.TrySetResult();
                ReleaseFirstDisposal.Task.Wait(Token);
            }
        }
    }
}

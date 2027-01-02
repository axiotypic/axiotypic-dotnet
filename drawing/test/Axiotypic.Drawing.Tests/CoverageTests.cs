// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Drawing.Raster;
using Axiotypic.Testing;

namespace Axiotypic.Drawing.Tests;

public class CoverageTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public void SplittingADiagonalKeepsTheSamplesOnItsEdge(int many)
    {
        // On x = y the left edge includes the sample at 1.8125. Dividing by 7 before multiplying
        // by 7 can put the edge just to its right.
        CheckSplit(many, default, new(2, 2), new(7, 7), x: 1, y: 1, samples: 36);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public void SplittingAFractionalEdgeKeepsItsMidpointSample(int many)
    {
        // The triangle owns the midpoint sample and the three samples to its right in the same pixel.
        CheckSplit(many, new(0.0625, 0.0325), new(4.5625, 0.0625), new(9.0625, 0.0925), x: 4, y: 0, samples: 4);
    }

    [Fact]
    public void AnEdgeCanCrossASampleWhenItsHeightIsExtreme()
    {
        // The midpoint is x = 1/4 even when multiplying the distance from the top by the width
        // would underflow or overflow.
        var tiny = new Shape.Edge(0, -double.Epsilon, 0.5, double.Epsilon, 1);
        Assert.Equal(0.25, tiny.At(0));
        var tall = new Shape.Edge(-2, -8e307, 2.5, 8e307, 1);
        Assert.Equal(0.25, tall.At(0));
    }

    [Theory]
    [InlineData(-1e20, 8)]
    [InlineData(-1e20, 1e20)]
    public void ALongDiagonalKeepsItsPositionOnThePage(double top, double bottom)
    {
        // At y = 6.5 the left edge is x = 6.5, regardless of how far away its ends are.
        var path = new PathBuilder();
        path.MoveTo(new(top, top));
        path.LineTo(new(bottom, bottom));
        path.LineTo(new(bottom, top));
        var token = TestContext.Current.CancellationToken;
        var limit = new WorkLimit(token);
        var shape = Shape.Create(path.Build(), Affine2D.Identity, null, limit);
        var row = new Vector4[8];
        new Scanlines(8, limit, token).Paint(row, 6, shape, default, null, Vector4.One);
        Assert.Equal(Vector4.Zero, row[5]);
        Assert.Equal(36f / 64, row[6].W);
        Assert.Equal(Vector4.One, row[7]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALongTranslationKeepsTheShortOffsetOnTheOtherAxis(bool horizontal)
    {
        // Each translation puts the left edge on x = y + 2. Adding the two pixels to a distant endpoint loses them.
        const double Far = 1e20;
        var offset = horizontal ? new PointD(Far, -2) : new PointD(2, Far);
        var left = horizontal ? -2 * Far : -Far;
        var top = horizontal ? -Far : -2 * Far;
        var path = new PathBuilder();
        path.MoveTo(new(left, top));
        path.LineTo(new(left + (2 * Far), top + (2 * Far)));
        path.LineTo(new(left + (2 * Far), top));
        var token = TestContext.Current.CancellationToken;
        var limit = new WorkLimit(token);
        var shape = Shape.Create(path.Build(), Affine2D.Identity, null, limit);
        foreach (var many in new[] { 0, int.MaxValue })
        {
            var row = new Vector4[8];
            var scanner = new Scanlines(8, limit, token) { ManyCrossings = many };
            scanner.Paint(row, 4, shape, offset, null, Vector4.One);
            Assert.Equal(Vector4.Zero, row[5]);
            Assert.Equal(36f / 64, row[6].W);
            Assert.Equal(Vector4.One, row[7]);
        }
    }

    [Fact]
    public void AShortSegmentCanBecomeAWholePixel()
    {
        var path = new PathBuilder();
        path.MoveTo(new(0, 1));
        path.LineTo(new(1e-10, 1));
        var token = TestContext.Current.CancellationToken;
        var limit = new WorkLimit(token);
        var shape = Shape.Create(path.Build(), Affine2D.CreateScale(1e10, 1), new(Colors.White, 2), limit);
        var row = new Vector4[2];
        new Scanlines(2, limit, token).Paint(row, 0, shape, default, null, Vector4.One);
        Assert.Equal(Vector4.One, row[0]);
        Assert.Equal(Vector4.Zero, row[1]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AStrokeAndItsClipCoverTheSameSamplesAcrossBands(int scale)
    {
        // A bevel at a right angle, a square cap and a dash across the corner.
        var path = new PathBuilder();
        path.MoveTo(new(2, 8));
        path.LineTo(new(2, 2));
        path.LineTo(new(9, 2));
        var line = path.Build();
        var pen = new Pen(Colors.White, 2) { Join = LineJoin.Bevel, Cap = LineCap.Square, Dashes = [8, 3] };
        var clip = new RectD(1.25, 1.5, 9, 7);
        var child = new PictureBuilder(new(10, 10));
        child.DrawPath(line, pen);
        var page = new PictureBuilder(new(10, 10));
        page.DrawPicture(child.Build(), Affine2D.Identity, clip);
        var expected = PixelImage.Render(page.Build(), scale);

        var token = TestContext.Current.CancellationToken;
        var limit = new WorkLimit(token);
        var shape = Shape.Create(line, Affine2D.CreateScale(scale), pen, limit);
        var scanner = new Scanlines(expected.Width, limit, token);
        var window = new Clip(clip, Affine2D.CreateScale(1.0 / scale), null);
        var row = new Vector4[expected.Width];
        for (var y = 0; y < expected.Height; y++)
        {
            Array.Clear(row);
            scanner.Paint(row, y, shape, default, window, Vector4.One);
            for (var x = 0; x < row.Length; x++)
            {
                Assert.Equal(expected[x, y], row[x]);
            }
        }
    }

    [Theory]
    [InlineData(FillRule.NonZero)]
    [InlineData(FillRule.EvenOdd)]
    public void AnOpenPathCrossingItselfOwnsEachDiagonalSampleOnce(FillRule rule)
    {
        var path = new PathBuilder(rule);
        path.MoveTo(new(1, 1));
        path.LineTo(new(8, 8));
        path.LineTo(new(8, 1));
        path.LineTo(new(1, 8));
        var token = TestContext.Current.CancellationToken;
        var limit = new WorkLimit(token);
        var shape = Shape.Create(path.Build(), Affine2D.Identity, null, limit);
        var scanner = new Scanlines(9, limit, token);
        var row = new Vector4[9];
        scanner.Paint(row, 2, shape, default, null, Vector4.One);

        // The eight subrows include 1 through 8 samples on the left edge, 7 through 0 on the right.
        Assert.Equal(36f / 64, row[6].W);
        Assert.Equal(28f / 64, row[2].W);
        Assert.Equal(Vector4.Zero, row[4]);
    }

    [Theory]
    [InlineData(200, 64)]
    [InlineData(8192, 64)]
    [InlineData(65536, 512)]
    public void AWideRowNeedsMoreCrossingsBeforeTheyAreCounted(int width, int expected)
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(expected, new Scanlines(width, new(token), token).ManyCrossings);
    }

    [Theory]
    [InlineData(FillRule.NonZero)]
    [InlineData(FillRule.EvenOdd)]
    public void CountingCrossingsCoversTheSameSamplesAsSortingThem(FillRule rule)
    {
        const int width = 97;
        const int height = 24;
        var token = TestContext.Current.CancellationToken;
        var random = new GeneratedNumbers(rule == FillRule.NonZero ? 5UL : 6UL);
        var different = 0;
        for (var i = 0; i < 60; i++)
        {
            // Contours run both ways, cross themselves, share corners on sample centers and leave the page.
            var path = new PathBuilder(rule);
            for (var contour = 0; contour < 1 + (i % 4); contour++)
            {
                path.MoveTo(Point());
                for (var corner = 0; corner < 2 + (3 * (i % 7)); corner++)
                {
                    path.LineTo(Point());
                }

                path.Close();
            }

            var pen = i % 3 == 0 ? new Pen(Colors.Black, 0.2 + random.Next(0, 5)) { Join = LineJoin.Round, Cap = LineCap.Round } : null;
            var shape = Shape.Create(path.Build(), Affine2D.Identity, pen, new(token));
            Assert.True(Affine2D.CreateRotationDegrees(i).TryInvert(out var inverse));
            var clip = i % 2 == 0 ? null : new Clip(new(10, -20, 60, 40), inverse, null);
            var offset = new PointD(i % 5 == 0 ? random.Next(-5, 5) : 0, 0);
            var sorted = Paint(int.MaxValue);
            var counted = Paint(0);

            Assert.Equal(sorted, counted);
            different += sorted.Distinct().Count() > 2 ? 1 : 0;

            // Paint twice with one instance, so that anything left over from the first time would show.
            Vector4[] Paint(int many)
            {
                var pixels = new Vector4[width * height];
                var scanner = new Scanlines(width, new(token), token) { ManyCrossings = many };
                scanner.Paint(pixels, 0, shape, offset, clip, new(0.1f, 0.2f, 0.3f, 0.4f));
                scanner.Paint(pixels, 0, shape, default, null, new(0.3f, 0, 0.1f, 0.5f));
                return pixels;
            }
        }

        // The comparison means something only if most of the pictures have marks and edges.
        Assert.InRange(different, 45, 60);

        PointD Point() => new(Math.Round(random.Next(-30, width + 30) * 16) / 16, Math.Round(random.Next(-6, height + 6) * 16) / 16);
    }

    [Fact]
    public void EdgesThatHaveEndedDoNotMakeSparseRowsDense()
    {
        // Each row has 32 crossings, half of what it takes to count them. The edges of the first end where the second starts.
        const int width = 8192;
        const int height = 3;
        var path = new PathBuilder();
        for (var row = 0; row < 2; row++)
        {
            for (var i = 0; i < 16; i++)
            {
                path.MoveTo(new(3 * i, row));
                path.LineTo(new((3 * i) + 1, row));
                path.LineTo(new((3 * i) + 1, row + 1));
                path.LineTo(new(3 * i, row + 1));
                path.Close();
            }
        }

        var page = new PictureBuilder(new(width, height));
        page.FillPath(path.Build(), Colors.Black);
        var picture = page.Build();
        var pixels = new byte[width * height * 4];
        Render();

        var allocated = AllocationCounter.Allocated(Render);

        // The counters alone would take 270,000 bytes.
        Assert.InRange(allocated, 0, 100_000);

        object Render()
        {
            Rasterizer.RenderInto(picture, pixels, width * 4, cancellationToken: TestContext.Current.CancellationToken);
            return pixels;
        }
    }

    [Fact]
    public void ADenseLineAgreesWithIndependentSamples()
    {
        // Every scanline has far more crossings than the limit for counting. The line is translucent and crosses itself.
        var random = new GeneratedNumbers(7);
        var points = new PointD[400];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new(2 + (i * 0.09), random.Next(2, 22));
        }

        var page = new PictureBuilder(new(40, 24));
        page.DrawPolyline(points, new Pen(new(0, 90, 180, 120), 0.6) { Join = LineJoin.Bevel });
        var picture = page.Build();
        using var bitmap = Rasterizer.Render(picture, cancellationToken: TestContext.Current.CancellationToken);

        var expected = PixelImage.Render(picture, 1);
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                Assert.Equal(expected[x, y].W * 255, bitmap.GetRowSpan(y)[(x * 4) + 3], 0.51);
            }
        }

        // No pixel is darker than the pen, however often the line crosses it.
        Assert.Equal(120, Enumerable.Range(0, bitmap.Height).Max(y => bitmap.GetRowSpan(y).ToArray().Where((_, i) => i % 4 == 3).Max()));
    }

    private static void CheckSplit(int many, PointD start, PointD middle, PointD end, int x, int y, int samples)
    {
        var token = TestContext.Current.CancellationToken;
        var limit = new WorkLimit(token);
        var width = (int)Math.Ceiling(end.X);
        var scanner = new Scanlines(width, limit, token) { ManyCrossings = many };
        foreach (var split in new[] { false, true })
        {
            var path = new PathBuilder();
            path.MoveTo(start);
            if (split)
            {
                path.LineTo(middle);
            }

            path.LineTo(end);
            path.LineTo(new(end.X, start.Y));
            var shape = Shape.Create(path.Build(), Affine2D.Identity, null, limit);
            var row = new Vector4[width];
            scanner.Paint(row, y, shape, default, null, Vector4.One);
            Assert.Equal(samples / 64f, row[x].W);
        }
    }
}

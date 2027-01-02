// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Drawing.Tests;

/// <summary>Tests strokes with many points, which are painted part by part instead of from a list of edges.</summary>
public class LongStrokeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(LineCap.Butt, LineJoin.Miter, false)]
    [InlineData(LineCap.Butt, LineJoin.Round, true)]
    [InlineData(LineCap.Butt, LineJoin.Bevel, true)]
    [InlineData(LineCap.Round, LineJoin.Miter, true)]
    [InlineData(LineCap.Round, LineJoin.Round, false)]
    [InlineData(LineCap.Round, LineJoin.Bevel, true)]
    [InlineData(LineCap.Square, LineJoin.Miter, true)]
    [InlineData(LineCap.Square, LineJoin.Round, true)]
    [InlineData(LineCap.Square, LineJoin.Bevel, false)]
    public void PartsCoverTheSameSamplesAsEdges(LineCap cap, LineJoin join, bool dashed)
    {
        const int width = 101;
        const int height = 40;
        const int rows = 16;
        var random = new GeneratedNumbers((ulong)(1 + (int)cap + (3 * (int)join) + (dashed ? 9 : 0)));
        var partlyCovered = 0;
        for (var i = 0; i < 40; i++)
        {
            var pen = new Pen(Colors.Black, i % 5 == 0 ? 30 : random.Next(0.1, 6))
            {
                Cap = cap,
                Join = join,
                Dashes = dashed ? [7, 3, 0, 4] : [],
            };
            var transform = (i % 4) switch
            {
                0 => Affine2D.Identity,
                1 => new(-1.5, 0, 0, 0.75, width, 3),
                2 => Affine2D.CreateRotationDegrees(33),
                _ => new(1.2, 0.3, -0.6, 0.5, 20, 4),
            };
            var path = Path(i);
            var edges = Shape.Create(path, transform, pen, new(Token));
            var parts = Shape.Create(path, transform, pen, new(Token), 0);
            Assert.Null(edges.Parts);
            Assert.NotNull(parts.Parts);
            Assert.Empty(parts.Edges);

            Assert.True(Affine2D.CreateRotationDegrees(i).TryInvert(out var inverse));
            var clip = i % 2 == 0 ? null : new Clip(new(10, -20, 60, 50), inverse, null);
            var expected = new Vector4[width * height];
            var actual = new Vector4[width * height];
            var scanner = new Scanlines(width, new(Token), Token);
            var mask = new SampleMask(width, rows, new(Token), Token);

            // Paint twice, in bands and with one mask, so that anything left over from the first time would show.
            foreach (var color in new Vector4[] { new(0.1f, 0.2f, 0.3f, 0.4f), new(0.3f, 0, 0.1f, 0.5f) })
            {
                for (var top = 0; top < height; top += rows)
                {
                    var band = (top * width)..(Math.Min(height, top + rows) * width);
                    scanner.Paint(expected.AsSpan(band), top, edges, default, clip, color);
                    mask.Paint(actual.AsSpan(band), top, parts.Parts, clip, color);
                }
            }

            Assert.Equal(expected, actual);
            partlyCovered += expected.Distinct().Count() > 2 ? 1 : 0;
        }

        // The comparison means something only if most of the pictures have marks and edges.
        Assert.InRange(partlyCovered, 30, 40);

        Path2D Path(int i)
        {
            var path = new PathBuilder();
            var last = new PointD(50, 20);
            for (var j = 0; j < 2 + (i * 3); j++)
            {
                // Points repeat, turn straight back, lie on centers of samples and leave the page.
                last = (j % 6) switch
                {
                    1 when j > 6 => last,
                    2 => new(last.X, Sixteenth(-10, height + 10)),
                    3 => new(Sixteenth(-30, width + 30), last.Y),
                    _ => new(Sixteenth(-30, width + 30), Sixteenth(-10, height + 10)),
                };
                if (j == 0)
                {
                    path.MoveTo(last);
                }
                else if (j % 11 == 10)
                {
                    path.QuadraticTo(new(random.Next(0, width), random.Next(0, height)), last);
                }
                else
                {
                    path.LineTo(last);
                }
            }

            if (i % 3 == 0)
            {
                path.Close();
            }

            return path.Build();
        }

        double Sixteenth(double low, double high) => Math.Round(random.Next(low, high) * 16) / 16;
    }

    [Fact]
    public void AJaggedLineOf100000ValuesFitsInAPng()
    {
        // Listed as edges, this stroke needs about 2.4 million, which is more than the limit.
        using var file = new MemoryStream();

        PngWriter.Write(Noise(100_000, new(Colors.Black, 2) { Cap = LineCap.Round, Join = LineJoin.Round }), file, 2, cancellationToken: Token);

        Assert.NotEqual(0, file.Length);
    }

    [Fact]
    public void ATranslucentLineIsNoDarkerWhereItCrossesItself()
    {
        var picture = Noise(5000, new(new(0, 0, 0, 100), 2) { Cap = LineCap.Round, Join = LineJoin.Round });

        using var bitmap = Rasterizer.Render(picture, cancellationToken: Token);

        var darkest = 0;
        var covered = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var alpha = bitmap.GetRowSpan(y)[(x * 4) + 3];
                darkest = Math.Max(darkest, alpha);
                covered += alpha == 100 ? 1 : 0;
            }
        }

        Assert.Equal(100, darkest);
        Assert.InRange(covered, bitmap.Width * bitmap.Height / 2, int.MaxValue);
    }

    [Fact]
    public void OnlyALongPathWithOrdinaryCoordinatesUsesParts()
    {
        Assert.Null(Create(StrokeParts.MinimumPoints - 1, 1).Parts);
        Assert.NotNull(Create(StrokeParts.MinimumPoints, 1).Parts);
        Assert.Null(Create(StrokeParts.MinimumPoints, 1e9).Parts);

        static Shape Create(int points, double scale)
        {
            var path = new PathBuilder();
            path.MoveTo(new(0, 0));
            for (var i = 1; i < points; i++)
            {
                path.LineTo(new(i, i % 2));
            }

            return Shape.Create(path.Build(), Affine2D.CreateScale(scale), new(Colors.Black, 1), new(Token), StrokeParts.MinimumPoints);
        }
    }

    [Fact]
    public void TooManyPartsStillReachTheLimitOnEdges()
    {
        // Each dash adds a segment and two caps, and every part counts as two edges.
        var picture = Noise(10_000, new(Colors.Black, 2) { Cap = LineCap.Round, Dashes = [1, 1] });

        var error = Assert.Throws<RasterizationException>(() => Rasterizer.Render(picture, cancellationToken: Token));

        Assert.Equal(RasterizationFailureReason.TooManyEdges, error.Reason);
    }

    [Fact]
    public void AJoinWithoutHeightDoesNotCountTowardTheLimitOnEdges()
    {
        // Where an upright line turns straight back, the three corners of a bevel are level. Two edges for each of these
        // joins would bring the two lines to 2.4 million.
        var path = new PathBuilder();
        path.MoveTo(new(1, 1));
        for (var i = 1; i < 300_000; i++)
        {
            path.LineTo(new(1, 1 + (i % 2)));
        }

        var line = path.Build();
        var page = new PictureBuilder(new(4, 4));
        page.DrawPath(line, new(Colors.Black, 1) { Join = LineJoin.Bevel });
        page.DrawPath(line, new(Colors.Black, 1) { Join = LineJoin.Bevel });

        using var bitmap = Rasterizer.Render(page.Build(), cancellationToken: Token);

        // The line covers half of each of the two pixels beside it, twice.
        Assert.Equal([191, 191, 0, 0], Enumerable.Range(0, 4).Select(x => (int)bitmap.GetRowSpan(1)[(x * 4) + 3]));
        Assert.Equal([0, 0, 0, 0], Enumerable.Range(0, 4).Select(x => (int)bitmap.GetRowSpan(2)[(x * 4) + 3]));
    }

    [Theory]
    [InlineData(LineJoin.Bevel, 1, 400)]
    [InlineData(LineJoin.Round, 2_000_000, 1_000_000)]
    public void PartsStillReachTheLimitOnWork(LineJoin join, double width, double right)
    {
        // The thin line crosses every row. The round joins of the wide one have hundreds of edges each, all off the page,
        // so that only making them takes time.
        var path = new PathBuilder();
        path.MoveTo(new(right, 0));
        for (var i = 1; i < 300; i++)
        {
            path.LineTo(new(right + (i % 4), i % 2 * 1024));
        }

        var pen = new Pen(Colors.Black, width) { Join = join };
        Paint(1_000_000_000);
        var error = Assert.Throws<RasterizationException>(() => Paint(100_000));

        Assert.Equal(RasterizationFailureReason.TooMuchScanlineWork, error.Reason);

        void Paint(int left)
        {
            var limit = new WorkLimit(Token);
            var shape = Shape.Create(path.Build(), Affine2D.Identity, pen, limit, 0);
            limit.Scan(1_000_000_000 - left);
            new SampleMask(404, 1024, limit, Token).Paint(new Vector4[404 * 1024], 0, shape.Parts!, null, Vector4.One);
        }
    }

    [Fact]
    public void CancellationStopsThePartsOfAStroke()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var path = new PathBuilder();
        path.MoveTo(new(0, 0));
        for (var i = 1; i < 2000; i++)
        {
            path.LineTo(new(i % 8, i % 5));
        }

        var limit = new WorkLimit(source.Token);
        var shape = Shape.Create(path.Build(), Affine2D.Identity, new(Colors.Black, 1), limit, 0);
        var mask = new SampleMask(8, 8, limit, source.Token);
        var pixels = new Vector4[64];
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() => mask.Paint(pixels, 0, shape.Parts!, null, Vector4.One));

        // It stops among the parts, before it paints any pixel.
        Assert.All(pixels, pixel => Assert.Equal(Vector4.Zero, pixel));
    }

    private static Picture Noise(int count, Pen pen)
    {
        var random = new GeneratedNumbers(11);
        var points = new PointD[count];
        for (var i = 0; i < count; i++)
        {
            points[i] = new(4 + (312.0 * i / (count - 1)), random.Next(4, 236));
        }

        var page = new PictureBuilder(new(320, 240));
        page.DrawPolyline(points, pen);
        return page.Build();
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Testing;

namespace Axiotypic.Drawing.Tests;

public class InkBoundsTests
{
    private const double Tolerance = 1e-9;

    private static readonly SizeD s_page = new(100, 100);

    [Fact]
    public void CheckingAStraightDiagonalAllocatesNothingForExactSteps()
    {
        var line = Line(default, new(1, 3), new(2, 6), new(5, 15));
        _ = Ink.OfFill(line, Colors.Red);

        var before = AllocationCounter.Start();
        var ink = Ink.OfFill(line, Colors.Red);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Null(ink);
        Assert.Equal(0, allocated);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-590)]
    public void EqualRoundedProductsDoNotHideAThinTriangle(int exponent)
    {
        // (1 - step)(1 + step) differs from 1 by step². The two products round to 1, or to zero after scaling down.
        var step = Math.ScaleB(1, -52);
        var scale = Math.ScaleB(1, exponent);
        var triangle = Line(default, new((1 - step) * scale, scale), new(scale, (1 + step) * scale));

        Assert.Equal(triangle.Bounds, Ink.OfFill(triangle, Colors.Red));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(5, 3)]
    public void AStrokeRoundsHalfItsWidthOutward(int width, int expected)
    {
        var bounds = OfStroke(Line(default, new(0, 1)), new(Colors.Black, width * double.Epsilon));

        Assert.Equal(-expected * double.Epsilon, bounds.X);
        Assert.Equal(expected * double.Epsilon, bounds.Right);
    }

    [Theory]
    [InlineData(0.5, 1)]
    [InlineData(-0.5, 1)]
    [InlineData(1, 1)]
    [InlineData(1.25, 2)]
    public void ScalingATinyPictureKeepsBothEdges(double scale, int expected)
    {
        // Even half the smallest step on either side of zero needs a full step to enclose it.
        var child = Build(builder => builder.FillRectangle(new(-double.Epsilon, 0, 2 * double.Epsilon, 1), Colors.Red));
        var bounds = Of(builder => builder.DrawPicture(child, Affine2D.CreateScale(scale, 1)));

        Assert.Equal(-expected * double.Epsilon, bounds.X);
        Assert.Equal(expected * double.Epsilon, bounds.Right);
    }

    [Fact]
    public void AStrokeReachesHalfItsWidth()
    {
        Assert.Equal(new RectD(8, 18, 34, 4), OfStroke(Line(new(10, 20), new(40, 20)), new(Colors.Black, 4)));
        Assert.Equal(
            new RectD(8, 18, 34, 24),
            OfStroke(Line(new(10, 20), new(40, 40), new(25, 30)), new(Colors.Black, 4) { Join = LineJoin.Round }));
        Assert.Equal(
            new RectD(8, 18, 34, 24),
            OfStroke(Line(new(10, 20), new(40, 40), new(25, 30)), new(Colors.Black, 4) { Join = LineJoin.Bevel }));
    }

    [Fact]
    public void ASquareCapReachesItsCorner()
    {
        var bounds = OfStroke(Line(new(0, 0), new(30, 30)), new(Colors.Black, 4) { Cap = LineCap.Square });

        // The far corner of the cap is √2 × 2 beyond the end, straight along one axis when the line is at 45 degrees.
        Assert.Equal(30 + (2 * Math.Sqrt(2)), bounds.Right, Tolerance);
        Assert.Equal(-2 * Math.Sqrt(2), bounds.Y, Tolerance);
    }

    [Fact]
    public void ASharpCornerCanReachTheMiterLimit()
    {
        // The angle between the lines has a sine of 1/4 at half its size, so the point is exactly at the default limit.
        var rise = Math.Sqrt(15);
        var bounds = OfStroke(Line(new(-1, rise), new(0, 0), new(1, rise)), new(Colors.Black, 2));

        Assert.Equal(-4, bounds.Y, Tolerance);
    }

    [Fact]
    public void OnlyACornerCanReachTheMiterLimit()
    {
        // Two separate lines in one path do not meet. A closed line does, at both ends.
        var separate = new PathBuilder();
        separate.MoveTo(new(0, 0));
        separate.LineTo(new(10, 0));
        separate.MoveTo(new(0, 10));
        separate.LineTo(new(10, 10));
        var closed = new PathBuilder();
        closed.MoveTo(new(0, 0));
        closed.LineTo(new(10, 0));
        closed.Close();
        var dots = new PathBuilder();
        dots.MoveTo(new(0, 0));
        dots.Close();
        dots.MoveTo(new(10, 0));
        dots.Close();

        Assert.Equal(new RectD(-1, -1, 12, 12), OfStroke(separate.Build(), new(Colors.Black, 2)));
        Assert.Equal(new RectD(-4, -4, 18, 8), OfStroke(closed.Build(), new(Colors.Black, 2)));
        Assert.Equal(new RectD(-1, -1, 12, 2), OfStroke(dots.Build(), new(Colors.Black, 2) { Cap = LineCap.Round }));
    }

    [Fact]
    public void SymbolsReachTheirInkAroundEveryPosition()
    {
        var disc = new PathBuilder();
        disc.AddEllipse(new(1, 0), 3, 3);
        PointD[] positions = [new(50, 10), new(10, 40), new(30, 80)];
        var pen = new Pen(Colors.Black, 2) { Join = LineJoin.Round };

        Assert.Equal(new RectD(8, 7, 46, 76), Of(builder => builder.DrawSymbols(disc.Build(), positions, Colors.Red)));
        Assert.Equal(new RectD(7, 6, 48, 78), Of(builder => builder.DrawSymbols(disc.Build(), positions, Colors.Red, pen)));
    }

    [Fact]
    public void AClipCutsTheInkBeforeTheTransform()
    {
        var child = Build(builder => builder.FillRectangle(new(-20, 10, 60, 30), Colors.Red));

        Assert.Equal(
            new RectD(100, 20, 80, 30),
            Of(builder => builder.DrawPicture(
                child,
                Affine2D.CreateScale(2).Then(Affine2D.CreateTranslation(100, 0)),
                new(0, 0, 200, 25))));
        Assert.Equal(
            new RectD(-25, 0, 15, 40),
            Of(builder => builder.DrawPicture(child, Affine2D.CreateRotationDegrees(90), new(0, 0, 200, 25))));
    }

    [Fact]
    public void APictureIsNotCutOffAtItsPage()
    {
        var child = new PictureBuilder(new(10, 10));
        child.FillRectangle(new(-5, -5, 30, 30), Colors.Red);

        Assert.Equal(new RectD(-5, -5, 30, 30), child.Build().InkBounds);
        Assert.Equal(
            new RectD(-4, -5, 30, 30),
            Of(builder => builder.DrawPicture(child.Build(), Affine2D.CreateTranslation(1, 0))));
    }

    [Fact]
    public void ATurnedPictureCountsAsTheRectangleAroundItsBounds()
    {
        var child = Build(builder => builder.FillRectangle(new(0, 0, 10, 10), Colors.Red));
        var bounds = Of(builder => builder.DrawPicture(child, Affine2D.CreateRotationDegrees(45)));

        var diagonal = 10 * Math.Sqrt(2);
        Assert.Equal(-diagonal / 2, bounds.X, Tolerance);
        Assert.Equal(diagonal / 2, bounds.Right, Tolerance);
        Assert.Equal(0, bounds.Y, Tolerance);
        Assert.Equal(diagonal, bounds.Bottom, Tolerance);
    }

    [Theory]
    [InlineData(1e16)]
    [InlineData(-1e16)]
    [InlineData(1e200)]
    public void InkFarFromTheOriginKeepsItsWidth(double far)
    {
        // Doubles are 2 apart at 1e16, so half a unit on each side would round away.
        var pen = new Pen(Colors.Black, 1);
        var bar = Build(builder => builder.FillRectangle(new(-0.5, 0, 1, 10), Colors.Red));
        var dot = new PathBuilder();
        dot.AddEllipse(default, 0.5, 0.5);
        Action<PictureBuilder>[] marks =
        [
            builder => builder.DrawLine(new(far, 0), new(far, 10), pen),
            builder => builder.DrawSymbols(dot.Build(), [new(far, 0.5), new(far, 9.5)], Colors.Red),
            builder => builder.DrawPicture(bar, Affine2D.CreateTranslation(far, 0)),
        ];
        var step = Math.BitIncrement(Math.Abs(far)) - Math.Abs(far);
        var clip = RectD.FromCorners(new(far - (2 * step), 0), new(far + (2 * step), 10));

        Assert.All(marks, mark =>
        {
            // Bring the mark back to the origin, where it is one unit wide again.
            var bounds = Of(builder => builder.DrawPicture(Build(mark), Affine2D.CreateTranslation(-far, 0), clip));

            AssertInside(bounds, new(-0.5, 0));
            AssertInside(bounds, new(0.5, 10));
        });
    }

    [Fact]
    public void ANestedPictureStaysInsideItsBoundsWhenTheTransformRounds()
    {
        // Every number here is whole, so BigInteger gives the exact corners. The products need up to 71 bits and a
        // double holds 53. The offset then takes most of the size away again, which leaves the rounding exposed.
        var numbers = new GeneratedNumbers(20261222);
        var rounded = 0;
        for (var i = 0; i < 10_000; i++)
        {
            var area = new RectD(Whole(1L << 50), Whole(1L << 50), 1 + Math.Abs(Whole(1000)), 1 + Math.Abs(Whole(1000)));
            var (m11, m12, m21, m22) = (Whole(1 << 20), Whole(1 << 20), Whole(1 << 20), Whole(1 << 20));
            var transform = new Affine2D(
                m11,
                m12,
                m21,
                m22,
                -((area.X * m11) + (area.Y * m21)),
                -((area.X * m12) + (area.Y * m22)));
            if (!transform.TryInvert(out _))
            {
                continue;
            }

            var child = Build(builder => builder.FillRectangle(area, Colors.Red));
            var bounds = Of(builder => builder.DrawPicture(child, transform));
            foreach (var x in new[] { area.X, area.Right })
            {
                foreach (var y in new[] { area.Y, area.Bottom })
                {
                    var exactX = Exact(x, m11, y, m21, transform.OffsetX);
                    var exactY = Exact(x, m12, y, m22, transform.OffsetY);
                    Assert.InRange(exactX, new BigInteger(bounds.X), new BigInteger(bounds.Right));
                    Assert.InRange(exactY, new BigInteger(bounds.Y), new BigInteger(bounds.Bottom));
                    rounded += exactX == new BigInteger((x * m11) + (y * m21) + transform.OffsetX) ? 0 : 1;
                }
            }
        }

        Assert.True(rounded > 10_000, $"Only {rounded} corners were rounded.");

        double Whole(double limit)
        {
            return Math.Round(numbers.Next(-limit, limit));
        }

        static BigInteger Exact(double x, double fromX, double y, double fromY, double offset)
        {
            return (new BigInteger(x) * new BigInteger(fromX)) + (new BigInteger(y) * new BigInteger(fromY))
                + new BigInteger(offset);
        }
    }

    [Fact]
    public void RandomStrokesStayInsideTheirBounds()
    {
        var numbers = new GeneratedNumbers(20261223);
        var (inside, mitered, clipped) = (0, 0, 0);
        for (var i = 0; i < 2000; i++)
        {
            var points = Enumerable.Range(0, 2 + Pick(5)).Select(_ => new PointD(Next(100), Next(100))).ToArray();
            var isClosed = points.Length > 2 && Pick(2) == 0;
            var pen = new Pen(Colors.Black, numbers.Next(0.1, 20))
            {
                Join = (LineJoin)Pick(3),
                Cap = (LineCap)Pick(3),
                MiterLimit = numbers.Next(1, 10),
            };
            var child = Build(builder => builder.DrawPath(isClosed ? Closed(points) : Line(points), pen));
            var transform = Affine2D.CreateScale(numbers.Next(0.1, 3), numbers.Next(-3, -0.1))
                .Then(Affine2D.CreateRotationDegrees(Next(180)))
                .Then(Affine2D.CreateTranslation(Next(50), Next(50)));
            RectD? clip = Pick(2) == 0
                ? null
                : RectD.FromCorners(new(numbers.Next(-150, 0), numbers.Next(-150, 0)), new(Next(150), Next(150)));
            var page = Build(builder =>
            {
                if (clip is { } window)
                {
                    builder.DrawPicture(child, transform, window);
                }
                else
                {
                    builder.DrawPicture(child, transform);
                }
            });

            foreach (var point in InkPoints(points, isClosed, pen, ref mitered))
            {
                AssertInside(child.InkBounds, point);
                if (clip is { } window && !Contains(window, point, 0))
                {
                    clipped++;
                    continue;
                }

                AssertInside(page.InkBounds, transform.Transform(point));
                inside++;
            }
        }

        // The numbers are the same on every run. These show that no part of the test was skipped.
        Assert.True(inside > 40_000, $"{inside} points");
        Assert.True(mitered > 1000, $"{mitered} mitered corners");
        Assert.True(clipped > 20_000, $"{clipped} points outside a clip");

        double Next(double limit)
        {
            return numbers.Next(-limit, limit);
        }

        int Pick(int count)
        {
            return (int)numbers.Next(0, count);
        }
    }

    /// <summary>Finds points on the edge of a stroke, corner by corner, from the definitions in SVG.</summary>
    private static List<PointD> InkPoints(PointD[] points, bool isClosed, Pen pen, ref int mitered)
    {
        var half = pen.Width / 2;
        var ink = new List<PointD>();
        var lines = new List<(PointD Start, PointD End, VectorD Along, VectorD Across)>();
        for (var i = 0; i < (isClosed ? points.Length : points.Length - 1); i++)
        {
            var (start, end) = (points[i], points[(i + 1) % points.Length]);
            var along = (end - start) * (half / (end - start).Length);
            var across = new VectorD(-along.Y, along.X);
            lines.Add((start, end, along, across));
            ink.AddRange([start + across, start - across, end + across, end - across]);
        }

        for (var i = isClosed ? 0 : 1; i < lines.Count; i++)
        {
            var (before, after) = (lines[(i + lines.Count - 1) % lines.Count], lines[i]);
            if (pen.Join == LineJoin.Round)
            {
                AddDisc(after.Start);
            }
            else if (pen.Join == LineJoin.Miter)
            {
                // The outer edges are on the side that the path turns away from.
                var turn = (before.Along.X * after.Along.Y) - (before.Along.Y * after.Along.X);
                var side = turn > 0 ? -1 : 1;
                var tip = Meet(before.Start + (before.Across * side), before.Along, after.Start + (after.Across * side), after.Along);
                if ((tip - after.Start).Length <= half * pen.MiterLimit)
                {
                    ink.Add(tip);
                    mitered++;
                }
            }
        }

        if (!isClosed)
        {
            AddCap(lines[0].Start, -lines[0].Along, lines[0].Across);
            AddCap(lines[^1].End, lines[^1].Along, lines[^1].Across);
        }

        return ink;

        void AddCap(PointD end, VectorD outward, VectorD across)
        {
            if (pen.Cap == LineCap.Square)
            {
                ink.AddRange([end + outward + across, end + outward - across]);
            }
            else if (pen.Cap == LineCap.Round)
            {
                AddDisc(end);
            }
        }

        void AddDisc(PointD center)
        {
            for (var step = 0; step < 16; step++)
            {
                var (sin, cos) = double.SinCosPi(step / 8.0);
                ink.Add(center + new VectorD(half * cos, half * sin));
            }
        }

        static PointD Meet(PointD first, VectorD along, PointD second, VectorD other)
        {
            var between = second - first;
            var cross = (along.X * other.Y) - (along.Y * other.X);
            return first + (along * (((between.X * other.Y) - (between.Y * other.X)) / cross));
        }
    }

    private static void AssertInside(RectD? bounds, PointD point)
    {
        Assert.True(bounds is { } rectangle && Contains(rectangle, point, Tolerance), $"{point} is outside {bounds}.");
    }

    private static bool Contains(RectD rectangle, PointD point, double tolerance)
    {
        return point.X >= rectangle.X - tolerance && point.X <= rectangle.Right + tolerance
            && point.Y >= rectangle.Y - tolerance && point.Y <= rectangle.Bottom + tolerance;
    }

    private static RectD OfStroke(Path2D path, Pen pen)
    {
        return Of(builder => builder.DrawPath(path, pen));
    }

    private static RectD Of(Action<PictureBuilder> draw)
    {
        return Build(draw).InkBounds!.Value;
    }

    private static Picture Build(Action<PictureBuilder> draw)
    {
        var builder = new PictureBuilder(s_page);
        draw(builder);
        return builder.Build();
    }

    private static Path2D Line(params PointD[] points)
    {
        return Contour(points).Build();
    }

    private static Path2D Closed(PointD[] points)
    {
        var builder = Contour(points);
        builder.Close();
        return builder.Build();
    }

    private static PathBuilder Contour(PointD[] points)
    {
        var builder = new PathBuilder();
        builder.MoveTo(points[0]);
        foreach (var point in points.AsSpan(1))
        {
            builder.LineTo(point);
        }

        return builder;
    }
}

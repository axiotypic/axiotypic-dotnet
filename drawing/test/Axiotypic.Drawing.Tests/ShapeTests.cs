// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing.Raster;

namespace Axiotypic.Drawing.Tests;

public class ShapeTests
{
    private static readonly SizeD s_page = new(40, 40);

    public static TheoryData<Pen> Pens { get; } = new(
        new Pen(Colors.Navy, 2),
        new Pen(Colors.Navy, 2) { Dashes = [5, 3], DashPhase = 1 },
        new Pen(Colors.Navy, 3) { Dashes = [0, 4], Cap = LineCap.Round, Join = LineJoin.Round });

    [Fact]
    public void ARectangleIsOneClosedContourClockwiseFromTheTopLeft()
    {
        var builder = new PathBuilder();
        builder.AddRectangle(new(1, 2, 3, 4));
        var path = builder.Build();

        Assert.Equal(
            [PathCommand.Move, PathCommand.Line, PathCommand.Line, PathCommand.Line, PathCommand.Close],
            path.Commands.ToArray());
        Assert.Equal([new(1, 2), new(4, 2), new(4, 6), new(1, 6)], path.Points.ToArray());
        Assert.Equal(new RectD(1, 2, 3, 4), path.Bounds);
    }

    [Fact]
    public void ACircleIsAnEllipseWithEqualRadii()
    {
        var circle = new PathBuilder();
        circle.AddCircle(new(10, 20), 3);
        var ellipse = new PathBuilder();
        ellipse.AddEllipse(new(10, 20), 3, 3);

        Assert.Equal(ellipse.Build().Commands.ToArray(), circle.Build().Commands.ToArray());
        Assert.Equal(ellipse.Build().Points.ToArray(), circle.Build().Points.ToArray());
        Assert.Equal(new RectD(7, 17, 6, 6), circle.Build().Bounds);
    }

    [Fact]
    public void AShapeIsSeparateFromTheContoursAroundIt()
    {
        Action<PathBuilder>[] shapes = [path => path.AddRectangle(new(5, 5, 1, 1)), path => path.AddCircle(new(5, 5), 1)];
        Assert.All(shapes, add =>
        {
            var alone = new PathBuilder();
            add(alone);
            var builder = new PathBuilder();
            builder.MoveTo(new(0, 0));
            builder.LineTo(new(20, 0));
            builder.MoveTo(new(500, 500));
            add(builder);

            Assert.Equal(alone.Build().Commands.ToArray(), builder.Build().Commands[2..].ToArray());
            Assert.Equal(alone.Build().Points.ToArray(), builder.Build().Points[2..].ToArray());
            _ = Assert.Throws<InvalidOperationException>(() => builder.LineTo(new(1, 1)));
        });
    }

    [Theory]
    [InlineData(0, 0, -1)]
    [InlineData(0, 0, double.NaN)]
    [InlineData(0, 0, double.PositiveInfinity)]
    [InlineData(double.MaxValue, 0, double.MaxValue)]
    [InlineData(-double.MaxValue, 0, double.MaxValue)]
    [InlineData(0, double.MaxValue, 1e308)]
    [InlineData(0, -double.MaxValue, 1e308)]
    public void ABadRadiusIsReportedAndRecordsNothing(double x, double y, double radius)
    {
        var center = new PointD(x, y);
        var path = new PathBuilder();
        path.MoveTo(new(0, 0));
        path.LineTo(new(1, 1));
        var page = new PictureBuilder(s_page);
        page.FillRectangle(new(1, 1, 2, 2), Colors.Red);

        Assert.All(
            [
                () => path.AddCircle(center, radius),
                () => page.FillCircle(center, radius, Colors.Red),
                () => page.FillCircle(center, radius, Colors.Transparent),
                () => page.DrawCircle(center, radius, new(Colors.Red, 1)),
                () => page.DrawCircle(center, radius, new(Colors.Transparent, 1)),
                () => page.DrawCircle(center, radius, null!),
            ],
            (Action call) => Assert.Equal(radius, Assert.Throws<ArgumentOutOfRangeException>(nameof(radius), call).ActualValue));

        // The open contour carries on where it was.
        path.LineTo(new(2, 2));
        Assert.Equal([PathCommand.Move, PathCommand.Line, PathCommand.Line], path.Build().Commands.ToArray());
        Assert.Single(page.Build().Commands);
        Assert.Equal(new RectD(1, 1, 2, 2), page.Build().InkBounds);
    }

    [Fact]
    public void AShapeThatCannotHaveFiniteBoundsRecordsNothing()
    {
        // The ellipse itself fits, but a pen around it reaches past the largest double.
        var last = Math.BitDecrement(double.MaxValue);
        var edge = new RectD(last, 0, double.MaxValue - last, 1);
        var pen = new Pen(Colors.Red, 1);
        var page = new PictureBuilder(s_page);
        _ = Assert.Throws<OverflowException>(() => page.DrawEllipse(edge, pen));
        _ = Assert.Throws<OverflowException>(() => page.DrawEllipse(new(0, last, 1, double.MaxValue - last), pen));
        page.FillRectangle(new(-1e308, 0, 1e307, 1), Colors.Red);
        var before = page.Build();

        Assert.All(
            [
                () => page.FillCircle(default, double.MaxValue, Colors.Red),
                () => page.DrawCircle(default, double.MaxValue, pen),
                () => page.DrawRectangle(new(1e308, 0, 1e307, 1), pen),
                () => page.FillEllipse(new(1e308, 0, 1e307, 1), Colors.Red),
                () => page.DrawEllipse(new(1e308, 0, 1e307, 1), pen),
            ],
            (Action call) => Assert.Throws<OverflowException>(call));
        _ = Assert.Throws<ArgumentNullException>("pen", () => page.DrawRectangle(new(0, 0, 1, 1), null!));
        _ = Assert.Throws<ArgumentNullException>("pen", () => page.DrawEllipse(new(0, 0, 1, 1), null!));
        _ = Assert.Throws<ArgumentNullException>("pen", () => page.DrawCircle(default, 1, null!));

        Assert.Equal(before.Commands, page.Build().Commands);
        Assert.Equal(before.InkBounds, page.Build().InkBounds);
    }

    [Theory]
    [InlineData(1e16, 2)]
    [InlineData(-1e16, 2)]
    [InlineData(1e16, 6)]
    [InlineData(10000000000000002, 2)]
    [InlineData(0, double.Epsilon)]
    [InlineData(1.7976931348623155e308, 2.4948003869184e292)]
    [InlineData(-double.MaxValue, 5.9875209286042e292)]
    public void AnEllipseReachesEveryEdgeWhereTheCenterRounds(double start, double length)
    {
        // The middle of the first rectangle is 1e16 + 1, which rounds to the left edge. Near the largest double, the
        // rounded center plus the radius passes the range. Each edge of the rectangle is a coordinate all the same.
        RectD[] shapes = [new(start, 0, length, 10), new(0, start, 10, length)];
        Assert.All(shapes, bounds =>
        {
            var page = new PictureBuilder(s_page);
            page.FillEllipse(bounds, Colors.Red);

            var path = Assert.IsType<PictureCommand.Fill>(Assert.Single(page.Build().Commands)).Path;
            var points = path.Points.ToArray();
            Assert.Equal(
                (bounds.X, bounds.Right, bounds.Y, bounds.Bottom),
                (points.Min(p => p.X), points.Max(p => p.X), points.Min(p => p.Y), points.Max(p => p.Y)));
            Assert.Equal(RectD.FromCorners(new(bounds.X, bounds.Y), new(bounds.Right, bounds.Bottom)), page.Build().InkBounds);
        });
    }

    [Theory]
    [InlineData(1e16, 0, 2, 10)]
    [InlineData(0, 1e16, 10, 2)]
    public void AFarEllipseKeepsItsSizeWhenItIsMovedToThePage(double x, double y, double width, double height)
    {
        Assert.Equal(new RectD(0, 0, width, height), Move(far => far.FillEllipse(new(x, y, width, height), Colors.Red)));

        // The pen reaches 2 units past each edge, which is one step of a double at 1e16.
        var pen = new Pen(Colors.Red, 4) { Join = LineJoin.Round };
        Assert.Equal(
            new RectD(-2, -2, width + 4, height + 4),
            Move(far => far.DrawEllipse(new(x, y, width, height), pen)));

        RectD? Move(Action<PictureBuilder> draw)
        {
            var far = new PictureBuilder(s_page);
            draw(far);
            var page = new PictureBuilder(s_page);
            page.DrawPicture(far.Build(), Affine2D.CreateTranslation(-x, -y));
            Assert.Contains("<path", Svg(page.Build()), StringComparison.Ordinal);
            return page.Build().InkBounds;
        }
    }

    [Theory]
    [MemberData(nameof(Pens))]
    public void EachShapeMatchesAnExplicitPathInOrder(Pen pen)
    {
        var rectangle = new RectD(4, 6, 21, 13);
        var bounds = new RectD(12, 10, 24, 15);
        var center = new PointD(14, 27);
        var fill = new Rgba32(200, 100, 0, 150);
        var direct = new PictureBuilder(s_page);
        direct.FillEllipse(bounds, fill);
        direct.DrawRectangle(rectangle, pen);
        direct.DrawEllipse(bounds, pen);
        direct.FillCircle(center, 9, fill);
        direct.DrawCircle(center, 9, pen);

        var corners = new PathBuilder();
        corners.MoveTo(new(4, 6));
        corners.LineTo(new(25, 6));
        corners.LineTo(new(25, 19));
        corners.LineTo(new(4, 19));
        corners.Close();
        var ellipse = Ellipse(new(24, 17.5), 12, 7.5);
        var circle = Ellipse(center, 9, 9);
        var explicitly = new PictureBuilder(s_page);
        explicitly.FillPath(ellipse, fill);
        explicitly.DrawPath(corners.Build(), pen);
        explicitly.DrawPath(ellipse, pen);
        explicitly.FillPath(circle, fill);
        explicitly.DrawPath(circle, pen);

        AssertSame(explicitly.Build(), direct.Build());
        AssertSame(Nest(explicitly.Build()), Nest(direct.Build()));

        static Picture Nest(Picture picture)
        {
            var inner = new PictureBuilder(s_page);
            inner.DrawPicture(picture, Affine2D.CreateScale(0.75, 1.25), new(2, 3, 30, 25));
            var page = new PictureBuilder(s_page);
            page.DrawPicture(
                inner.Build(),
                Affine2D.CreateRotationDegrees(30).Then(Affine2D.CreateTranslation(12, -4)));
            return page.Build();
        }
    }

    [Theory]
    [InlineData(FillRule.NonZero, 255)]
    [InlineData(FillRule.EvenOdd, 0)]
    public void ANestedShapeIsAHoleOnlyUnderTheEvenOddRule(FillRule rule, int alpha)
    {
        Action<PathBuilder>[] shapes =
        [
            path => path.AddRectangle(new(10, 10, 20, 20)),
            path => path.AddCircle(new(20, 20), 10),
            path => path.AddEllipse(new(20, 20), 10, 8),
        ];
        Assert.All(shapes, inner =>
        {
            var path = new PathBuilder(rule);
            path.AddRectangle(new(0, 0, 40, 40));
            inner(path);
            var page = new PictureBuilder(s_page);
            page.FillPath(path.Build(), Colors.Black);

            using var bitmap = Render(page.Build());
            Assert.Equal(alpha, Alpha(bitmap, 20, 20));
            Assert.Equal(255, Alpha(bitmap, 2, 2));
        });
    }

    [Fact]
    public void DashesOfARectangleStartAlongTheTop()
    {
        var page = new PictureBuilder(s_page);
        page.DrawRectangle(new(5, 5, 30, 30), new(Colors.Black, 2) { Dashes = [15, 1000] });

        using var bitmap = Render(page.Build());
        Assert.Equal(255, Alpha(bitmap, 6, 5));
        Assert.Equal(255, Alpha(bitmap, 19, 5));
        Assert.Equal(0, Alpha(bitmap, 21, 5));
        Assert.Equal(0, Alpha(bitmap, 5, 10));
    }

    [Fact]
    public void DashesOfACircleStartAtTheRightAndRunDownThePage()
    {
        var pen = new Pen(Colors.Black, 2) { Dashes = [15, 1000] };
        var circle = new PictureBuilder(s_page);
        circle.DrawCircle(new(20, 20), 15, pen);
        var ellipse = new PictureBuilder(s_page);
        ellipse.DrawEllipse(new(5, 5, 30, 30), pen);

        // One radius along the curve is 57 degrees, so the dash passes 45 degrees and stops before the bottom.
        Assert.All([circle.Build(), ellipse.Build()], picture =>
        {
            using var bitmap = Render(picture);
            Assert.Equal(255, Alpha(bitmap, 34, 21));
            Assert.Equal(255, Alpha(bitmap, 30, 30));
            Assert.Equal(0, Alpha(bitmap, 34, 17));
            Assert.Equal(0, Alpha(bitmap, 20, 34));
        });
    }

    [Fact]
    public void ShapesWithNoAreaFillNothing()
    {
        var page = new PictureBuilder(s_page);
        page.FillRectangle(new(5, 5, 0, 10), Colors.Red);
        page.FillEllipse(new(5, 5, 0, 10), Colors.Red);
        page.FillEllipse(new(5, 5, 10, 0), Colors.Red);
        page.FillEllipse(default, Colors.Red);
        page.FillCircle(new(5, 5), 0, Colors.Red);

        Assert.Empty(page.Build().Commands);
        Assert.Null(page.Build().InkBounds);
    }

    [Fact]
    public void OutlinesWithNoWidthOrNoHeightShowAsALine()
    {
        var pen = new Pen(Colors.Black, 2) { Join = LineJoin.Bevel };
        Action<PictureBuilder, RectD>[] shapes =
            [(page, bounds) => page.DrawRectangle(bounds, pen), (page, bounds) => page.DrawEllipse(bounds, pen)];
        Assert.All(shapes, draw =>
        {
            var upright = new PictureBuilder(s_page);
            draw(upright, new(10, 5, 0, 20));
            Assert.Equal(new RectD(9, 4, 2, 22), upright.Build().InkBounds);
            using var column = Render(upright.Build());
            Assert.Equal([0, 255, 255, 0], Enumerable.Range(8, 4).Select(x => (int)Alpha(column, x, 15)));

            var level = new PictureBuilder(s_page);
            draw(level, new(5, 10, 20, 0));
            Assert.Equal(new RectD(4, 9, 22, 2), level.Build().InkBounds);
            using var row = Render(level.Build());
            Assert.Equal([0, 255, 255, 0], Enumerable.Range(8, 4).Select(y => (int)Alpha(row, 15, y)));
        });
    }

    [Theory]
    [InlineData(LineCap.Butt, 0)]
    [InlineData(LineCap.Round, 255)]
    [InlineData(LineCap.Square, 255)]
    public void OutlinesWithNoSizeShowOnlyAsTheCap(LineCap cap, int alpha)
    {
        var pen = new Pen(Colors.Black, 6) { Cap = cap };
        Action<PictureBuilder>[] shapes =
        [
            page => page.DrawRectangle(new(10, 10, 0, 0), pen),
            page => page.DrawEllipse(new(10, 10, 0, 0), pen),
            page => page.DrawCircle(new(10, 10), 0, pen),
        ];
        Assert.All(shapes, draw =>
        {
            var page = new PictureBuilder(s_page);
            draw(page);

            Assert.Equal(cap == LineCap.Butt ? 0 : 1, page.Build().Commands.Length);
            using var bitmap = Render(page.Build());
            Assert.Equal(alpha, Alpha(bitmap, 9, 9));
            Assert.Equal(alpha, Alpha(bitmap, 10, 10));
        });
    }

    [Fact]
    public void RectanglesAddedToOnePathFillLikeFillRectangles()
    {
        // The first two touch between pixels and the last overlaps both.
        RectD[] rectangles = [new(2, 2, 10.25, 20), new(12.25, 2, 9, 25), new(8, 10, 10, 8)];
        var color = new Rgba32(200, 0, 0, 128);
        var together = new PictureBuilder(s_page);
        together.FillRectangles(rectangles, color);
        var path = new PathBuilder();
        foreach (var rectangle in rectangles)
        {
            path.AddRectangle(rectangle);
        }

        var added = new PictureBuilder(s_page);
        added.FillPath(path.Build(), color);

        AssertSame(together.Build(), added.Build());
        using var bitmap = Render(added.Build());
        Assert.Equal(128, Alpha(bitmap, 12, 5));
        Assert.Equal(128, Alpha(bitmap, 12, 15));
    }

    [Theory]
    [InlineData(5, 30, 20, 8)]
    [InlineData(20, 8, 5, 30)]
    [InlineData(20, 30, 5, 8)]
    public void CornersInAnyOrderFillTheSamePixelsAsAHandBuiltContour(double x1, double y1, double x2, double y2)
    {
        // Plot starts the contour of a histogram bar at the bottom left.
        var hand = new PathBuilder();
        hand.MoveTo(new(5, 30));
        hand.LineTo(new(5, 8));
        hand.LineTo(new(20, 8));
        hand.LineTo(new(20, 30));
        hand.Close();
        var expected = new PictureBuilder(s_page);
        expected.FillPath(hand.Build(), Colors.SteelBlue);

        var path = new PathBuilder();
        path.AddRectangle(RectD.FromCorners(new(x1, y1), new(x2, y2)));
        var actual = new PictureBuilder(s_page);
        actual.FillPath(path.Build(), Colors.SteelBlue);

        Assert.Equal(expected.Build().InkBounds, actual.Build().InkBounds);
        Assert.Equal(Pixels(expected.Build()), Pixels(actual.Build()));
    }

    [Fact]
    public void AnInsetOutlineMatchesAHandBuiltContour()
    {
        // Causal.Plot draws the double border of a node this way.
        const double Inset = 2.5;
        var box = new RectD(4, 6, 30, 20);
        var pen = new Pen(Colors.Black, 1);
        var hand = new PathBuilder();
        hand.MoveTo(new(box.X + Inset, box.Y + Inset));
        hand.LineTo(new(box.Right - Inset, box.Y + Inset));
        hand.LineTo(new(box.Right - Inset, box.Bottom - Inset));
        hand.LineTo(new(box.X + Inset, box.Bottom - Inset));
        hand.Close();
        var expected = new PictureBuilder(s_page);
        expected.DrawPath(hand.Build(), pen);

        var actual = new PictureBuilder(s_page);
        actual.DrawRectangle(
            RectD.FromCorners(new(box.X + Inset, box.Y + Inset), new(box.Right - Inset, box.Bottom - Inset)), pen);

        AssertSame(expected.Build(), actual.Build());
    }

    private static Path2D Ellipse(PointD center, double radiusX, double radiusY)
    {
        var builder = new PathBuilder();
        builder.AddEllipse(center, radiusX, radiusY);
        return builder.Build();
    }

    private static void AssertSame(Picture expected, Picture actual)
    {
        Assert.NotNull(expected.InkBounds);
        Assert.Equal(expected.InkBounds, actual.InkBounds);
        Assert.Equal(expected.Commands.Select(command => command.GetType()), actual.Commands.Select(command => command.GetType()));
        Assert.Equal(Svg(expected), Svg(actual));
        Assert.Equal(Pixels(expected), Pixels(actual));
    }

    private static string Svg(Picture picture)
    {
        using var stream = new MemoryStream();
        SvgWriter.Write(picture, stream);
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static RasterBitmap Render(Picture picture)
    {
        return Rasterizer.Render(picture, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static byte Alpha(RasterBitmap bitmap, int x, int y) => bitmap.GetRowSpan(y)[(4 * x) + 3];

    private static byte[] Pixels(Picture picture)
    {
        using var bitmap = Render(picture);
        var stride = 4 * bitmap.Width;
        var pixels = new byte[stride * bitmap.Height];
        bitmap.CopyPixelsTo(pixels, stride);
        return pixels;
    }
}

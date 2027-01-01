// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Testing;

namespace Axiotypic.Drawing.Tests;

public class PictureTests
{
    private static readonly SizeD s_page = new(100, 100);

    [Fact]
    public void InvisibleBatchesNeedNoPathOrBounds()
    {
        var builder = new PictureBuilder(s_page);
        RectD[] rectangles = [new(0, 0, 1, 2), new(1, 2, 3, 4)];
        PointD[] points = [new(0, 0), new(1, 1)];
        var hidden = new Pen(Colors.Transparent, 1);
        var hairline = new Pen(Colors.Red, 0);
        Pen[] invisible = [hidden, hairline];
        var shape = Disc(2);
        Draw();

        var before = AllocationCounter.Start();
        Draw();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Empty(builder.Build().Commands);

        void Draw()
        {
            builder.FillRectangles(rectangles, Colors.Transparent);
            builder.DrawPolyline(points, hidden);
            builder.DrawPolyline(points, hairline);
            builder.FillPath(shape, Colors.Transparent);
            builder.DrawPath(shape, hidden);
            builder.FillEllipse(rectangles[1], Colors.Transparent);
            builder.FillCircle(points[1], 2, Colors.Transparent);
            foreach (var pen in invisible)
            {
                builder.DrawRectangle(rectangles[1], pen);
                builder.DrawEllipse(rectangles[1], pen);
                builder.DrawCircle(points[1], 2, pen);
            }
        }
    }

    [Fact]
    public void AShapeWithNoCopiesNeedsNoStrokeBounds()
    {
        var builder = new PictureBuilder(s_page);
        var pen = new Pen(Colors.Black, double.MaxValue);

        // The miter limit would put the corners beyond the largest double if we drew any copies.
        builder.DrawSymbols(Disc(2), [], Colors.Red, pen);

        Assert.Empty(builder.Build().Commands);
    }

    [Fact]
    public void APartRecordsTheSameStepsAsDrawingItsMarksHere()
    {
        var marks = new PictureBuilder(new(1, 1));
        marks.FillRectangle(new(10, 10, 5, 5), Colors.Blue);
        marks.DrawSymbols(Disc(2), [new(1, 1)], Colors.Red);
        var direct = new PictureBuilder(s_page);
        var named = new PictureBuilder(s_page);
        foreach (var builder in new[] { direct, named })
        {
            builder.DrawSymbols(Disc(3), [new(50, 50)], Colors.Red);
        }

        var part = marks.Build();
        direct.FillRectangle(new(10, 10, 5, 5), Colors.Blue);
        direct.DrawSymbols(((PictureCommand.Symbols)part.Commands[1]).Symbol, [new(1, 1)], Colors.Red);
        named.DrawPart(part, "marks");

        var (expected, actual) = (direct.Build(), named.Build());
        Assert.Equal(expected.InkBounds, actual.InkBounds);
        Assert.Equal(expected.Size, actual.Size);
        Assert.Equal(part.Commands, actual.Commands[1..]);
        Assert.Equal(Svg(expected), Svg(actual));

        static string Svg(Picture picture)
        {
            using var stream = new MemoryStream();
            SvgWriter.Write(picture, stream);
            return System.Text.Encoding.UTF8.GetString(stream.ToArray());
        }
    }

    [Fact]
    public void PartsKeepTheNamesInsideThem()
    {
        var inner = new PictureBuilder(s_page);
        inner.FillRectangle(new(0, 0, 10, 10), Colors.Red);
        inner.DrawPart(inner.Build(), "square");
        inner.DrawPart(new PictureBuilder(s_page).Build(), "nothing");
        var outer = new PictureBuilder(s_page);
        outer.FillRectangle(new(50, 50, 10, 10), Colors.Blue);
        outer.DrawPart(inner.Build(), "all");

        var ink = new RectD(0, 0, 10, 10);
        Assert.Equal(
            [new("all", 1, 2, ink, 0), new("square", 2, 1, ink, 1), new("nothing", 3, 0, null, 1)],
            outer.Build().Parts);
    }

    [Fact]
    public void ARejectedPartLeavesTheBuilderAsItWas()
    {
        var far = new PictureBuilder(s_page);
        far.FillRectangle(new(1e308, 0, 1e307, 1), Colors.Red);
        var builder = new PictureBuilder(s_page);
        builder.FillRectangle(new(-1e308, 0, 1e307, 1), Colors.Red);

        Assert.Throws<OverflowException>(() => builder.DrawPart(far.Build(), "far"));
        Assert.Throws<ArgumentNullException>(() => builder.DrawPart(null!, "none"));
        Assert.Throws<ArgumentNullException>(() => builder.DrawPart(far.Build(), null!));
        Assert.Throws<ArgumentException>(() => builder.DrawPart(far.Build(), " "));

        Assert.Single(builder.Build().Commands);
        Assert.Empty(builder.Build().Parts);
    }

    [Fact]
    public void AnEmptyPictureHasASizeAndNoInk()
    {
        var picture = new PictureBuilder(new(30, 20)).Build();

        Assert.Equal(new SizeD(30, 20), picture.Size);
        Assert.Null(picture.InkBounds);
        Assert.Empty(picture.Commands);
    }

    [Fact]
    public void ABuiltPictureDoesNotChange()
    {
        var builder = new PictureBuilder(s_page);
        builder.FillRectangle(new(0, 0, 10, 10), Colors.Red);
        var before = builder.Build();
        builder.FillRectangle(new(50, 50, 10, 10), Colors.Blue);
        var after = builder.Build();

        var only = Assert.IsType<PictureCommand.Fill>(Assert.Single(before.Commands));
        Assert.Equal(Colors.Red, only.Color);
        Assert.Equal(new RectD(0, 0, 10, 10), before.InkBounds);
        Assert.Equal(2, after.Commands.Length);
        Assert.Equal(new RectD(0, 0, 60, 60), after.InkBounds);
    }

    [Fact]
    public void ANestedPictureDoesNotChangeWithItsBuilder()
    {
        var childBuilder = new PictureBuilder(s_page);
        childBuilder.FillRectangle(new(0, 0, 10, 10), Colors.Red);
        var pageBuilder = new PictureBuilder(s_page);
        pageBuilder.DrawPicture(childBuilder.Build(), Affine2D.Identity);
        childBuilder.FillRectangle(new(50, 50, 10, 10), Colors.Blue);
        pageBuilder.DrawPicture(childBuilder.Build(), Affine2D.CreateTranslation(5, 0));
        var page = pageBuilder.Build();

        Assert.Equal([1, 2], page.Commands.Select(command => ((PictureCommand.Nested)command).Picture.Commands.Length));
        Assert.Equal(new RectD(0, 0, 65, 60), page.InkBounds);
    }

    [Fact]
    public void ChangingTheInputArraysAfterwardsHasNoEffect()
    {
        RectD[] rectangles = [new(0, 0, 1, 1)];
        PointD[] line = [new(0, 0), new(1, 1)];
        PointD[] positions = [new(2, 3)];
        var builder = new PictureBuilder(s_page);
        builder.FillRectangles(rectangles, Colors.Red);
        builder.DrawPolyline(line, new(Colors.Red, 1));
        builder.DrawSymbols(Disc(1), positions, Colors.Red);
        rectangles[0] = new(9, 9, 9, 9);
        line[1] = new(9, 9);
        positions[0] = new(9, 9);
        var commands = builder.Build().Commands;

        Assert.Equal(new RectD(0, 0, 1, 1), ((PictureCommand.Fill)commands[0]).Path.Bounds);
        Assert.Equal(new RectD(0, 0, 1, 1), ((PictureCommand.Stroke)commands[1]).Path.Bounds);
        Assert.Equal([new PointD(2, 3)], ((PictureCommand.Symbols)commands[2]).Positions);
    }

    [Fact]
    public void AnArrayAndASpanRecordTheSame()
    {
        RectD[] rectangles = [new(0, 0, 1, 1), new(2, 0, 1, 3)];
        PointD[] points = [new(0, 0), new(1, 1), new(5, 2)];
        var disc = Disc(1);
        var pen = new Pen(Colors.Black, 1);
        var arrays = new PictureBuilder(s_page);
        arrays.FillRectangles(rectangles, Colors.Red);
        arrays.DrawPolyline(points, pen);
        arrays.DrawSymbols(disc, points, Colors.Red);
        arrays.DrawSymbols(disc, points, Colors.Red, pen);
        var spans = new PictureBuilder(s_page);
        spans.FillRectangles(rectangles.AsSpan(), Colors.Red);
        spans.DrawPolyline(points.AsSpan(), pen);
        spans.DrawSymbols(disc, points.AsSpan(), Colors.Red);
        spans.DrawSymbols(disc, points.AsSpan(), Colors.Red, pen);

        Assert.Equal(spans.Build().Commands.Select(Describe), arrays.Build().Commands.Select(Describe));

        static string Describe(PictureCommand command)
        {
            return command switch
            {
                PictureCommand.Fill fill => $"fill {string.Join(' ', fill.Path.Points.ToArray())} {fill.Color}",
                PictureCommand.Stroke stroke => $"stroke {string.Join(' ', stroke.Path.Points.ToArray())} {stroke.Pen.Width}",
                PictureCommand.Symbols symbols =>
                    $"symbols {string.Join(' ', symbols.Positions)} {symbols.FillColor} {symbols.Outline?.Width}",
                _ => throw new ArgumentOutOfRangeException(nameof(command)),
            };
        }
    }

    [Fact]
    public void MarksKeepTheirOrder()
    {
        var path = Disc(5);
        var pen = new Pen(Colors.Black, 2);
        var child = Square(4);
        var builder = new PictureBuilder(s_page);
        builder.DrawPath(path, pen);
        builder.FillPath(path, Colors.Red);
        builder.DrawPicture(child, Affine2D.CreateScale(2), new(0, 0, 3, 3));
        builder.DrawPicture(child, Affine2D.Identity);
        builder.DrawPath(path, pen);

        Assert.Equal(
            [
                new PictureCommand.Stroke(path, pen),
                new PictureCommand.Fill(path, Colors.Red),
                new PictureCommand.Nested(child, Affine2D.CreateScale(2), new RectD(0, 0, 3, 3)),
                new PictureCommand.Nested(child, Affine2D.Identity, null),
                new PictureCommand.Stroke(path, pen),
            ],
            builder.Build().Commands);
    }

    [Fact]
    public void RectanglesFilledTogetherAreOnePath()
    {
        // The last two overlap, and the one with no width paints nothing.
        RectD[] rectangles = [new(0, 0, 10.25, 5), new(10.25, 0, 10, 8), new(15, 0, 0, 9), new(18, 2, 10, 10)];
        var builder = new PictureBuilder(s_page);
        builder.FillRectangles(rectangles, Colors.SteelBlue);
        var fill = Assert.IsType<PictureCommand.Fill>(Assert.Single(builder.Build().Commands));

        PathCommand[] contour =
            [PathCommand.Move, PathCommand.Line, PathCommand.Line, PathCommand.Line, PathCommand.Close];
        Assert.Equal([.. contour, .. contour, .. contour], fill.Path.Commands.ToArray());
        Assert.Equal(new RectD(0, 0, 28, 12), fill.Path.Bounds);

        // Under the nonzero rule an overlap stays filled only if the contours run the same way round.
        Assert.Equal(FillRule.NonZero, fill.Path.FillRule);
        var corners = fill.Path.Points.ToArray().Chunk(4).ToArray();
        Assert.Equal([51.25, 80, 100], corners.Select(SignedArea));

        static double SignedArea(PointD[] corners)
        {
            return corners.Select((p, i) => (p, q: corners[(i + 1) % 4])).Sum(e => (e.p.X * e.q.Y) - (e.q.X * e.p.Y)) / 2;
        }
    }

    [Fact]
    public void RectanglesWhoseEdgesRoundTogetherDoNotEnlargeABatch()
    {
        // One unit is too small to move either edge at this distance.
        const double Far = 1e20;
        var visible = new RectD(1, 2, 3, 4);
        var builder = new PictureBuilder(s_page);
        builder.FillRectangles([new(Far, 0, 1, 1), visible, new(0, -Far, 1, 1)], Colors.Red);

        var picture = builder.Build();
        Assert.Equal(visible, picture.InkBounds);
        var fill = Assert.IsType<PictureCommand.Fill>(Assert.Single(picture.Commands));
        Assert.Equal(4, fill.Path.Points.Length);
    }

    [Fact]
    public void ALineIsAnOpenPath()
    {
        var pen = new Pen(Colors.Black, 1);
        var builder = new PictureBuilder(s_page);
        builder.DrawLine(new(1, 2), new(3, 4), pen);
        builder.DrawPolyline([new(1, 2), new(3, 4), new(5, 0)], pen);
        var paths = builder.Build().Commands.Select(command => ((PictureCommand.Stroke)command).Path).ToArray();

        Assert.Equal([PathCommand.Move, PathCommand.Line], paths[0].Commands.ToArray());
        Assert.Equal([new(1, 2), new(3, 4)], paths[0].Points.ToArray());
        Assert.Equal([PathCommand.Move, PathCommand.Line, PathCommand.Line], paths[1].Commands.ToArray());
        Assert.Equal([new(1, 2), new(3, 4), new(5, 0)], paths[1].Points.ToArray());
    }

    [Fact]
    public void SymbolsShareOneShape()
    {
        var disc = Disc(3);
        var pen = new Pen(Colors.Black, 1);
        PointD[] positions = [new(10, 10), new(40, 20), new(30, 50)];
        var builder = new PictureBuilder(s_page);
        builder.DrawSymbols(disc, positions, Colors.White, pen);
        var symbols = Assert.IsType<PictureCommand.Symbols>(Assert.Single(builder.Build().Commands));

        Assert.Same(disc, symbols.Symbol);
        Assert.Equal(positions, symbols.Positions);
        Assert.Equal(Colors.White, symbols.FillColor);
        Assert.Same(pen, symbols.Outline);
    }

    [Fact]
    public void SymbolsRecordOnlyThePaintThatShows()
    {
        var pen = new Pen(Colors.Black, 2);
        var builder = new PictureBuilder(s_page);
        builder.DrawSymbols(Disc(3), [new(10, 10)], Colors.Transparent, pen);
        builder.DrawSymbols(Disc(3), [new(10, 10)], Colors.White, new(Colors.Black, 0));
        builder.DrawSymbols(Disc(3), [new(10, 10)], Colors.White);

        // A cross has no inside.
        builder.DrawSymbols(Contours([[new(-3, -3), new(3, 3)], [new(-3, 3), new(3, -3)]]), [new(10, 10)], Colors.White, pen);
        var symbols = builder.Build().Commands.Cast<PictureCommand.Symbols>().ToArray();

        Assert.Equal([null, Colors.White, Colors.White, null], symbols.Select(symbol => symbol.FillColor));
        Assert.Equal([pen, null, null, pen], symbols.Select(symbol => symbol.Outline));
    }

    [Fact]
    public void MarksThatPaintNothingAreNotRecorded()
    {
        var pen = new Pen(Colors.Black, 1);
        var round = new Pen(Colors.Black, 1) { Cap = LineCap.Round };
        var flat = new PathBuilder();
        flat.MoveTo(new(0, 5));
        flat.LineTo(new(9, 5));
        const double tiny = double.Epsilon;

        // Each curve lies along its own line.
        var straightCurves = new PathBuilder();
        straightCurves.MoveTo(new(0, 0));
        straightCurves.QuadraticTo(new(5, 5), new(3, 3));
        straightCurves.MoveTo(new(0, 9));
        straightCurves.CubicTo(new(1, 8), new(7, 2), new(9, 0));
        straightCurves.MoveTo(new(0, 1));
        straightCurves.LineTo(new(9, 3));
        Action<PictureBuilder>[] marks =
        [
            builder => builder.FillRectangle(new(1, 1, 0, 5), Colors.Red),
            builder => builder.FillRectangle(new(1, 1, 5, 0), Colors.Red),
            builder => builder.FillRectangle(new(1, 1, 5, 5), new(255, 0, 0, 0)),
            builder => builder.FillRectangles([], Colors.Red),
            builder => builder.FillPath(new PathBuilder().Build(), Colors.Red),
            builder => builder.FillPath(flat.Build(), Colors.Red),
            builder => builder.FillPath(Contours([[new(0, 0), new(10, 10)]]), Colors.Red),
            builder => builder.FillPath(Contours([[new(1, 3), new(2, 6), new(50, 150), new(1, 3)]]), Colors.Red),
            builder => builder.FillPath(Contours([[new(0, 0), new(9, 9)], [new(0, 9), new(9, 0)]]), Colors.Red),
            builder => builder.FillPath(Contours([[new(0.1, 0.1), new(-0.7, -0.7), new(1e9, 1e9)]]), Colors.Red),
            builder => builder.FillPath(Contours([[new(0, 1), new(1, 3), new(-2, -3)]]), Colors.Red),
            builder => builder.FillPath(
                Contours([[new(0, 0), new(tiny, 2 * tiny), new(2 * tiny, 4 * tiny)]]),
                Colors.Red),
            builder => builder.FillPath(straightCurves.Build(), Colors.Red),
            builder => builder.DrawPath(new PathBuilder().Build(), round),
            builder => builder.DrawPath(Contours([[new(0, 0), new(0, 0)], [new(10, 10), new(10, 10)]]), pen),
            builder => builder.DrawPath(Disc(3), new(Colors.Transparent, 1)),
            builder => builder.DrawPath(Disc(3), new(Colors.Black, 0)),
            builder => builder.DrawLine(new(5, 5), new(5, 5), pen),
            builder => builder.DrawPolyline([], round),
            builder => builder.DrawPolyline([new(5, 5)], round),
            builder => builder.DrawSymbols(Disc(3), [], Colors.Red, pen),
            builder => builder.DrawSymbols(Disc(3), [new(1, 1)], Colors.Transparent),
            builder => builder.DrawSymbols(Disc(3), [new(1, 1)], Colors.Transparent, new(Colors.Black, 0)),
            builder => builder.DrawPicture(new PictureBuilder(s_page).Build(), Affine2D.Identity),
            builder => builder.DrawPicture(new PictureBuilder(s_page).Build(), Affine2D.Identity, new(0, 0, 9, 9)),
            builder => builder.DrawPicture(Square(10), Affine2D.Identity, new(20, 0, 5, 5)),
            builder => builder.DrawPicture(Square(10), Affine2D.Identity, new(0, -5, 5, 5)),
            builder => builder.DrawPicture(Square(10), Affine2D.Identity, new(5, 5, 0, 5)),
        ];

        Assert.All(marks, mark =>
        {
            var builder = new PictureBuilder(s_page);
            mark(builder);
            Assert.Empty(builder.Build().Commands);
            Assert.Null(builder.Build().InkBounds);
        });
    }

    [Fact]
    public void OnePartThatPaintsIsEnough()
    {
        var line = Contours([[new(0, 0), new(0, 0)], [new(10, 10), new(20, 10)]]);
        var shape = Contours([[new(0, 0), new(9, 9)], [new(10, 10), new(20, 10), new(20, 20)]]);
        var curve = new PathBuilder();
        curve.MoveTo(new(0, 0));
        curve.QuadraticTo(new(5, 0), new(9, 9));
        var builder = new PictureBuilder(s_page);
        builder.DrawPath(line, new(Colors.Black, 1));
        builder.FillPath(shape, Colors.Red);
        builder.FillPath(curve.Build(), Colors.Red);

        Assert.Equal(3, builder.Build().Commands.Length);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(double.Epsilon)]
    [InlineData(1e-300)]
    [InlineData(1e300)]
    public void AThinTriangleIsNotMistakenForALine(double scale)
    {
        // The last corner is off the diagonal by the smallest step that a double can take.
        var builder = new PictureBuilder(s_page);
        builder.FillPath(
            Contours([[new(0, 0), new(scale, scale), new(3 * scale, Math.BitIncrement(3 * scale))]]),
            Colors.Red);

        _ = Assert.Single(builder.Build().Commands);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-400, 300)]
    [InlineData(-589, -590)]
    public void ALineIsNotMistakenForAThinTriangle(int xExponent, int yExponent)
    {
        // The step from the first point to the last is three times the step to the second, so they are in line. Doubles round
        // the longer step, up in one direction and down in the other. In the last case both products are close to one and a
        // half times the smallest double, so that one becomes once and the other twice that double.
        const long half = 1L << 52;
        PointD At(long x, long y)
        {
            return new(Math.ScaleB(x, xExponent), Math.ScaleB(y, yExponent));
        }

        var builder = new PictureBuilder(s_page);
        builder.FillPath(
            Contours([[At(-2 * half, -2 * half), At(-half + 1, -half - 1), At(half + 3, half - 3)]]),
            Colors.Red);

        Assert.Empty(builder.Build().Commands);
    }

    [Fact]
    public void ALineWhoseProductsRoundApartIsStillALine()
    {
        // The rounded products differ by 2.1e-16 of their sum, which is more than half of what the first check allows for.
        PointD[] corners =
        [
            new(-10272661582161160, 1825.9533414552038),
            new(42905161106147440, -2350.257241417644),
            new(64176290181470880, -4020.741474566783),
        ];

        Assert.Null(Ink.OfFill(Contours([corners]), Colors.Red));
    }

    [Fact]
    public void OnlyPointsExactlyInLineAreALine()
    {
        // Every coordinate is a whole number that a double can hold, but most steps between them are too long for one. A change
        // of one in the last point is then as small as the rounding.
        var numbers = new GeneratedNumbers(20261224);
        var rounded = 0;
        for (var i = 0; i < 5000; i++)
        {
            var (x, y) = (Whole(-(1L << 53), -(1L << 52)), Whole(-(1L << 53), -(1L << 52)));
            var (stepX, stepY) = (Whole(1L << 51, 1L << 52), Whole(1L << 51, 1L << 52));
            var (endX, endY) = (x + (3 * stepX), y + (3 * stepY));
            var off = i % 2 == 0 ? 1 : -1;

            Assert.Null(InkOf(endX, endY));
            Assert.NotNull(InkOf(endX + off, endY));
            Assert.NotNull(InkOf(endX, endY + off));
            rounded += (long)((double)endX - x) != endX - x ? 1 : 0;

            RectD? InkOf(long lastX, long lastY)
            {
                return Ink.OfFill(Contours([[new(x, y), new(x + stepX, y + stepY), new(lastX, lastY)]]), Colors.Red);
            }
        }

        Assert.True(rounded > 1000, $"Only {rounded} steps were rounded.");

        long Whole(long low, long high)
        {
            return (long)numbers.Next(low, high);
        }
    }

    [Fact]
    public void LookingForALineAllocatesNothingWhenTheShapeIsNotOne()
    {
        var path = Contours([[new(0.1, 0.2), new(10.3, 0.4), new(10.5, 20.6)]]);
        _ = Ink.OfFill(path, Colors.Red);

        var before = AllocationCounter.Start();
        var ink = Ink.OfFill(path, Colors.Red);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(path.Bounds, ink);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void ADotShowsAsTheCapOfThePen()
    {
        LineCap[] caps = [LineCap.Round, LineCap.Square];
        Assert.All(caps, cap =>
        {
            var builder = new PictureBuilder(s_page);
            builder.DrawLine(new(5, 5), new(5, 5), new(Colors.Black, 2) { Cap = cap });
            var bounds = builder.Build().InkBounds!.Value;

            // Bounds round outwards, so the last digit can pass the exact corner of a square cap.
            Assert.InRange(bounds.X, 5 - Math.Sqrt(2) - 1e-9, 4);
            Assert.InRange(bounds.Bottom, 6, 5 + Math.Sqrt(2) + 1e-9);
        });
    }

    [Fact]
    public void ATransformWithNoInverseIsRejected()
    {
        // The last one turns, flattens and turns back, so none of its numbers is zero.
        Affine2D[] transforms =
        [
            default,
            Affine2D.CreateScale(0),
            Affine2D.CreateScale(1, 0),
            new(1, 2, 2, 4, 5, 6),
            Affine2D.CreateRotationDegrees(30)
                .Then(Affine2D.CreateScale(1, 0))
                .Then(Affine2D.CreateRotationDegrees(-50)),
        ];
        var child = Square(10);
        var builder = new PictureBuilder(s_page);

        Assert.All(transforms, transform =>
        {
            _ = Assert.Throws<ArgumentException>(nameof(transform), () => builder.DrawPicture(child, transform));
            _ = Assert.Throws<ArgumentException>(nameof(transform), () => builder.DrawPicture(child, transform, new(0, 0, 1, 1)));

            // The mistake is the same when the picture is empty.
            _ = Assert.Throws<ArgumentException>(
                nameof(transform),
                () => builder.DrawPicture(new PictureBuilder(s_page).Build(), transform));
        });
        Assert.Empty(builder.Build().Commands);
    }

    [Fact]
    public void MissingArgumentsAreRejected()
    {
        var builder = new PictureBuilder(s_page);
        var pen = new Pen(Colors.Black, 1);

        _ = Assert.Throws<ArgumentNullException>("path", () => builder.FillPath(null!, Colors.Red));
        _ = Assert.Throws<ArgumentNullException>("path", () => builder.DrawPath(null!, pen));
        _ = Assert.Throws<ArgumentNullException>("pen", () => builder.DrawPath(Disc(1), null!));
        _ = Assert.Throws<ArgumentNullException>("pen", () => builder.DrawLine(default, new(1, 1), null!));
        _ = Assert.Throws<ArgumentNullException>("pen", () => builder.DrawPolyline([], null!));
        _ = Assert.Throws<ArgumentNullException>("rectangles", () => builder.FillRectangles(null!, Colors.Red));
        _ = Assert.Throws<ArgumentNullException>("points", () => builder.DrawPolyline(null!, pen));
        _ = Assert.Throws<ArgumentNullException>("positions", () => builder.DrawSymbols(Disc(1), null!, Colors.Red));
        _ = Assert.Throws<ArgumentNullException>("positions", () => builder.DrawSymbols(Disc(1), null!, Colors.Red, pen));
        _ = Assert.Throws<ArgumentNullException>("symbol", () => builder.DrawSymbols(null!, [], Colors.Red));
        _ = Assert.Throws<ArgumentNullException>("symbol", () => builder.DrawSymbols(null!, [], Colors.Red, pen));
        _ = Assert.Throws<ArgumentNullException>("outline", () => builder.DrawSymbols(Disc(1), [], Colors.Red, null!));
        _ = Assert.Throws<ArgumentNullException>("picture", () => builder.DrawPicture(null!, Affine2D.Identity));
        _ = Assert.Throws<ArgumentNullException>("picture", () => builder.DrawPicture(null!, Affine2D.Identity, default));
    }

    [Fact]
    public void AMarkThatReachesTooFarIsNotRecorded()
    {
        const double Far = double.MaxValue;
        var pen = new Pen(Colors.Black, Far);
        Action<PictureBuilder>[] marks =
        [
            builder => builder.FillRectangle(new(-Far, 0, 1e300, 1), Colors.Red),
            builder => builder.FillRectangles([new(-Far, 0, 1e300, 1), new(1e308, 0, 1e300, 1)], Colors.Red),
            builder => builder.DrawPath(Square(new(1, 1), 1), pen),
            builder => builder.DrawLine(new(-1e308, 0), new(1e308, 0), new(Colors.Black, 1)),
            builder => builder.DrawLine(new(Far, 0), new(Far, 1), new(Colors.Black, 1e300)),
            builder => builder.DrawSymbols(Disc(1e300), [new(Far, 0)], Colors.Red),
            builder => builder.DrawPicture(Square(1e200), Affine2D.CreateScale(1e150)),
        ];

        Assert.All(marks, mark =>
        {
            var builder = new PictureBuilder(s_page);
            builder.FillRectangle(new(1e308, 0, 1e307, 1), Colors.Red);
            var before = builder.Build();
            _ = Assert.Throws<OverflowException>(() => mark(builder));

            Assert.Equal(before.Commands, builder.Build().Commands);
            Assert.Equal(before.InkBounds, builder.Build().InkBounds);
        });
    }

    [Fact]
    public void TheReadmeChartHasTheStatedBounds()
    {
        RectD[] bars = [new(10, 40, 20, 50), new(30, 20, 20, 70), new(50, 60, 20, 30)];
        PointD[] ends = [new(20, 40), new(40, 20), new(60, 60)];

        var disc = new PathBuilder();
        disc.AddEllipse(new PointD(0, 0), 3, 3);
        var outline = new Pen(Colors.Black, 1) { Join = LineJoin.Round };

        var builder = new PictureBuilder(new SizeD(80, 100));
        builder.FillRectangles(bars, Colors.SteelBlue);
        builder.DrawSymbols(disc.Build(), ends, Colors.White, outline);
        builder.DrawLine(new PointD(5, 90), new PointD(75, 90), new Pen(Colors.Black, 2));
        var chart = builder.Build();

        var page = new PictureBuilder(new SizeD(260, 200));
        page.DrawPicture(chart, Affine2D.Identity);
        page.DrawPicture(
            chart,
            Affine2D.CreateScale(2).Then(Affine2D.CreateTranslation(100, 0)),
            new RectD(0, 0, 50, 100));

        Assert.Equal(new RectD(4, 16.5, 72, 74.5), chart.InkBounds);
        Assert.Equal(new RectD(4, 16.5, 196, 165.5), page.Build().InkBounds);
    }

    [Fact]
    public void TheDesignPageChartIsPlacedTwice()
    {
        double[] heights = [3, -1, 2];
        var bars = new RectD[heights.Length];
        var ends = new PointD[heights.Length];
        for (var i = 0; i < heights.Length; i++)
        {
            var top = 60 - (15 * heights[i]);
            bars[i] = RectD.FromCorners(new PointD(30 * i, 60), new PointD(30 * (i + 1), top));
            ends[i] = new PointD((30 * i) + 15, top);
        }

        var disc = new PathBuilder();
        disc.AddEllipse(new PointD(0, 0), 4, 4);

        var builder = new PictureBuilder(new SizeD(90, 90));
        builder.FillRectangles(bars, Colors.SteelBlue);
        builder.DrawSymbols(disc.Build(), ends, Colors.White, new Pen(Colors.Black, 1));
        var chart = builder.Build();

        var page = new PictureBuilder(new SizeD(200, 100));
        page.DrawPicture(chart, Affine2D.CreateTranslation(5, 5));
        page.DrawPicture(chart, Affine2D.CreateRotationDegrees(90).Then(Affine2D.CreateTranslation(195, 5)));
        var twice = page.Build();

        // The bars cover 0 to 90 and 15 to 75. The discs reach 4 above and below, and the pen can reach 2 more.
        Assert.Equal(new RectD(0, 9, 90, 72), chart.InkBounds);
        Assert.Equal(new RectD(5, 5, 181, 90), twice.InkBounds);
    }

    private static Path2D Contours(PointD[][] contours)
    {
        var builder = new PathBuilder();
        foreach (var points in contours)
        {
            builder.MoveTo(points[0]);
            foreach (var point in points.AsSpan(1))
            {
                builder.LineTo(point);
            }
        }

        return builder.Build();
    }

    private static Path2D Disc(double radius)
    {
        var builder = new PathBuilder();
        builder.AddEllipse(default, radius, radius);
        return builder.Build();
    }

    private static Path2D Square(PointD corner, double side)
    {
        var builder = new PathBuilder();
        builder.MoveTo(corner);
        builder.LineTo(new(corner.X + side, corner.Y));
        builder.LineTo(new(corner.X + side, corner.Y + side));
        builder.LineTo(new(corner.X, corner.Y + side));
        builder.Close();
        return builder.Build();
    }

    private static Picture Square(double side)
    {
        var builder = new PictureBuilder(s_page);
        builder.FillRectangle(new(0, 0, side, side), Colors.Red);
        return builder.Build();
    }
}

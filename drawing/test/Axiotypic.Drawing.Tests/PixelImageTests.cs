// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Drawing.Tests;

public class PixelImageTests
{
    // At 1x, the points that the renderer tests are 1/8 of a unit apart, so an edge can move by half of that.
    private const double EdgeTolerance = 0.5 / PixelImage.PointsAcross;

    private static readonly SizeD s_page = new(80, 60);

    private static readonly double[] s_scales = [1, 2];

    [Fact]
    [Trait("Tier", "Slow")]
    public void APictureLooksTheSameAtTwoScales()
    {
        // Every kind of step is here, some of them inside a turned and clipped picture.
        var disc = new PathBuilder();
        disc.AddEllipse(new(0, 0), 4, 3);
        var child = Build(builder =>
        {
            builder.FillRectangles([new(0, 0, 8, 8), new(5, 5, 9, 9)], new(200, 0, 0, 128));
            builder.DrawLine(new(-2, 12), new(16, 2), new(Colors.Green, 1.5) { Dashes = [3, 2] });
        });
        var picture = Build(builder =>
        {
            builder.FillPath(Rings(FillRule.EvenOdd), Colors.SteelBlue);
            builder.DrawPath(Rings(FillRule.NonZero), new(Colors.Black, 1.7));
            builder.DrawSymbols(disc.Build(), [new(50.3, 12.1), new(55.7, 13.4)], Colors.Yellow, new(Colors.Red, 1));
            builder.DrawPicture(
                child,
                Affine2D.Scaling(1.5, 1).Then(Affine2D.RotationDegrees(25)).Then(Affine2D.Translation(48, 32)));
            builder.DrawPicture(child, Affine2D.Translation(5.2, 40.6), new(1, 1, 11, 10));
        });

        var small = PixelImage.Render(picture, 1, Colors.White);
        var large = PixelImage.Render(picture, 2, Colors.White);

        Assert.Equal((80, 60, 160, 120), (small.Width, small.Height, large.Width, large.Height));
        var painted = 0;
        for (var y = 0; y < small.Height; y++)
        {
            for (var x = 0; x < small.Width; x++)
            {
                var four = large[2 * x, 2 * y] + large[(2 * x) + 1, 2 * y]
                    + large[2 * x, (2 * y) + 1] + large[(2 * x) + 1, (2 * y) + 1];
                var difference = Vector4.Abs(small[x, y] - (four / 4));

                // Two edges in a pixel can each be off by 1/16 of it at 1x and half as much at 2x.
                Assert.True(
                    Math.Max(difference.X, Math.Max(difference.Y, difference.Z)) <= 3 * EdgeTolerance,
                    $"{small[x, y]} and {four / 4} at {x}, {y}");
                painted += small[x, y] == Vector4.One ? 0 : 1;
            }
        }

        Assert.True(painted > 1000, $"Only {painted}.");
    }

    [Fact]
    public void AFillCoversItsShape()
    {
        AssertPlaced(builder => builder.FillRectangle(new(10.3, 20.7, 30, 14), Colors.Black), 420, new(25.3, 27.7));
        AssertPlaced(builder => builder.FillPath(Rings(FillRule.NonZero), Colors.Black), Math.PI * 154, new(20, 20));
        AssertPlaced(builder => builder.FillPath(Rings(FillRule.EvenOdd), Colors.Black), Math.PI * 119, new(20, 20));

        // The two halves of this shape run in opposite directions. Its ends are not joined, but a fill joins them.
        AssertPlaced(builder => builder.FillPath(Line([new(20, 10), new(60, 50), new(60, 10), new(20, 50)]), Colors.Black),
            800, new(40, 30));
    }

    [Fact]
    public void ACurveIsFollowed()
    {
        // Under a quadratic with the ends level, the area is 2/3 of the width times the height of the curve.
        var quadratic = new PathBuilder();
        quadratic.MoveTo(new(10, 50));
        quadratic.QuadraticTo(new(40, -10), new(70, 50));
        AssertPlaced(builder => builder.FillPath(quadratic.Build(), Colors.Black), 1200, new(40, 38));

        // This cubic is the same curve.
        var cubic = new PathBuilder();
        cubic.MoveTo(new(10, 50));
        cubic.CubicTo(new(30, 10), new(50, 10), new(70, 50));
        AssertPlaced(builder => builder.FillPath(cubic.Build(), Colors.Black), 1200, new(40, 38));
    }

    [Fact]
    public void ACurveIsFollowedHoweverLargeItIs()
    {
        // The page shows only the tip of the curve y = 4 + x²/4, which is 256 wide. The whole of pixel (3, 8) is inside.
        var page = new SizeD(8, 10);
        var curve = new PathBuilder();
        curve.MoveTo(new(-128, 4100));
        curve.QuadraticTo(new(0, -4092), new(128, 4100));
        var direct = new PictureBuilder(page);
        direct.FillPath(curve.Build(), Colors.Black);

        // The same curve, a thousand times smaller in its own picture.
        var small = new PathBuilder();
        small.MoveTo(new(-0.128, 4.1));
        small.QuadraticTo(new(0, -4.092), new(0.128, 4.1));
        var inner = Build(builder => builder.FillPath(small.Build(), Colors.Black));
        var enlarged = new PictureBuilder(page);
        enlarged.DrawPicture(inner, Affine2D.Scaling(1000));

        Assert.All([direct, enlarged], builder =>
        {
            var image = PixelImage.Render(builder.Build(), 1);
            Assert.Equal(1, image[3, 8].W);
            Assert.Equal(0, image[3, 5].W);
        });
    }

    [Fact]
    public void ACurveTooLargeToFollowIsRejected()
    {
        var curve = new PathBuilder();
        curve.MoveTo(new(0, 0));
        curve.QuadraticTo(new(1e9, 1e9), new(0, 1));
        var picture = Build(builder => builder.FillPath(curve.Build(), Colors.Black));

        Assert.Throws<InvalidOperationException>(() => PixelImage.Render(picture, 1));
    }

    [Theory]
    [InlineData(LineCap.Butt, 0)]
    [InlineData(LineCap.Round, Math.PI * 4)]
    [InlineData(LineCap.Square, 16)]
    public void AStrokeCoversItsLineAndCaps(LineCap cap, double caps)
    {
        var pen = new Pen(Colors.Black, 4) { Cap = cap };

        AssertPlaced(builder => builder.DrawLine(new(10, 10), new(50, 40), pen), 200 + caps, new(30, 25));
        AssertPlaced(builder => builder.DrawPath(Line([new(30, 25)]), pen), caps, new(30, 25));
    }

    [Fact]
    public void ARoundCapIsHalfADisc()
    {
        // The line turns back after 2 units, which is less than the pen reaches. A whole disc at its start would stick out
        // past the cut-off corner.
        var pen = new Pen(Colors.Black, 12) { Cap = LineCap.Round, Join = LineJoin.Bevel };
        var picture = Build(builder => builder.DrawPolyline([new(30, 30), new(32, 30), new(10, 31)], pen));

        var image = PixelImage.Render(picture, 1);

        Assert.Equal(1, image[31, 26].W);
        Assert.Equal(0, image[33, 28].W);
    }

    [Fact]
    public void AWideStrokeOfATightCurveStopsAtItsEnds()
    {
        // A quarter of a circle with a radius of 4, and a pen that reaches 8 to each side. Its inner edge passes through
        // the center, so the stroke is a quarter of a disc of radius 12 and the opposite quarter of one of radius 4.
        var quarter = new PathBuilder();
        var control = 4 * 0.5522847498;
        quarter.MoveTo(new(40, 26));
        quarter.CubicTo(new(40 + control, 26), new(44, 30 - control), new(44, 30));

        AssertArea(builder => builder.DrawPath(quarter.Build(), new(Colors.Black, 16)), 40 * Math.PI);
    }

    [Theory]
    [InlineData(LineJoin.Miter, 4, 64)]
    [InlineData(LineJoin.Miter, 1.4, 32)]
    [InlineData(LineJoin.Bevel, 4, 32)]
    [InlineData(LineJoin.Round, 4, Math.PI * 16)]
    public void ACornerHasTheShapeOfItsJoin(LineJoin join, double limit, double corner)
    {
        // Two lines, 20 long and 16 wide, share an 8 by 8 square inside the corner. The join fills one outside it. With a
        // pen this wide, the joins differ by more than the tolerance.
        var pen = new Pen(Colors.Black, 16) { Join = join, MiterLimit = limit };

        AssertArea(builder => builder.DrawPolyline([new(20, 40), new(20, 20), new(40, 20)], pen), 576 + corner);
        AssertArea(builder => builder.DrawPolyline([new(40, 20), new(20, 20), new(20, 40)], pen), 576 + corner);

        // A closed shape has the join at every corner, including where it starts.
        AssertPlaced(
            builder => builder.DrawPath(Closed([new(20, 20), new(40, 20), new(40, 40), new(20, 40)]), pen),
            1024 + (4 * corner),
            new(30, 30));
    }

    [Fact]
    public void ACornerNextToACurveUsesTheDirectionOfTheCurve()
    {
        // The curve leaves the corner at (30, 20) toward (20, 25), and that makes the corner too sharp for a miter. The
        // same curve in two halves must look the same, as must the whole path drawn backward.
        var pen = new Pen(Colors.Black, 8);
        var whole = new PathBuilder();
        whole.MoveTo(new(10, 20));
        whole.LineTo(new(30, 20));
        whole.QuadraticTo(new(20, 25), new(30, 65));
        var halves = new PathBuilder();
        halves.MoveTo(new(10, 20));
        halves.LineTo(new(30, 20));
        halves.QuadraticTo(new(25, 22.5), new(25, 33.75));
        halves.QuadraticTo(new(25, 45), new(30, 65));
        var backward = new PathBuilder();
        backward.MoveTo(new(30, 65));
        backward.QuadraticTo(new(20, 25), new(30, 20));
        backward.LineTo(new(10, 20));

        Assert.All([whole, halves, backward], path =>
        {
            var image = PixelImage.Render(Build(builder => builder.DrawPath(path.Build(), pen)), 1);
            Assert.Equal(0, image[38, 17].W);
            Assert.Equal(1, image[28, 18].W);
        });
    }

    [Fact]
    public void ACapUsesTheDirectionOfItsCurve()
    {
        // The curve starts straight up, so its square cap is a level bar below the start.
        var curve = new PathBuilder();
        curve.MoveTo(new(30, 40));
        curve.QuadraticTo(new(30, 30), new(40, 30));

        var image = PixelImage.Render(
            Build(builder => builder.DrawPath(curve.Build(), new(Colors.Black, 16) { Cap = LineCap.Square })), 1);

        Assert.All([22, 30, 37], x => Assert.Equal((1f, 0f), (image[x, 47].W, image[x, 48].W)));
        Assert.All([22, 30, 37], y => Assert.Equal((1f, 0f), (image[47, y].W, image[48, y].W)));
    }

    [Theory]
    [InlineData(LineJoin.Miter)]
    [InlineData(LineJoin.Bevel)]
    [InlineData(LineJoin.Round)]
    public void ACornerThatDoesNotTurnChangesNothing(LineJoin join)
    {
        var pen = new Pen(Colors.Black, 2) { Join = join };
        foreach (var scale in s_scales)
        {
            // Put the extra corner on a column of the points that the renderer tests. The page is much taller than the line.
            var middle = 20 + (0.5 / PixelImage.PointsAcross / scale);
            AssertSame([new(10, 10), new(middle, 10), new(40, 10), new(40, 50)], [new(10, 10), new(40, 10), new(40, 50)]);
            AssertSame([new(10, 10), new(middle, middle), new(40, 40)], [new(10, 10), new(40, 40)]);

            void AssertSame(PointD[] withCorner, PointD[] without)
            {
                var first = PixelImage.Render(Build(builder => builder.DrawPolyline(withCorner, pen)), scale);
                var second = PixelImage.Render(Build(builder => builder.DrawPolyline(without, pen)), scale);
                for (var i = 0; i < first.Width * first.Height; i++)
                {
                    var (y, x) = Math.DivRem(i, first.Width);
                    Assert.True(first[x, y] == second[x, y], $"{first[x, y]} and {second[x, y]} at {x}, {y}");
                }
            }
        }
    }

    [Theory]
    [InlineData(LineJoin.Miter)]
    [InlineData(LineJoin.Bevel)]
    public void PointsThatDifferOnlyByRoundingAreOneCorner(LineJoin join)
    {
        // The last point misses the first by about 1e-15.
        var points = Enumerable.Range(0, 4).Select(i =>
        {
            var (sin, cos) = Math.SinCos(i * 2 * Math.PI / 3);
            return new PointD(15 * cos, 15 * sin);
        }).ToArray();
        var pen = new Pen(Colors.Black, 8) { Join = join };
        Assert.NotEqual(points[0], points[3]);

        // Every sample point of the two shapes agrees, so the areas are the same number.
        Assert.Equal(
            Measure(builder => builder.DrawSymbols(Closed(points[..3]), [new(40, 30)], default, pen)),
            Measure(builder => builder.DrawSymbols(Closed(points), [new(40, 30)], default, pen)));
    }

    [Fact]
    public void DashesFollowTheirPattern()
    {
        AssertPlaced(builder => Draw(builder, [6, 4], 0), 4 * 24, new(23, 30));
        AssertPlaced(builder => Draw(builder, [6, 4], 3), 4 * 24, new(25, 30));
        AssertPlaced(builder => Draw(builder, [6, 4], -17), 4 * 24, new(25, 30));

        // Dashes and gaps change places after an odd pattern: 10 on, 5 off, 5 on, 10 off and 5 on.
        AssertPlaced(builder => Draw(builder, [10, 5, 5], 0), 4 * 20, new(20, 30));

        // A dash with no length shows only its caps.
        AssertPlaced(
            builder => builder.DrawLine(
                new(10, 30), new(55, 30), new(Colors.Black, 4) { Dashes = [0, 10], Cap = LineCap.Round }),
            5 * Math.PI * 4,
            new(30, 30));

        // A dash goes around a corner with its join.
        AssertArea(
            builder => builder.DrawPolyline(
                [new(20, 45), new(20, 15), new(50, 15)], new(Colors.Black, 4) { Dashes = [20, 20] }),
            (20 * 4) + (20 * 4));
        AssertArea(
            builder => builder.DrawPolyline(
                [new(20, 45), new(20, 15), new(50, 15)], new(Colors.Black, 4) { Dashes = [20, 20], DashPhase = 20 }),
            (20 * 4) - 4 + 4);

        // The last dash of a closed shape runs on into the first, so the corner where it starts has a join too. The
        // sides are 30 long, and each has a gap of 10 in its middle.
        AssertPlaced(
            builder => builder.DrawPath(
                Closed([new(20, 15), new(50, 15), new(50, 45), new(20, 45)]),
                new(Colors.Black, 4) { Dashes = [20, 10], DashPhase = 10 }),
            4 * 80,
            new(35, 30));

        // The same holds for a last dash that ends exactly where the first one starts, unless the gap has no length.
        Assert.Equal(1, Corner([8, 4]));
        Assert.Equal(0, Corner([16, 0]));

        static float Corner(double[] dashes)
        {
            var square = Closed([new(10, 10), new(30, 10), new(30, 30), new(10, 30)]);
            var pen = new Pen(Colors.Black, 4) { Dashes = [.. dashes] };
            return PixelImage.Render(Build(builder => builder.DrawPath(square, pen)), 1)[9, 9].W;
        }

        static void Draw(PictureBuilder builder, double[] dashes, double phase)
        {
            builder.DrawLine(
                new(5, 30), new(45, 30), new(Colors.Black, 4) { Dashes = [.. dashes], DashPhase = phase });
        }
    }

    [Fact]
    public void APatternStopsAtTheEndOfItsLine()
    {
        var pen = new Pen(Colors.Black, 4) { Cap = LineCap.Round, Dashes = [6, 4] };
        var cap = Math.PI * 4;

        // The line ends with a gap. At some angles, rounding puts the end of the gap just before the end of the line.
        for (var i = 1; i <= 12; i++)
        {
            var (sin, cos) = Math.SinCos(i * 0.13);
            AssertArea(builder => builder.DrawLine(new(10, 10), new(10 + (30 * cos), 10 + (30 * sin)), pen), 3 * (24 + cap));
        }

        // The fourth dot would start where the line ends, so it is not part of the line.
        AssertArea(
            builder => builder.DrawLine(
                new(10, 30), new(40, 30), new(Colors.Black, 4) { Cap = LineCap.Round, Dashes = [0, 10] }),
            3 * cap);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    [InlineData(5, false)]
    [InlineData(-1, false)]
    [InlineData(-5, true)]
    public void ALineWithNoLengthShowsOnlyInADash(double phase, bool isShown)
    {
        var pen = new Pen(Colors.Black, 4) { Cap = LineCap.Round, Dashes = [4, 4], DashPhase = phase };

        AssertArea(builder => builder.DrawLine(new(20, 20), new(20, 20), pen), isShown ? Math.PI * 4 : 0);
    }

    [Fact]
    public void APatternTooSmallToFollowIsRejected()
    {
        // Adding 1e-17 to 10 changes nothing, so stepping through this pattern would never end.
        var pen = new Pen(Colors.Black, 4) { Dashes = [1e-17, 1e-17] };
        var picture = Build(builder => builder.DrawLine(new(10, 30), new(40, 30), pen));

        Assert.Throws<InvalidOperationException>(() => PixelImage.Render(picture, 1));
    }

    [Fact]
    public void AnOddPatternTooLongToRepeatIsRejected()
    {
        // The pen accepts this length, but two rounds of the pattern are more than a double can hold.
        var pen = new Pen(Colors.Black, 4) { Dashes = [1e308], DashPhase = -1 };
        var picture = Build(builder => builder.DrawLine(new(10, 30), new(16, 30), pen));

        Assert.Throws<InvalidOperationException>(() => PixelImage.Render(picture, 1));
    }

    [Fact]
    public void ADashWithNoLengthTurnsWithItsLine()
    {
        // The first dash is on a line at 45 degrees and the last one on a level line, so only the first is a diamond.
        var pen = new Pen(Colors.Black, 8) { Dashes = [0, 20], Cap = LineCap.Square };
        var end = 20 + (20 / Math.Sqrt(2));
        var picture = Build(builder => builder.DrawPolyline([new(20, 20), new(end, end), new(end + 21, end)], pen));

        var image = PixelImage.Render(picture, 1);

        Assert.InRange(image[24, 20].W, 0.9, 1);
        Assert.Equal(0, image[23, 23].W);
        Assert.Equal(0, image[(int)end + 25, (int)end].W);
        Assert.Equal(1, image[(int)end + 23, (int)end + 3].W);
    }

    [Fact]
    public void ANestedPictureIsTransformedAndClipped()
    {
        var line = Build(builder => builder.DrawLine(new(0, 0), new(10, 0), new(Colors.Black, 2)));
        var square = Build(builder => builder.FillRectangle(new(0, 0, 20, 20), Colors.Black));
        var turn = Affine2D.RotationDegrees(30).Then(Affine2D.Translation(40, 10));

        // The transform stretches the width of the line by 4 and its length by 3.
        AssertPlaced(
            builder => builder.DrawPicture(line, Affine2D.Scaling(3, -4).Then(Affine2D.Translation(20, 30))),
            30 * 8,
            new(35, 30));

        // The clip turns with the picture.
        AssertPlaced(
            builder => builder.DrawPicture(square, turn, new(5, 10, 100, 100)), 150, turn.Transform(new PointD(12.5, 15)));

        // A clip inside another lets through only what both do.
        var clipped = Build(builder => builder.DrawPicture(square, Affine2D.Identity, new(5, 0, 30, 30)));
        AssertPlaced(
            builder => builder.DrawPicture(clipped, turn, new(0, 0, 30, 8)), 120, turn.Transform(new PointD(12.5, 4)));
    }

    [Fact]
    public void PicturesNestedTooDeepAreRejected()
    {
        var picture = Build(builder => builder.FillRectangle(new(0, 0, 1, 1), Colors.Red));
        for (var i = 0; i < 200_000; i++)
        {
            var inner = picture;
            picture = Build(builder => builder.DrawPicture(inner, Affine2D.Identity));
        }

        Assert.Throws<InsufficientExecutionStackException>(() => PixelImage.Render(picture, 1));
    }

    [Theory]
    [InlineData(65_536, 65_536)]
    [InlineData(1e10, 1)]
    public void APageWithTooManyPixelsIsRejected(double width, double height)
    {
        var picture = new PictureBuilder(new(width, height)).Build();

        Assert.Throws<OverflowException>(() => PixelImage.Render(picture, 1));
    }

    [Fact]
    public void RectanglesFilledTogetherPaintTheirOverlapOnce()
    {
        RectD[] rectangles = [new(10, 10, 20, 20), new(20, 20, 20, 20)];
        var half = new Rgba32(0, 0, 0, 51);
        var together = PixelImage.Render(Build(builder => builder.FillRectangles(rectangles, half)), 1);
        var separate = PixelImage.Render(
            Build(builder => Array.ForEach(rectangles, rectangle => builder.FillRectangle(rectangle, half))), 1);

        Assert.Equal(0.2, together[15, 15].W, 1e-6);
        Assert.Equal(0.2, together[25, 25].W, 1e-6);
        Assert.Equal(0.36, separate[25, 25].W, 1e-6);
    }

    [Fact]
    public void EachSymbolIsFinishedBeforeTheNext()
    {
        // The second square covers the right edge of the first, outline included.
        var square = Closed([new(-5, -5), new(5, -5), new(5, 5), new(-5, 5)]);
        var picture = Build(builder => builder.DrawSymbols(
            square, [new(20, 20), new(26, 20)], Colors.Red, new(Colors.Blue, 2)));

        var image = PixelImage.Render(picture, 1);

        Assert.Equal(new Vector4(0, 0, 1, 1), image[14, 20]);
        Assert.Equal(new Vector4(1, 0, 0, 1), image[17, 20]);
        Assert.Equal(new Vector4(0, 0, 1, 1), image[21, 20]);
        Assert.Equal(new Vector4(1, 0, 0, 1), image[25, 20]);
    }

    [Fact]
    public void ColorsMixAsInAnSvgViewer()
    {
        // The edge covers half of its pixels. In linear light they would be 188 of 255 and not 128.
        var picture = Build(builder =>
        {
            builder.FillRectangle(new(10, 10, 10.5, 10), Colors.Black);
            builder.FillRectangle(new(40, 10, 10, 10), new(255, 0, 0, 102));
            builder.FillRectangle(new(40, 10, 10, 10), new(0, 0, 255, 51));
        });

        var onWhite = PixelImage.Render(picture, 1, Colors.White);
        var onNothing = PixelImage.Render(picture, 1);

        Assert.Equal(new Vector4(0.5f, 0.5f, 0.5f, 1), onWhite[20, 15]);
        Assert.Equal(new Vector4(0, 0, 0, 0.5f), onNothing[20, 15]);

        // Red at 0.4 and then blue at 0.2 over it.
        AssertColor(new(0.8f, 0.48f, 0.68f, 1), onWhite[45, 15]);
        AssertColor(new(0.32f, 0, 0.2f, 0.52f), onNothing[45, 15]);

        static void AssertColor(Vector4 expected, Vector4 actual)
        {
            Assert.True((expected - actual).Length() < 1e-6, $"{actual}");
        }
    }

    /// <summary>Checks the area and the center of a mark in logical units, at 1x and 2x.</summary>
    private static void AssertPlaced(Action<PictureBuilder> draw, double area, PointD center)
    {
        foreach (var (actualArea, actualCenter) in Measure(draw))
        {
            AssertNear(area, actualArea);
            if (area > 0)
            {
                Assert.Equal(center.X, actualCenter.X, EdgeTolerance);
                Assert.Equal(center.Y, actualCenter.Y, EdgeTolerance);
            }
        }
    }

    private static void AssertArea(Action<PictureBuilder> draw, double area)
    {
        Assert.All(Measure(draw), actual => AssertNear(area, actual.Area));
    }

    private static void AssertNear(double area, double actual)
    {
        Assert.True(Math.Abs(area - actual) <= 0.02 * area, $"The area is {actual} and not {area}.");
    }

    private static List<(double Area, PointD Center)> Measure(Action<PictureBuilder> draw)
    {
        var picture = Build(draw);
        return [.. s_scales.Select(scale =>
        {
            var image = PixelImage.Render(picture, scale);
            var (total, sumX, sumY) = (0.0, 0.0, 0.0);
            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    double alpha = image[x, y].W;
                    total += alpha;
                    sumX += alpha * (x + 0.5);
                    sumY += alpha * (y + 0.5);
                }
            }

            var center = total == 0 ? default : new PointD(sumX / total / scale, sumY / total / scale);
            return (total / (scale * scale), center);
        })];
    }

    private static Picture Build(Action<PictureBuilder> draw)
    {
        var builder = new PictureBuilder(s_page);
        draw(builder);
        return builder.Build();
    }

    /// <summary>Makes an ellipse inside another. Both run the same way, so only the even-odd rule makes a hole.</summary>
    private static Path2D Rings(FillRule rule)
    {
        var builder = new PathBuilder(rule);
        builder.AddEllipse(new(20, 20), 14, 11);
        builder.AddEllipse(new(20, 20), 7, 5);
        return builder.Build();
    }

    private static Path2D Line(PointD[] points)
    {
        return Contour(points, isClosed: false);
    }

    private static Path2D Closed(PointD[] points)
    {
        return Contour(points, isClosed: true);
    }

    private static Path2D Contour(PointD[] points, bool isClosed)
    {
        var builder = new PathBuilder();
        builder.MoveTo(points[0]);

        // A contour needs a second command. For one point, that is a line with no length.
        foreach (var point in points.Length == 1 ? points : points[1..])
        {
            builder.LineTo(point);
        }

        if (isClosed)
        {
            builder.Close();
        }

        return builder.Build();
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Axiotypic.Testing;

namespace Axiotypic.Drawing.Tests;

public class SvgWriterTests
{
    // The plan allows every point to move this far.
    private const double Tolerance = 0.002;

    private static readonly SizeD s_page = new(100, 100);

    [Fact]
    public void AnIconWithAHoleAClipAndATurnedCopyIsWrittenLikeThis()
    {
        // This also checks that the bytes are the same on every platform that runs the tests.
        const string expected = """
            <?xml version="1.0" encoding="utf-8"?>
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="60" height="30" viewBox="0 0 60 30" role="img">
              <title>Nuts &amp; bolts &lt;2&gt;</title>
              <desc>A nut, then half of it turned.</desc>
              <defs>
                <path id="symbol1" d="M-1 -1L1 -1L0 1Z" />
                <clipPath id="clip1">
                  <path d="M0 0L10 0L10 20L0 20Z" />
                </clipPath>
                <g id="picture1">
                  <path d="M0 0L20 0L20 20L0 20ZM5 5L15 5L10 15Z" fill-rule="evenodd" fill="#4682b4" />
                  <path d="M0 10L20 10" fill="none" stroke="#000000" stroke-opacity="0.502" stroke-width="0.5" stroke-linecap="round" />
                  <g fill="none" stroke="#ff0000" stroke-width="0.25">
                    <use xlink:href="#symbol1" x="2.5" y="2.5" />
                    <use xlink:href="#symbol1" x="17.5" y="2.5" />
                  </g>
                </g>
              </defs>
              <use xlink:href="#picture1" transform="translate(5 5)" />
              <use xlink:href="#picture1" transform="matrix(0.866025404 0.5 -0.5 0.866025404 40 5)" clip-path="url(#clip1)" />
            </svg>

            """;
        var icon = Icon();
        var page = new PictureBuilder(new(60, 30));
        page.DrawPicture(icon, Affine2D.CreateTranslation(5, 5));
        page.DrawPicture(
            icon,
            Affine2D.CreateRotationDegrees(30).Then(Affine2D.CreateTranslation(40, 5)),
            new(0, 0, 10, 20));

        var bytes = Write(
            page.Build(),
            new() { Title = "Nuts & bolts <2>", Description = "A nut, then half of it turned." });

        Assert.Equal(expected.ReplaceLineEndings("\n"), Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void APrefixStartsEveryNameAndChangesNothingElse()
    {
        var icon = Icon();
        var picture = Build(builder =>
        {
            builder.DrawPicture(icon, Affine2D.Identity);
            builder.DrawPicture(icon, Affine2D.CreateTranslation(40, 0), new(0, 0, 10, 20));
        });

        var text = Encoding.UTF8.GetString(Write(picture, new() { IdPrefix = "Fig_2-" }));
        var root = Parse(Encoding.UTF8.GetBytes(text));

        Assert.Equal(
            ["Fig_2-symbol1", "Fig_2-clip1", "Fig_2-picture1"],
            root.Descendants().Select(element => Attribute(element, "id")).OfType<string>());
        Assert.Equal(
            ["#Fig_2-symbol1", "#Fig_2-symbol1", "#Fig_2-picture1", "#Fig_2-picture1"],
            root.Descendants(Svg("use")).Select(Reference));
        Assert.Equal("url(#Fig_2-clip1)", Only(root, "clip-path"));
        Assert.Equal(Encoding.UTF8.GetString(Write(picture)), text.Replace("Fig_2-", "", StringComparison.Ordinal));
        Assert.Equal(Write(picture), Write(picture, new() { IdPrefix = "" }));
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("2a")]
    [InlineData("-a")]
    [InlineData("_a")]
    [InlineData("a b")]
    [InlineData("a)")]
    [InlineData("a#")]
    [InlineData("a%41")]
    [InlineData("a\"")]
    [InlineData("a\n")]
    [InlineData("é")]
    [InlineData("aé")]
    public void APrefixThatAReferenceWouldHaveToEscapeIsRejected(string prefix)
    {
        _ = Assert.Throws<ArgumentException>("value", () => new SvgOptions { IdPrefix = prefix });
    }

    [Fact]
    public void TheFileDoesNotDependOnTheRunOrTheCulture()
    {
        var picture = RandomPicture(new(20261224), []);
        var expected = Write(picture);
        var culture = CultureInfo.CurrentCulture;
        try
        {
            var changed = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            changed.NumberFormat.NumberDecimalSeparator = ",";
            changed.NumberFormat.NegativeSign = "minus";
            CultureInfo.CurrentCulture = changed;

            Assert.Equal("minus0,5", $"{-0.5}");
            Assert.Equal(expected, Write(picture));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        Assert.Equal(expected, Write(picture));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void RandomPicturesKeepEveryMarkInItsPlace()
    {
        var numbers = new GeneratedNumbers(20261225);
        var (marks, clipped, shared) = (0, 0, 0);
        for (var i = 0; i < 400; i++)
        {
            var picture = RandomPicture(numbers, []);
            var root = Parse(Write(picture));
            var expected = PageMark.Replay(picture);

            AssertSame(expected, SvgReader.Read(root));
            marks += expected.Count;
            clipped += expected.Count(mark => mark.Clips.Length > 1);
            shared += root.Descendants(Svg("g")).Count(group => Attribute(group, "id") is not null);
        }

        Assert.True(marks > 5000 && clipped > 1000 && shared > 200, $"Only {marks}, {clipped} and {shared}.");
    }

    [Fact]
    public void TheFarCornerOfATurnedGroupStaysInPlace()
    {
        // With three decimals in the factors, this corner moves by up to 1 unit.
        var child = Build(builder => builder.DrawPolyline([new(0, 0), new(1200, 800)], new(Colors.Black, 1)));
        for (var degrees = -180.0; degrees < 180; degrees += 7.3)
        {
            var picture = Build(builder => builder.DrawPicture(child, Affine2D.CreateRotationDegrees(degrees)));

            AssertSame(PageMark.Replay(picture), Read(picture));
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-2)]
    public void AClipKeepsTheBlueFillAtAShallowQuadraticTurn(double top)
    {
        // At t = 1/4 the curve passes through (0, -1) and continues upwards into the clip ending at -1.
        var path = new PathBuilder();
        path.MoveTo(new(-2e9, 1e16));
        path.QuadraticTo(new(2e9, -3e16), new(6e9, 9e16 - 16));
        var child = new PictureBuilder(new(8, 1));
        child.FillPath(path.Build(), Colors.Blue);
        var page = new PictureBuilder(new(8, 1));
        page.DrawPicture(child.Build(), Affine2D.CreateTranslation(0, -top), new(0, top, 8, 1));
        AssertClippedBlueCurve(page.Build(), PathCommand.Quadratic);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClipKeepsACubicThatCrossesItsEdgeAtTheQuarterPoint(bool reverse)
    {
        // At t = 1/4 the forward curve passes through (0, -change) and continues into the clip.
        const double Change = 74_506_000;
        PointD[] points = [new(-3e9, 1e16), new(1e9, -1e16), new(5e9, -3e16), new(9e9, 27e16 - (64 * Change))];
        if (reverse)
        {
            Array.Reverse(points);
        }

        var path = new PathBuilder();
        path.MoveTo(points[0]);
        path.CubicTo(points[1], points[2], points[3]);
        var child = new PictureBuilder(new(8, 1));
        child.FillPath(path.Build(), Colors.Blue);
        var page = new PictureBuilder(new(8, 1));
        page.DrawPicture(child.Build(), Affine2D.CreateTranslation(0, Change + 1), new(0, -Change - 1, 8, 1));
        AssertClippedBlueCurve(page.Build(), PathCommand.Cubic);
    }

    [Theory]
    [InlineData(10_000_000, 0)]
    [InlineData(-10_000_000, 0)]
    [InlineData(0, 10_000_000)]
    [InlineData(0, -10_000_000)]
    public void TheFarEndOfATurnedLineStaysInPlace(double x, double y)
    {
        var child = Build(builder => builder.DrawLine(new(0, 0), new(x, y), new(Colors.Black, 1)));
        var picture = Build(builder => builder.DrawPicture(child, Affine2D.CreateRotationDegrees(30)));

        AssertSame(PageMark.Replay(picture), Read(picture));
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(0, 0)]
    [InlineData(46_378.375, 0)]
    [InlineData(500_000.3, 4_649_776.3)]
    [InlineData(1_790_000_000, -3)]
    [InlineData(-1.79e10, 6e9)]
    public void APictureFarFromItsOriginKeepsItsPlaceInABrowser(double x, double y)
    {
        // Browsers hold numbers in single precision. Dates and map grids are too large for it.
        var numbers = new GeneratedNumbers(20261227);
        var far = new VectorD(x, y);
        var seen = 0;
        for (var i = 0; i < 300; i++)
        {
            // The outer picture is far from its origin. So is the inner one, which is placed twice, once with a clip.
            var scale = Math.Pow(10, numbers.Next(-1, 2));
            var size = 100 / scale;
            PointD Point() => new PointD(numbers.Next(0, size), numbers.Next(0, size)) + far;
            PointD[] line = [Point(), Point(), Point()];
            PointD[] positions = [Point(), Point()];
            var pen = new Pen(Colors.Black, size / 50);
            var inner = Build(builder =>
            {
                builder.DrawPolyline(line, pen);
                builder.DrawSymbols(Triangle(), positions, Colors.Red);
            });
            var turn = Affine2D.CreateTranslation(-x - (size / 2), -y - (size / 2))
                .Then(Affine2D.CreateRotationDegrees(numbers.Next(-180, 180)))
                .Then(Affine2D.CreateTranslation(x + (size / 2), y + (size / 2)));
            var clip = RectD.FromCorners(Point(), Point());
            var outer = Build(builder =>
            {
                builder.DrawPicture(inner, turn, clip);
                builder.DrawPicture(inner, Affine2D.CreateTranslation(size / 9, 0));
                builder.DrawPolyline(positions, pen);
            });
            var toPage = Affine2D.CreateTranslation(-x, -y).Then(Affine2D.CreateScale(scale));
            var picture = Build(builder => builder.DrawPicture(outer, toPage, new(x, y, size, size)));
            var root = Parse(Write(picture));
            var expected = PageMark.Replay(picture);

            AssertSame(expected, SvgReader.Read(root));
            seen += CountShownInABrowser(expected, root);
        }

        Assert.True(seen > 2000, $"Only {seen}.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFarPictureIsMeasuredFromTheCopyThatNeedsItMost(bool isWholeFirst)
    {
        // One copy shows a whole series on the page. The other enlarges its end.
        var series = Build(builder => builder.DrawPolyline(
            [new(0, 0), new(1e9, 0), new(1e9 + 33, 40), new(1e9 + 66, 20)],
            new(Colors.Black, 1)));
        var picture = Build(builder =>
        {
            for (var i = 0; i < 2; i++)
            {
                if (i == 0 == isWholeFirst)
                {
                    builder.DrawPicture(series, Affine2D.CreateScale(1e-7, 1));
                }
                else
                {
                    builder.DrawPicture(series, Affine2D.CreateTranslation(-1e9, 0));
                }
            }
        });
        var root = Parse(Write(picture));
        var expected = PageMark.Replay(picture);

        AssertSame(expected, SvgReader.Read(root));
        Assert.Equal(7, CountShownInABrowser(expected, root));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DifferentCopiesCanNeedANewOriginOnDifferentAxes(bool horizontalFirst)
    {
        // Each copy shows one arm of the corner. At a billion, single precision loses the offset of 23.
        const double far = 1e9;
        var corner = Build(builder => builder.DrawPolyline(
            [new(far + 1e7, far + 23), new(far + 23, far + 23), new(far + 23, far + 1e7)],
            new(Colors.Black, 6)));
        var horizontal = new Affine2D(1e-6, 0, 0, 1, -1000, -far);
        var vertical = new Affine2D(1, 0, 0, 1e-6, -far, -1000);
        var picture = Build(builder =>
        {
            builder.DrawPicture(corner, horizontalFirst ? horizontal : vertical);
            builder.DrawPicture(corner, horizontalFirst ? vertical : horizontal);
        });

        Assert.Equal(4, CountShownInABrowser(PageMark.Replay(picture), Parse(Write(picture))));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(28)]
    [InlineData(400)]
    public void DeepNestingKeepsEveryMarkInItsPlace(int levels)
    {
        // Every number here lies almost half a digit from the text that nine decimals give it, always to the same side.
        const double error = 0.4999e-9;
        var step = new Affine2D(1 - error, -error, -error, 1 - error, -error, -error);
        var shape = Closed(new(5.01e-8, 5.01e-8), new(1e-5, 0), new(0, 1e-5));
        PointD[] position = [new(0.9999899501, 0.9999899501)];
        var picture = Build(builder => builder.DrawSymbols(shape, position, Colors.Red));
        for (var i = 0; i < levels; i++)
        {
            var inner = picture;
            picture = Build(builder => builder.DrawPicture(inner, step));
        }

        var page = Build(builder => builder.DrawPicture(picture, Affine2D.CreateScale(9999)));

        AssertSame(PageMark.Replay(page), Read(page));
    }

    [Fact]
    public void ATinyShapeInALargeCopyStaysInPlace()
    {
        // Nine decimals would lose this offset, which is 0.004 units on the page.
        var dot = Build(builder => builder.FillRectangle(new(0, 0, 1e-6, 1e-6), Colors.Red));
        var moved = Build(builder => builder.DrawPicture(dot, Affine2D.CreateTranslation(4e-10, 0)));
        var picture = Build(builder => builder.DrawPicture(moved, Affine2D.CreateScale(1e7)));

        AssertSame(PageMark.Replay(picture), Read(picture));
    }

    [Fact]
    public void ASlantStretchesMoreThanEitherAxis()
    {
        Assert.Equal((1 + Math.Sqrt(5)) / 2, SvgNumber.Stretch(new(1, 0, 1, 1, 0, 0)), 1e-15);
        Assert.Equal(3, SvgNumber.Stretch(Affine2D.CreateScale(2, -3)));
    }

    [Theory]
    [InlineData(1, "M0.333 0.667L-0.333 0.667")]
    [InlineData(10, "M0.3333 0.6667L-0.3333 0.6667")]
    [InlineData(200, "M0.333333 0.666667L-0.333333 0.666667")]
    [InlineData(0.001, "M0.333 0.667L-0.333 0.667")]
    public void AnEnlargedShapeGetsMoreDecimals(double scale, string expected)
    {
        PointD[] ends = [new(1.0 / 3, 2.0 / 3), new(-1.0 / 3, 2.0 / 3)];
        var child = Build(builder => builder.DrawPolyline(ends, new(Colors.Black, 1)));
        var root = Parse(Write(Build(builder => builder.DrawPicture(child, Affine2D.CreateScale(scale)))));

        Assert.Equal(expected, Only(root, "d"));
    }

    [Fact]
    public void DashesGetMoreDecimalsThanPositions()
    {
        // The pattern repeats, so an error in it adds up along the line.
        var pen = new Pen(Colors.Black, 1.0 / 3) { Dashes = [1.0 / 3, 2.0 / 3], DashPhase = 1.0 / 3 };
        var child = Build(builder => builder.DrawLine(new(0, 0), new(1, 0), pen));
        var root = Parse(Write(Build(builder => builder.DrawPicture(child, Affine2D.CreateScale(200)))));

        Assert.Equal("0.333333", Only(root, "stroke-width"));
        Assert.Equal("0.333333333333 0.666666666667", Only(root, "stroke-dasharray"));
        Assert.Equal("0.333333333333", Only(root, "stroke-dashoffset"));
    }

    [Theory]
    [InlineData(0.0004)]
    [InlineData(1e-20)]
    [InlineData(double.Epsilon)]
    public void APositivePageSizeAndStrokeWidthStayPositive(double length)
    {
        var page = new PictureBuilder(new(length, length));
        page.DrawLine(new(0, 0), new(1, 1), new(Colors.Black, length));
        var root = Parse(Write(page.Build()));

        var width = root.Attribute("width")!.Value;
        Assert.Equal(length, SvgReader.Number(width));
        Assert.Equal(width, root.Attribute("height")!.Value);
        Assert.Equal($"0 0 {width} {width}", root.Attribute("viewBox")!.Value);
        Assert.Equal(length, SvgReader.Number(Only(root, "stroke-width")));
    }

    [Fact]
    public void ATinyDashPatternKeepsItsDashesGapsAndPhase()
    {
        // An all-zero pattern would turn this into a solid line. Only the first dash should have no length.
        var pen = new Pen(Colors.Black, 1) { Dashes = [0, 1e-10, 2e-10, 3e-10], DashPhase = -5e-11 };
        var picture = Build(builder => builder.DrawLine(new(0, 0), new(1, 1), pen));

        var copy = Assert.Single(Read(picture)).Outline!;

        Assert.Equal(pen.Dashes.AsSpan(), copy.Dashes.AsSpan());
        Assert.Equal(pen.DashPhase, copy.DashPhase);
    }

    [Theory]
    [InlineData(1.42, "1.42")]
    [InlineData(2, "2")]
    [InlineData(1.4142135623730951, "1.414213563")]
    [InlineData(1.1547005383792517, "1.154700539")]
    [InlineData(1e8, "10000")]
    public void AMiterLimitIsRoundedUpAndNeverHuge(double limit, string expected)
    {
        // A square corner needs the square root of 2. With any less, a viewer can cut the point off. With a limit of
        // ten million or more, some leave the whole line out.
        PointD[] corner = [new(0, 9), new(0, 0), new(9, 0)];
        var pen = new Pen(Colors.Black, 1) { MiterLimit = limit };

        var root = Parse(Write(Build(builder => builder.DrawPolyline(corner, pen))));

        Assert.Equal(expected, Only(root, "stroke-miterlimit"));
    }

    [Fact]
    public void AStrokeKeepsPointsApartThatLieCloseTogether()
    {
        // With three decimals, each side of this triangle turns by up to 24 degrees. The pen would turn with it.
        const string three = "M0 0L0.001 0L0 0.001Z";
        const string six = "M0 0L0.0011 0.0004L0.0004 0.0011Z";
        var path = Closed(new(0, 0), new(0.0011, 0.0004), new(0.0004, 0.0011));
        var pen = new Pen(Colors.Black, 1);

        Assert.Equal(three, Data(builder => builder.FillPath(path, Colors.Red)));
        Assert.Equal(six, Data(builder => builder.DrawPath(path, pen)));
        Assert.Equal(three, Data(builder => builder.DrawSymbols(path, [new(1, 1)], Colors.Red)));
        Assert.Equal(six, Data(builder => builder.DrawSymbols(path, [new(1, 1)], Colors.Red, pen)));

        // The line that closes a contour counts too.
        var nearlyClosed = Closed(new(0, 0), new(50, 0), new(50, 50), new(0.0004, 0.0011));
        Assert.Equal("M0 0L50 0L50 50L0.0004 0.0011Z", Data(builder => builder.DrawPath(nearlyClosed, pen)));
    }

    [Fact]
    public void AStrokeJoinsPointsThatNearlyTouch()
    {
        // Alone, the second of each pair would round to 80.187 or 50.187. A segment between them would cut a corner.
        var path = Closed(
            new(80, 50.1875),
            new(20, 80.1875),
            new(20, Math.BitDecrement(80.1875)),
            new(20, 20),
            new(80, Math.BitDecrement(50.1875)));

        Assert.Equal(
            "M80 50.188L20 80.188L20 80.188L20 20L80 50.188Z",
            Data(builder => builder.DrawPath(path, new(Colors.Black, 10))));
    }

    [Fact]
    public void ALongRunOfTinyStepsStaysInPlace()
    {
        // Each step alone is too short to keep.
        var points = Enumerable.Range(0, 20_001).Select(i => new PointD(i / 100_000.0, 0)).ToArray();
        var picture = Build(builder => builder.DrawPolyline(points, new(Colors.Black, 1)));

        AssertSame(PageMark.Replay(picture), Read(picture));
    }

    [Fact]
    public void AnUnusualScaleStillGivesAFewDecimals()
    {
        // Rounding can put the scale of a turn just above 1.
        Assert.Equal(3, SvgNumber.PositionDecimals(Math.BitIncrement(1.0)));
        Assert.Equal(4, SvgNumber.PositionDecimals(1.001));
        Assert.Equal(3 + 309, SvgNumber.PositionDecimals(double.MaxValue));
        var decimals = SvgNumber.FactorDecimals(double.PositiveInfinity);
        Assert.Equal(
            SvgNumber.MaximumLength,
            SvgNumber.Format(-double.MaxValue, decimals).Length + 1 + decimals);
    }

    [Fact]
    public void APictureIsNamedBeforeThePicturesInsideIt()
    {
        var symbols = new[] { Triangle(), Triangle() };
        var inner = Build(builder => builder.DrawSymbols(symbols[0], [new(1, 1)], Colors.Red));
        var outer = Build(builder =>
        {
            builder.DrawPicture(inner, Affine2D.Identity, new(0, 0, 3, 3));
            builder.DrawSymbols(symbols[1], [new(2, 2)], Colors.Red);
        });
        var root = Parse(Write(Build(builder =>
        {
            builder.DrawPicture(inner, Affine2D.Identity);
            builder.DrawPicture(outer, Affine2D.Identity, new(0, 0, 4, 4));
            builder.DrawPicture(outer, Affine2D.Identity, new(0, 0, 3, 3));
        })));

        // Two clips with the same numbers are one definition.
        Assert.Equal(
            ["use #picture2 ", "use #picture1 url(#clip1)", "use #picture1 url(#clip2)"],
            root.Elements(Svg("use")).Select(Describe));
        Assert.Equal(
            ["use #picture2 url(#clip2)", "use #symbol1 ", "use #symbol2 "],
            root.Element(Svg("defs"))!.Elements(Svg("g")).Descendants(Svg("use")).Select(Describe));

        static string Describe(XElement element)
        {
            return $"use {Reference(element)} {Attribute(element, "clip-path")}";
        }
    }

    [Fact]
    public void AnEdgeOfAClipFarFromTheInkMovesCloser()
    {
        // A huge number is the way to leave a side open. Viewers lose a clip with an edge like that.
        var ink = Build(builder => builder.FillRectangle(new(0, 0, 10, 10), Colors.Red));
        var clip = RectD.FromCorners(new(5, -1e30), new(1e30, 1e30));

        Assert.Equal("M5 -10000L10010 -10000L10010 10010L5 10010Z", Clip(ink, 1));
        Assert.Equal("M5 -100L110 -100L110 110L5 110Z", Clip(ink, 1000));

        // The margin is also 10 times the size of the ink, for copies that are drawn smaller than the largest one.
        var wide = Build(builder => builder.FillRectangle(new(0, 0, 4000, 10), Colors.Red));
        Assert.Equal("M5 -40000L44000 -40000L44000 40010L5 40010Z", Clip(wide, 1));

        string Clip(Picture picture, double scale)
        {
            var root = Parse(Write(Build(builder => builder.DrawPicture(picture, Affine2D.CreateScale(scale), clip))));
            return Attribute(Assert.Single(root.Descendants(Svg("clipPath"))).Element(Svg("path"))!, "d")!;
        }
    }

    [Fact]
    public void ATurnGetsNoExtraDecimals()
    {
        var child = Build(builder => builder.DrawLine(new(1.0 / 3, 0), new(9, 0), new(Colors.Black, 1)));
        for (var degrees = 0; degrees < 360; degrees++)
        {
            var turn = Affine2D.CreateRotationDegrees(degrees);
            var root = Parse(Write(Build(builder => builder.DrawPicture(child, turn))));

            Assert.Equal("M0.333 0L9 0", Only(root, "d"));
        }
    }

    [Fact]
    public void ADefinitionServesItsMostEnlargedCopy()
    {
        var symbol = Triangle();
        var small = Build(builder => builder.DrawSymbols(symbol, [new(1.0 / 3, 0)], Colors.Red));
        var large = Build(builder => builder.DrawPicture(small, Affine2D.CreateScale(50)));
        var picture = Build(builder =>
        {
            builder.DrawPicture(small, Affine2D.Identity);
            builder.DrawPicture(large, Affine2D.CreateScale(1, 50));
        });
        var root = Parse(Write(picture));

        // The scales multiply to 2500, so four more decimals keep the error the same size.
        Assert.Equal("0.3333333", Only(root, "x"));
        AssertSame(PageMark.Replay(picture), SvgReader.Read(root));
    }

    [Fact]
    public void QuarterTurnsAreExact()
    {
        var child = Build(builder => builder.DrawLine(new(0, 0), new(9, 0), new(Colors.Black, 1)));
        string[] expected = ["matrix(0 1 -1 0 0 0)", "matrix(-1 0 0 -1 0 0)", "matrix(0 -1 1 0 0 0)"];

        Assert.Equal(expected, Enumerable.Range(1, 3).Select(quarter =>
        {
            var turn = Affine2D.CreateRotationDegrees(90 * quarter);
            return Only(Parse(Write(Build(builder => builder.DrawPicture(child, turn)))), "transform");
        }));
    }

    [Fact]
    public void ZeroHasNoMinusSign()
    {
        // SvgReader rejects a minus sign on zero.
        var child = Build(builder =>
        {
            var pen = new Pen(Colors.Black, 1) { Dashes = [1], DashPhase = -1e-12 };
            builder.DrawLine(new(-0.0, -0.0001), new(-1e-300, 5), pen);
            builder.DrawSymbols(Triangle(), [new(-0.0004, -0.0)], Colors.Red);
        });
        var nearlyIdentity = new Affine2D(1, -1e-12, -1e-12, 1, -0.0, -1e-15);
        var picture = Build(builder => builder.DrawPicture(child, nearlyIdentity, new(-0.0001, -0.0, 9, 9)));

        AssertSame(PageMark.Replay(picture), Read(picture));
    }

    [Fact]
    public void ATurnAndItsOppositeLeaveNoTransform()
    {
        var there = Affine2D.CreateRotationDegrees(33).Then(Affine2D.CreateRotationDegrees(-33));
        var child = Build(builder => builder.FillRectangle(new(0, 0, 1, 1), Colors.Red));
        var root = Parse(Write(Build(builder =>
        {
            builder.DrawPicture(child, there);
            builder.DrawPicture(child, there.Then(Affine2D.CreateTranslation(3, 4)));
        })));

        Assert.Equal(
            [null, "translate(3 4)"],
            root.Elements(Svg("use")).Select(element => Attribute(element, "transform")));
    }

    [Theory]
    [InlineData(1, 1, 1, 1.0000000003)]
    [InlineData(1, 1, 1, 0.9999999997)]
    [InlineData(1e-12, 0, 0, 1)]
    public void RoundingDoesNotFlattenAPicture(double a, double b, double c, double d)
    {
        // Nine decimals would put all four corners on one line. The sign of the area also detects a reflection.
        var child = Build(builder => builder.FillRectangle(new(0, 0, 1, 1), Colors.Black));
        var picture = Build(builder => builder.DrawPicture(child, new(a, b, c, d, 0, 0)));

        var corners = Assert.Single(Read(picture)).Points;
        var x = corners[1] - corners[0];
        var y = corners[3] - corners[0];

        Assert.Equal(Math.Sign((a * d) - (b * c)), Math.Sign((x.X * y.Y) - (x.Y * y.X)));
    }

    [Fact]
    public void APenWritesOnlyWhatDiffersFromTheDefaults()
    {
        Pen[] pens =
        [
            new(Colors.Black, 1),
            new(new(1, 2, 3, 4), 0.125) { Cap = LineCap.Square, Join = LineJoin.Bevel, MiterLimit = 9 },
            new(Colors.Lime, 2) { MiterLimit = 2.5, Dashes = [4, 1.0 / 3, 0], DashPhase = -1.5 },
            new(Colors.Lime, 2) { DashPhase = 3 },
            new(Colors.Lime, 2) { Dashes = [5] },
        ];
        var root = Parse(Write(Build(builder =>
        {
            foreach (var pen in pens)
            {
                builder.DrawLine(new(0, 0), new(9, 9), pen);
            }
        })));

        string[] expected =
        [
            "stroke=#000000 stroke-width=1",
            "stroke=#010203 stroke-opacity=0.016 stroke-width=0.125 stroke-linecap=square stroke-linejoin=bevel",
            "stroke=#00ff00 stroke-width=2 stroke-miterlimit=2.5 stroke-dasharray=4 0.333333333 0"
                + " stroke-dashoffset=-1.5",
            "stroke=#00ff00 stroke-width=2",
            "stroke=#00ff00 stroke-width=2 stroke-dasharray=5",
        ];
        Assert.Equal(expected, root.Elements(Svg("path")).Select(element => string.Join(' ', element.Attributes()
            .Where(attribute => attribute.Name.LocalName is not ("d" or "fill"))
            .Select(attribute => $"{attribute.Name.LocalName}={attribute.Value}"))));
    }

    [Fact]
    public void EveryOpacityCanBeReadBack()
    {
        var picture = Build(builder =>
        {
            for (var alpha = 1; alpha <= 255; alpha++)
            {
                builder.FillRectangle(new(alpha, 0, 1, 1), new(1, 2, 3, (byte)alpha));
            }
        });

        Assert.Equal(PageMark.Replay(picture).Select(mark => mark.Fill), Read(picture).Select(mark => mark.Fill));
    }

    [Fact]
    public void WritingOneRectangleReusesTheNumberBuffer()
    {
        var picture = Build(builder => builder.FillRectangle(new(0, 0, 1, 1), Colors.Red));

        // The plan and XML writer take about 9 KiB in Release on .NET 11. Leave room for variation.
        Assert.InRange(BytesAllocatedToWrite(picture), 0, 13 * 1024);
    }

    [Fact]
    public void CopiesOfAPictureReuseTheSameReference()
    {
        var child = Build(builder => builder.FillRectangle(new(0, 0, 1, 1), Colors.Red));
        var picture = Build(builder =>
        {
            for (var i = 0; i < 1_000; i++)
            {
                builder.DrawPicture(child, Affine2D.Identity);
            }
        });

        // A separate string for each reference would take about 40 KiB by itself.
        Assert.InRange(BytesAllocatedToWrite(picture), 0, 20 * 1024);
    }

    [Fact]
    public void ALongPrefixNeedsNoCopyPerDefinitionOrReference()
    {
        var picture = Build(builder =>
        {
            for (var i = 1; i <= 32; i++)
            {
                var icon = Icon();
                builder.DrawPicture(icon, Affine2D.Identity);
                builder.DrawPicture(icon, Affine2D.Identity, new(0, 0, i, 10));
            }
        });

        // Copying the prefix for even just the 32 clips would cost 256 KiB.
        var shortPrefix = BytesAllocatedToWrite(picture, new() { IdPrefix = "a" });
        var longPrefix = BytesAllocatedToWrite(picture, new() { IdPrefix = new string('a', 4096) });
        Assert.InRange(longPrefix, 0, shortPrefix + (16 * 1024));
    }

    [Fact]
    public void ALongPathIsWhole()
    {
        var numbers = new GeneratedNumbers(20261226);
        var points = new PointD[20_000];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new(numbers.Next(-999, 999), numbers.Next(-9, 9));
        }

        var picture = Build(builder => builder.DrawPolyline(points, new(Colors.Black, 1)));

        AssertSame(PageMark.Replay(picture), Read(picture));
    }

    [Fact]
    public void VeryLargeAndSmallNumbersAreWritten()
    {
        var child = Build(builder => builder.DrawLine(new(-1e-300, 0), new(1e-300, 2e-300), new(Colors.Black, 1e-300)));
        var larger = Build(builder => builder.DrawPicture(child, Affine2D.CreateScale(1e150)));
        var marks = Read(Build(builder =>
        {
            builder.DrawLine(new(-1e300, 0), new(1e300, 1), new(Colors.Black, 1));
            builder.DrawPicture(larger, Affine2D.CreateScale(1e150));
        }));

        Assert.Equal(1e300, marks[0].Points[1].X);
        Assert.Equal(1, marks[1].Points[1].X, Tolerance);
        Assert.Equal(2, marks[1].Points[1].Y, Tolerance);
    }

    [Fact]
    public void AnOriginTooLargeForAnotherCopyIsNotUsed()
    {
        // The first copy shows a part that is far from the origin. The second would move that part beyond any double.
        var line = Build(builder => builder.DrawLine(new(0, 0), new(2e200, 0), new(Colors.Black, 1)));
        var root = Parse(Write(Build(builder =>
        {
            builder.DrawPicture(line, Affine2D.CreateTranslation(-1e200, 0));
            builder.DrawPicture(line, Affine2D.CreateScale(1e150, 1), new(0, 0, 1e-100, 1));
        })));

        var data = Only(root.Element(Svg("defs"))!.Element(Svg("g"))!, "d");
        Assert.StartsWith("M0 0L19999", data, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(20_000)]
    [InlineData(-20_000)]
    public void APictureNearItsOwnOriginKeepsItsNumbers(double x)
    {
        var child = Build(builder => builder.DrawLine(new(0, 0), new(9, 0), new(Colors.Black, 1)));

        Assert.Equal("M0 0L9 0", Data(builder => builder.DrawPicture(child, Affine2D.CreateTranslation(x, 0))));
    }

    [Fact]
    public void ScalesThatMultiplyToInfinityAreWritten()
    {
        var picture = Build(builder => builder.FillRectangle(new(1e-300, 1e-300, 1e-300, 1e-300), Colors.Red));
        for (var i = 0; i < 3; i++)
        {
            var smaller = picture;
            picture = Build(builder => builder.DrawPicture(smaller, Affine2D.CreateScale(1e150)));
        }

        // No transform can hold all three scales at once, so this looks at the shape alone.
        var data = Only(Parse(Write(picture)), "d");
        Assert.Equal(1e-300, SvgReader.Number(data[1..data.IndexOf(' ', StringComparison.Ordinal)]), 1e-311);
    }

    [Fact]
    public void ATinyShapeSurvivesSeveralEnlargements()
    {
        // The product of the scales overflows, but the square on the page is about 4.94 units wide.
        var picture = Build(builder => builder.FillRectangle(new(0, 0, double.Epsilon, double.Epsilon), Colors.Red));
        for (var i = 0; i < 3; i++)
        {
            var inner = picture;
            picture = Build(builder => builder.DrawPicture(inner, Affine2D.CreateScale(1e108)));
        }

        var data = Only(Parse(Write(picture)), "d");
        var side = data.Split('L')[1].Split(' ')[0];
        Assert.Equal(double.Epsilon, SvgReader.Number(side));
    }

    [Fact]
    public void DoublingAPictureManyTimesKeepsTheFileSmall()
    {
        // Written out in full, this picture would have 2 to the power 60 squares.
        var picture = Build(builder => builder.FillRectangle(new(0, 0, 1, 1), Colors.Red));
        for (var i = 0; i < 60; i++)
        {
            var half = picture;
            picture = Build(builder =>
            {
                builder.DrawPicture(half, Affine2D.Identity);
                builder.DrawPicture(half, Affine2D.CreateTranslation(1, 0));
            });
        }

        Assert.InRange(Write(picture).Length, 1, 20_000);
    }

    [Fact]
    public void APictureThatIsPlacedAsItIsNeedsNoGroup()
    {
        // Some viewers reject a file with more than 255 elements inside each other.
        var picture = Build(builder => builder.FillRectangle(new(0, 0, 1, 1), Colors.Red));
        for (var i = 1; i < 300; i++)
        {
            var before = picture;
            picture = Build(builder =>
            {
                builder.DrawPicture(before, Affine2D.Identity);
                builder.FillRectangle(new(i, 0, 1, 1), Colors.Red);
            });
        }

        var root = Parse(Write(picture));

        Assert.Equal(300, root.Elements(Svg("path")).Count());
        AssertSame(PageMark.Replay(picture), SvgReader.Read(root));
    }

    [Fact]
    public void DeepGroupsUseASmallStackAndLittleSpace()
    {
        // Each group here stays open while the next ones are written.
        const int levels = 400;
        var picture = Build(builder => builder.FillRectangle(new(0, 0, 1, 1), Colors.Red));
        for (var i = 0; i < levels; i++)
        {
            var inner = picture;
            picture = Build(builder => builder.DrawPicture(inner, Affine2D.CreateTranslation(1, 0)));
        }

        byte[] bytes = [];
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(() => bytes = Write(picture)), 256 * 1024);
        thread.Start();
        thread.Join();

        Assert.Null(failure);

        // Each translated group takes fewer than 40 bytes without indentation.
        Assert.InRange(bytes.Length, 1, levels * 80);
        AssertSame(PageMark.Replay(picture), SvgReader.Read(Parse(bytes)));
    }

    [Fact]
    public void PlanningADeepPictureDoesNotDependOnTheThreadStack()
    {
        var picture = Build(builder => builder.FillRectangle(new(0, 0, 1, 1), Colors.Red));
        for (var i = 0; i < 20_000; i++)
        {
            var inner = picture;
            picture = Build(builder => builder.DrawPicture(inner, Affine2D.Identity));
        }

        // An identity transform needs no group, however many parents the square has.
        Assert.Equal("M0 0L1 0L1 1L0 1Z", Only(Parse(Write(picture)), "d"));
    }

    [Fact]
    public void AnEmptyPictureIsAnEmptyPage()
    {
        var root = Parse(Write(new PictureBuilder(new(10.12345, 0)).Build()));

        Assert.Empty(root.Elements());
        Assert.Equal("0 0 10.123 0", root.Attribute("viewBox")!.Value);
        Assert.Null(root.Attribute("role"));
    }

    [Fact]
    public void TheStreamStaysOpenAndHasNoByteOrderMark()
    {
        using var stream = new MemoryStream();
        stream.WriteByte((byte)'!');
        SvgWriter.Write(new PictureBuilder(s_page).Build(), stream);
        stream.WriteByte((byte)'!');

        var text = Encoding.Latin1.GetString(stream.ToArray());
        Assert.StartsWith("!<?xml", text, StringComparison.Ordinal);
        Assert.EndsWith(" />\n!", text, StringComparison.Ordinal);

        // A mark would only ever go at the start of a stream.
        Assert.Equal((byte)'<', Write(new PictureBuilder(s_page).Build())[0]);
    }

    [Theory]
    [InlineData(true, false, "The disk is full.")]
    [InlineData(false, true, "The flush failed.")]
    [InlineData(true, true, "The disk is full.")]
    public void TheFirstFailureOfTheStreamReachesTheCaller(bool failWrite, bool failFlush, string message)
    {
        using var stream = new FailingStream(failWrite, failFlush);

        var exception = Assert.Throws<IOException>(() => SvgWriter.Write(new PictureBuilder(s_page).Build(), stream));
        Assert.Equal(message, exception.Message);
        Assert.True(stream.CanWrite);
    }

    [Fact]
    public void ASecondFailureWhileClosingDoesNotHideTheWriteFailure()
    {
        // Fill the XML writer's buffer so that the write fails before the writer is closed.
        var picture = Build(builder =>
        {
            for (var i = 0; i < 1_000; i++)
            {
                builder.FillRectangle(new(i, 0, 1, 1), Colors.Red);
            }
        });
        using var stream = new FailingStream(failWrite: true, failFlush: true);

        var exception = Assert.Throws<IOException>(() => SvgWriter.Write(picture, stream));

        Assert.Equal("The disk is full.", exception.Message);
        Assert.True(stream.CanWrite);
    }

    [Fact]
    public void AStreamThatCannotSeekGetsTheSameFileAndStaysOpen()
    {
        var picture = Icon();
        using var stream = new ForwardOnlyStream();

        SvgWriter.Write(picture, stream);
        var first = stream.ToArray();
        SvgWriter.Write(picture, stream, new SvgOptions());

        Assert.True(stream.CanWrite);
        Assert.Equal(Write(picture), first);
        Assert.Equal([.. first, .. first], stream.ToArray());
    }

    [Fact]
    public void TextIsKeptAsItIs()
    {
        const string text = "Größe <b>&amp;</b> \"𝛼\" 'ß' ]]> שלום";
        var options = new SvgOptions { Title = text, Description = text + "\r\nend" };
        var root = Parse(Write(new PictureBuilder(s_page).Build(), options));

        Assert.Equal(text, root.Element(Svg("title"))!.Value);
        Assert.Equal(text + "\nend", root.Element(Svg("desc"))!.Value);
        Assert.Equal("img", root.Attribute("role")!.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t\r\n\u00A0")]
    public void BlankTextCountsAsNone(string text)
    {
        // An image with a blank name is worse for a screen reader than a plain drawing.
        var root = Parse(Write(new PictureBuilder(s_page).Build(), new() { Title = text, Description = text }));

        Assert.Empty(root.Elements());
        Assert.Null(root.Attribute("role"));
    }

    [Fact]
    public void ACharacterThatXmlDoesNotAllowIsRejected()
    {
        // .NET counts a vertical tab and a form feed as white space.
        string[] texts = ["\0", "a\u0001b", "\v", " \f", "\uD800", "\uFFFF"];
        Assert.All(texts, text =>
        {
            _ = Assert.Throws<ArgumentException>("value", () => new SvgOptions { Title = text });
            _ = Assert.Throws<ArgumentException>("value", () => new SvgOptions { Description = text });
        });
    }

    [Fact]
    public void AReadOnlyStreamIsRejected()
    {
        using var stream = new MemoryStream([], writable: false);
        var picture = Icon();

        _ = Assert.Throws<ArgumentException>("stream", () => SvgWriter.Write(picture, stream));
        _ = Assert.Throws<ArgumentException>("stream", () => SvgWriter.Write(picture, stream, new SvgOptions()));
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void AClosedStreamIsRejected()
    {
        var stream = new MemoryStream();
        stream.Dispose();
        var picture = Icon();

        _ = Assert.Throws<ArgumentException>("stream", () => SvgWriter.Write(picture, stream));
        _ = Assert.Throws<ArgumentException>("stream", () => SvgWriter.Write(picture, stream, new SvgOptions()));
        Assert.Empty(stream.ToArray());
    }

    [Fact]
    public void MissingArgumentsAreRejected()
    {
        var picture = new PictureBuilder(s_page).Build();
        _ = Assert.Throws<ArgumentNullException>("picture", () => SvgWriter.Write(null!, Stream.Null));
        _ = Assert.Throws<ArgumentNullException>("stream", () => SvgWriter.Write(picture, null!));
        _ = Assert.Throws<ArgumentNullException>("stream", () => SvgWriter.Write(picture, null!, new SvgOptions()));
        _ = Assert.Throws<ArgumentNullException>("options", () => SvgWriter.Write(picture, Stream.Null, null!));
    }

    private static void AssertSame(List<PageMark> expected, List<PageMark> actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        foreach (var (first, second) in expected.Zip(actual))
        {
            Assert.Equal(first.Commands, second.Commands);
            Assert.Equal(first.Rule, second.Rule);
            Assert.Equal(first.Fill, second.Fill);
            AssertClose(first, first.Points, second.Points);
            Assert.Equal(first.Clips.Length, second.Clips.Length);
            foreach (var (window, firstClip, secondClip) in first.Windows.Zip(first.Clips, second.Clips))
            {
                AssertClose(
                    first,
                    Array.ConvertAll(firstClip, window.ToInk),
                    Array.ConvertAll(secondClip, window.ToInk));
            }

            Assert.Equal(first.Outline?.Color, second.Outline?.Color);
            if (first.Outline is { } pen && second.Outline is { } copy)
            {
                // An error in a length grows with the shape. Those of the dashes add up along the line as well.
                var scale = Math.Max(first.Scale, 1);
                var length = 0.0005001 / scale;
                var dash = 1e-9 / scale;
                Assert.Equal(pen.Width, copy.Width, length);
                Assert.Equal(pen.Cap, copy.Cap);
                Assert.Equal(pen.Join, copy.Join);
                Assert.Equal(pen.Join == LineJoin.Miter ? pen.MiterLimit : 4, copy.MiterLimit, 1e-9);
                Assert.Equal(pen.Dashes.Length, copy.Dashes.Length);
                Assert.All(pen.Dashes.Zip(copy.Dashes), pair => Assert.Equal(pair.First, pair.Second, dash));
                Assert.Equal(pen.Dashes.IsEmpty ? 0 : pen.DashPhase, copy.DashPhase, dash);
            }
        }
    }

    /// <summary>Checks and counts the points that show, as a viewer with single precision places them.</summary>
    private static int CountShownInABrowser(List<PageMark> expected, XElement root)
    {
        var count = 0;
        var page = new PageMark.Window(new(-1, -1, 102, 102), default, Affine2D.Identity);
        foreach (var (mark, copy) in expected.Zip(SvgReader.Read(root, isSingle: true)))
        {
            foreach (var (first, second) in mark.Points.Zip(copy.Points)
                .Where(pair => page.Holds(pair.First) && mark.Shows(pair.First)))
            {
                // A point 1e12 units from the origin of its picture is out by up to 0.0004 units even in a double.
                Assert.True((first - second).Length <= Tolerance + 0.0004, $"{first} shows at {second}.");
                count++;
            }
        }

        return count;
    }

    private static void AssertClose(PageMark mark, PointD[] expected, PointD[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        foreach (var (first, second) in expected.Zip(actual))
        {
            // The writer promises nothing about a point that a clip hides, but it should still be near its place. Far
            // from the origin, a double cannot hold the difference exactly.
            var share = mark.Shows(first) ? 1e-12 : 1e-6;
            var allowed = Tolerance + (share * (Math.Abs(first.X) + Math.Abs(first.Y)));
            Assert.True((first - second).Length <= allowed, $"{first} is written as {second}.");
        }
    }

    private static Picture RandomPicture(GeneratedNumbers numbers, List<Picture> made)
    {
        Path2D[] shapes = [RandomPath(), RandomPath()];
        RectD[] clips = [RandomRectangle(), RandomRectangle()];
        for (var i = 0; i < 6; i++)
        {
            made.Add(Build(builder =>
            {
                for (var count = 1 + Pick(5); count > 0; count--)
                {
                    AddMark(builder);
                }
            }));
        }

        return made[^1];

        void AddMark(PictureBuilder builder)
        {
            switch (Pick(made.Count == 0 ? 3 : 6))
            {
                case 0:
                    builder.FillPath(RandomPath(), RandomColor());
                    break;
                case 1:
                    builder.DrawPath(RandomPath(), RandomPen());
                    break;
                case 2:
                    var positions = Enumerable.Range(0, 1 + Pick(4)).Select(_ => RandomPoint()).ToArray();
                    var fill = Pick(3) == 0 ? Colors.Transparent : RandomColor();
                    builder.DrawSymbols(shapes[Pick(2)], positions, fill, RandomPen());
                    break;
                default:
                    var scale = Math.Pow(10, numbers.Next(-2, 2));
                    var transform = Affine2D.CreateScale(scale, scale * numbers.Next(-2, -0.1))
                        .Then(Affine2D.CreateRotationDegrees(Pick(3) == 0 ? 90 * Pick(4) : numbers.Next(-180, 180)))
                        .Then(Affine2D.CreateTranslation(numbers.Next(-500, 500), numbers.Next(-500, 500)));
                    var child = made[Pick(made.Count)];
                    if (Pick(2) == 0)
                    {
                        builder.DrawPicture(child, transform);
                    }
                    else
                    {
                        builder.DrawPicture(child, transform, clips[Pick(2)]);
                    }

                    break;
            }
        }

        Path2D RandomPath()
        {
            var path = new PathBuilder((FillRule)Pick(2));
            for (var contours = 1 + Pick(2); contours > 0; contours--)
            {
                path.MoveTo(RandomPoint());
                for (var count = 1 + Pick(4); count > 0; count--)
                {
                    switch (Pick(3))
                    {
                        case 0:
                            path.LineTo(RandomPoint());
                            break;
                        case 1:
                            path.QuadraticTo(RandomPoint(), RandomPoint());
                            break;
                        default:
                            path.CubicTo(RandomPoint(), RandomPoint(), RandomPoint());
                            break;
                    }
                }

                if (Pick(2) == 0)
                {
                    path.Close();
                }
            }

            return path.Build();
        }

        Pen RandomPen()
        {
            return new(RandomColor(), numbers.Next(0.01, 20))
            {
                Cap = (LineCap)Pick(3),
                Join = (LineJoin)Pick(3),
                MiterLimit = Pick(2) == 0 ? 4 : numbers.Next(1, 20),
                Dashes = Pick(2) == 0 ? [] : [numbers.Next(0, 9), numbers.Next(1, 9), numbers.Next(0, 9)],
                DashPhase = numbers.Next(-9, 9),
            };
        }

        Rgba32 RandomColor()
        {
            return new((byte)Pick(256), (byte)Pick(256), (byte)Pick(256), (byte)(1 + Pick(255)));
        }

        RectD RandomRectangle()
        {
            return RectD.FromCorners(RandomPoint(), RandomPoint());
        }

        PointD RandomPoint()
        {
            return new(numbers.Next(-200, 200), numbers.Next(-200, 200));
        }

        int Pick(int count)
        {
            return (int)numbers.Next(0, count);
        }
    }

    private static Picture Icon()
    {
        var nut = new PathBuilder(FillRule.EvenOdd);
        nut.MoveTo(new(0, 0));
        nut.LineTo(new(20, 0));
        nut.LineTo(new(20, 20));
        nut.LineTo(new(0, 20));
        nut.Close();
        nut.MoveTo(new(5, 5));
        nut.LineTo(new(15, 5));
        nut.LineTo(new(10, 15));
        nut.Close();
        var icon = new PictureBuilder(new(20, 20));
        icon.FillPath(nut.Build(), Colors.SteelBlue);
        icon.DrawLine(new(0, 10), new(20, 10), new(new(0, 0, 0, 128), 0.5) { Cap = LineCap.Round });
        icon.DrawSymbols(Triangle(), [new(2.5, 2.5), new(17.5, 2.5)], Colors.Transparent, new(Colors.Red, 0.25));
        return icon.Build();
    }

    private static Path2D Triangle()
    {
        return Closed(new(-1, -1), new(1, -1), new(0, 1));
    }

    private static Path2D Closed(params PointD[] corners)
    {
        var path = new PathBuilder();
        path.MoveTo(corners[0]);
        foreach (var corner in corners[1..])
        {
            path.LineTo(corner);
        }

        path.Close();
        return path.Build();
    }

    private static Picture Build(Action<PictureBuilder> draw)
    {
        var builder = new PictureBuilder(s_page);
        draw(builder);
        return builder.Build();
    }

    private static long BytesAllocatedToWrite(Picture picture, SvgOptions? options = null)
    {
        SvgWriter.Write(picture, Stream.Null, options ?? new());
        return AllocationCounter.Allocated(() =>
        {
            SvgWriter.Write(picture, Stream.Null, options ?? new());
            return Stream.Null;
        });
    }

    private static byte[] Write(Picture picture, SvgOptions? options = null)
    {
        using var stream = new MemoryStream();
        if (options is null)
        {
            SvgWriter.Write(picture, stream);
        }
        else
        {
            SvgWriter.Write(picture, stream, options);
        }

        return stream.ToArray();
    }

    private static XElement Parse(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return XDocument.Load(stream).Root!;
    }

    private static void AssertClippedBlueCurve(Picture picture, PathCommand curve)
    {
        Assert.NotNull(picture.InkBounds);
        var mark = Assert.Single(Read(picture));
        Assert.Equal(Colors.Blue, mark.Fill);
        Assert.Equal([PathCommand.Move, curve], mark.Commands);
        Assert.Equal([new(0, 0), new(8, 0), new(8, 1), new(0, 1)], Assert.Single(mark.Clips));
    }

    private static List<PageMark> Read(Picture picture)
    {
        return SvgReader.Read(Parse(Write(picture)));
    }

    private static XName Svg(string name)
    {
        return XName.Get(name, "http://www.w3.org/2000/svg");
    }

    private static string Reference(XElement element)
    {
        return element.Attribute(XName.Get("href", "http://www.w3.org/1999/xlink"))!.Value;
    }

    private static string? Attribute(XElement element, string name)
    {
        return element.Attribute(name)?.Value;
    }

    /// <summary>Gets the path data of the only shape in a file.</summary>
    private static string Data(Action<PictureBuilder> draw)
    {
        return Only(Parse(Write(Build(draw))), "d");
    }

    /// <summary>Gets the value of an attribute that only one element has.</summary>
    private static string Only(XElement root, string name)
    {
        return Assert.Single(root.Descendants().Select(element => Attribute(element, name)).OfType<string>());
    }

    private sealed class FailingStream(bool failWrite, bool failFlush) : MemoryStream
    {
        public override void Flush()
        {
            if (failFlush)
            {
                throw new IOException("The flush failed.");
            }

            base.Flush();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (failWrite)
            {
                throw new IOException("The disk is full.");
            }

            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (failWrite)
            {
                throw new IOException("The disk is full.");
            }

            base.Write(buffer);
        }
    }
}

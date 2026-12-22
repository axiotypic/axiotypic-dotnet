// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;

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
        page.DrawPicture(icon, Affine2D.Translation(5, 5));
        page.DrawPicture(icon, Affine2D.RotationDegrees(30).Then(Affine2D.Translation(40, 5)), new(0, 0, 10, 20));

        var bytes = Write(
            page.Build(),
            new() { Title = "Nuts & bolts <2>", Description = "A nut, then half of it turned." });

        Assert.Equal(expected.ReplaceLineEndings("\n"), Encoding.UTF8.GetString(bytes));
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
            var picture = Build(builder => builder.DrawPicture(child, Affine2D.RotationDegrees(degrees)));

            AssertSame(PageMark.Replay(picture), Read(picture));
        }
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
        var root = Parse(Write(Build(builder => builder.DrawPicture(child, Affine2D.Scaling(scale)))));

        Assert.Equal(expected, Only(root, "d"));
    }

    [Fact]
    public void DashesGetMoreDecimalsThanPositions()
    {
        // The pattern repeats, so an error in it adds up along the line.
        var pen = new Pen(Colors.Black, 1.0 / 3) { Dashes = [1.0 / 3, 2.0 / 3], DashPhase = 1.0 / 3 };
        var child = Build(builder => builder.DrawLine(new(0, 0), new(1, 0), pen));
        var root = Parse(Write(Build(builder => builder.DrawPicture(child, Affine2D.Scaling(200)))));

        Assert.Equal("0.333333", Only(root, "stroke-width"));
        Assert.Equal("0.333333333333 0.666666666667", Only(root, "stroke-dasharray"));
        Assert.Equal("0.333333333333", Only(root, "stroke-dashoffset"));
    }

    [Fact]
    public void AnUnusualScaleStillGivesAFewDecimals()
    {
        // Rounding can put the scale of a turn just above 1.
        Assert.Equal(3, SvgNumber.PositionDecimals(Math.BitIncrement(1.0)));
        Assert.Equal(4, SvgNumber.PositionDecimals(1.001));
        Assert.Equal(3 + 309, SvgNumber.PositionDecimals(double.PositiveInfinity));
        Assert.Equal(
            SvgNumber.MaximumLength,
            SvgNumber.Format(-double.MaxValue, SvgNumber.FactorDecimals(double.MaxValue)).Length
                + 1 + SvgNumber.FactorDecimals(double.MaxValue));
    }

    [Fact]
    public void DefinitionsAreNamedFromTheOutermostPictureInward()
    {
        Picture[] shared =
        [
            Build(builder => builder.DrawSymbols(Triangle(), [new(1, 1)], Colors.Red)),
            Build(builder => builder.DrawSymbols(Triangle(), [new(2, 2)], Colors.Red)),
        ];
        var once = Build(builder => builder.DrawPicture(shared[0], Affine2D.Identity, new(0, 0, 3, 3)));
        var root = Parse(Write(Build(builder =>
        {
            builder.DrawPicture(once, Affine2D.Identity);
            builder.DrawPicture(shared[1], Affine2D.Identity, new(0, 0, 4, 4));
            builder.DrawPicture(shared[0], Affine2D.Identity, new(0, 0, 4, 4));
            builder.DrawPicture(shared[1], Affine2D.Identity);
        })));

        // Nothing refers to the picture that is placed once, so it is written where it goes.
        Assert.Equal(
            [
                "defs",
                "g/use #picture1 url(#clip2)",
                "use #picture2 url(#clip1)",
                "use #picture1 url(#clip1)",
                "use #picture2 ",
            ],
            root.Elements().Select(Describe));
        Assert.Equal(["#symbol1", "#symbol2"], root.Element(Svg("defs"))!.Elements(Svg("g")).Select(Reference));

        static string Describe(XElement element)
        {
            return element.Name.LocalName switch
            {
                "g" => $"g/{Describe(Assert.Single(element.Elements()))}",
                "use" => $"use {Reference(element)} {Attribute(element, "clip-path")}",
                var name => name,
            };
        }

        static string Reference(XElement element)
        {
            var name = XName.Get("href", "http://www.w3.org/1999/xlink");
            return Assert.Single(element.DescendantsAndSelf().Attributes(name)).Value;
        }
    }

    [Fact]
    public void ATurnGetsNoExtraDecimals()
    {
        var child = Build(builder => builder.DrawLine(new(1.0 / 3, 0), new(9, 0), new(Colors.Black, 1)));
        for (var degrees = 0; degrees < 360; degrees++)
        {
            var root = Parse(Write(Build(builder => builder.DrawPicture(child, Affine2D.RotationDegrees(degrees)))));

            Assert.Equal("M0.333 0L9 0", Only(root, "d"));
        }
    }

    [Fact]
    public void ADefinitionServesItsMostEnlargedCopy()
    {
        var symbol = Triangle();
        var small = Build(builder => builder.DrawSymbols(symbol, [new(1.0 / 3, 0)], Colors.Red));
        var large = Build(builder => builder.DrawPicture(small, Affine2D.Scaling(50)));
        var picture = Build(builder =>
        {
            builder.DrawPicture(small, Affine2D.Identity);
            builder.DrawPicture(large, Affine2D.Scaling(1, 50));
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
            var turn = Affine2D.RotationDegrees(90 * quarter);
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
        var there = Affine2D.RotationDegrees(33).Then(Affine2D.RotationDegrees(-33));
        var child = Build(builder => builder.FillRectangle(new(0, 0, 1, 1), Colors.Red));
        var root = Parse(Write(Build(builder =>
        {
            builder.DrawPicture(child, there);
            builder.DrawPicture(child, there.Then(Affine2D.Translation(3, 4)));
        })));

        Assert.Equal(
            [null, "translate(3 4)"],
            root.Elements(Svg("use")).Select(element => Attribute(element, "transform")));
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
        var larger = Build(builder => builder.DrawPicture(child, Affine2D.Scaling(1e150)));
        var marks = Read(Build(builder =>
        {
            builder.DrawLine(new(-1e300, 0), new(1e300, 1), new(Colors.Black, 1));
            builder.DrawPicture(larger, Affine2D.Scaling(1e150));
        }));

        Assert.Equal(1e300, marks[0].Points[1].X);
        Assert.Equal(1, marks[1].Points[1].X, Tolerance);
        Assert.Equal(2, marks[1].Points[1].Y, Tolerance);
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
                builder.DrawPicture(half, Affine2D.Translation(1, 0));
            });
        }

        Assert.InRange(Write(picture).Length, 1, 20_000);
    }

    [Fact]
    public void PicturesNestedTooDeepAreRejectedBeforeAnythingIsWritten()
    {
        var picture = Build(builder => builder.FillRectangle(new(0, 0, 1, 1), Colors.Red));
        for (var i = 0; i < 200_000; i++)
        {
            var inner = picture;
            picture = Build(builder => builder.DrawPicture(inner, Affine2D.Identity));
        }

        using var stream = new MemoryStream();

        _ = Assert.Throws<InsufficientExecutionStackException>(() => SvgWriter.Write(picture, stream));
        Assert.Equal(0, stream.Length);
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
        Assert.Null(new SvgOptions { Title = "" }.Title);
    }

    [Fact]
    public void ACharacterThatXmlDoesNotAllowIsRejected()
    {
        string[] texts = ["\0", "a\u0001b", "\uD800", "\uFFFF"];
        Assert.All(texts, text =>
        {
            _ = Assert.Throws<ArgumentException>("value", () => new SvgOptions { Title = text });
            _ = Assert.Throws<ArgumentException>("value", () => new SvgOptions { Description = text });
        });
    }

    [Fact]
    public void MissingArgumentsAreRejected()
    {
        var picture = new PictureBuilder(s_page).Build();
        _ = Assert.Throws<ArgumentNullException>("picture", () => SvgWriter.Write(null!, Stream.Null));
        _ = Assert.Throws<ArgumentNullException>("stream", () => SvgWriter.Write(picture, null!));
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
            AssertClose(first.Points, second.Points);
            Assert.Equal(first.Clips.Length, second.Clips.Length);
            foreach (var (firstClip, secondClip) in first.Clips.Zip(second.Clips))
            {
                AssertClose(firstClip, secondClip);
            }

            Assert.Equal(first.Outline?.Color, second.Outline?.Color);
            if (first.Outline is { } pen && second.Outline is { } copy)
            {
                Assert.Equal(pen.Width, copy.Width, 0.0005001);
                Assert.Equal(pen.Cap, copy.Cap);
                Assert.Equal(pen.Join, copy.Join);
                Assert.Equal(pen.Join == LineJoin.Miter ? pen.MiterLimit : 4, copy.MiterLimit, 1e-9);
                Assert.Equal(pen.Dashes.Length, copy.Dashes.Length);
                Assert.All(pen.Dashes.Zip(copy.Dashes), pair => Assert.Equal(pair.First, pair.Second, 1e-9));
                Assert.Equal(pen.Dashes.IsEmpty ? 0 : pen.DashPhase, copy.DashPhase, 1e-9);
            }
        }
    }

    private static void AssertClose(PointD[] expected, PointD[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        foreach (var (first, second) in expected.Zip(actual))
        {
            // Far from the origin, a double cannot hold the difference exactly.
            var allowed = Tolerance + (1e-12 * (Math.Abs(first.X) + Math.Abs(first.Y)));
            Assert.True((first - second).Length <= allowed, $"{first} is written as {second}.");
        }
    }

    private static Picture RandomPicture(GeneratedNumbers numbers, List<Picture> made)
    {
        Path2D[] shapes = [RandomPath(), RandomPath()];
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
                    var transform = Affine2D.Scaling(scale, scale * numbers.Next(-2, -0.1))
                        .Then(Affine2D.RotationDegrees(Pick(3) == 0 ? 90 * Pick(4) : numbers.Next(-180, 180)))
                        .Then(Affine2D.Translation(numbers.Next(-500, 500), numbers.Next(-500, 500)));
                    var child = made[Pick(made.Count)];
                    if (Pick(2) == 0)
                    {
                        builder.DrawPicture(child, transform);
                    }
                    else
                    {
                        builder.DrawPicture(child, transform, RectD.FromCorners(RandomPoint(), RandomPoint()));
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
        var path = new PathBuilder();
        path.MoveTo(new(-1, -1));
        path.LineTo(new(1, -1));
        path.LineTo(new(0, 1));
        path.Close();
        return path.Build();
    }

    private static Picture Build(Action<PictureBuilder> draw)
    {
        var builder = new PictureBuilder(s_page);
        draw(builder);
        return builder.Build();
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

    private static List<PageMark> Read(Picture picture)
    {
        return SvgReader.Read(Parse(Write(picture)));
    }

    private static XName Svg(string name)
    {
        return XName.Get(name, "http://www.w3.org/2000/svg");
    }

    private static string? Attribute(XElement element, string name)
    {
        return element.Attribute(name)?.Value;
    }

    /// <summary>Gets the value of an attribute that only one element has.</summary>
    private static string Only(XElement root, string name)
    {
        return Assert.Single(root.Descendants().Select(element => Attribute(element, name)).OfType<string>());
    }
}

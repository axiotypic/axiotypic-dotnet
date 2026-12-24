// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Axiotypic.Drawing.Text;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Drawing.Tests;

/// <summary>Checks text in a picture against glyph positions and boxes from HarfBuzz 15.0.0.</summary>
/// <remarks>
/// The numbers in font units come from uharfbuzz 0.57.0, with the fonts in this repository. The script beside the
/// reference values of the Typography tests sets it up.
/// </remarks>
public class TextDrawingTests
{
    // What SvgWriter promises for any point on the page.
    private const double Tolerance = 0.002;

    private static readonly SizeD s_page = new(300, 44);

    private static readonly FontFace s_noto = LoadNoto();

    // The name of the report label, "Température" in DejaVu Sans, which has 2048 units per em.
    private static readonly Glyph[] s_name =
    [
        new(0, 0, -6, 1493, 1263, 1493),
        new(903, 0, 113, 1147, 1038, 1176),
        new(2163, 0, 186, 1147, 1635, 1147),
        new(4158, 0, 186, 1147, 1002, 1573),
        new(5458, 0, 113, 1638, 1038, 1667),
        new(6718, 0, 186, 1147, 656, 1147),
        new(7560, 0, 123, 1147, 946, 1176),
        new(8815, 0, 55, 1438, 699, 1438),
        new(9618, 0, 174, 1147, 938, 1176),
        new(10916, 0, 186, 1147, 656, 1147),
        new(11713, 0, 113, 1147, 1038, 1176),
    ];

    // Its value, "−12.5 °C". The space between the number and the unit has no box. The advance is 9381.
    private static readonly Glyph[] s_value =
    [
        new(0, 0, 217, 727, 1282, 170),
        new(1716, 0, 225, 1493, 889, 1493),
        new(3019, 0, 150, 1520, 948, 1520),
        new(4322, 0, 219, 254, 211, 254),
        new(4973, 0, 158, 1493, 966, 1522),
        new(6927, 0, 195, 1520, 634, 635),
        new(7951, 0, 115, 1520, 1204, 1549),
    ];

    [Fact]
    public void TheReportLabelHasEachGlyphInItsPlace()
    {
        // At size 16, one font unit is 1/128. The value ends at 288, so it starts at 288 - 9381 / 128.
        RectD[] expected =
        [
            .. s_name.Select(glyph => glyph.At(12, 26, 1 / 128.0)),
            .. s_value.Select(glyph => glyph.At(214.7109375, 26, 1 / 128.0)),
        ];
        var picture = ReportLabel(new TextStyle(DejaVuSans.Regular, 16));

        var written = SvgReader.Read(Parse(Write(picture)));

        // The page comes first and the rule comes last.
        AssertBoxes(expected, written[1..^1]);
        AssertBoxes(expected, PageMark.Replay(picture)[1..^1]);
        Assert.All(written[1..^1], mark => Assert.Equal((Colors.Black, null), (mark.Fill, mark.Outline)));
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1)]
    [InlineData(2)]
    public void TheReportLabelHasTheSamePixelsAsGlyphsPlacedByHand(double scale)
    {
        // Each glyph goes to its HarfBuzz position as a path of its own, with no text bridge and no nested picture.
        const string Name = "Température", Value = "−12.5°C";
        var hand = Build(builder =>
        {
            builder.FillRectangle(new(0, 0, 300, 44), Colors.White);
            Place(builder, Name, s_name, 12);
            Place(builder, Value, s_value, 214.7109375);
            builder.DrawLine(new(12, 36), new(288, 36), new(Colors.Gray, 1));
        });
        var picture = ReportLabel(new TextStyle(DejaVuSans.Regular, 16));

        // Draw what the file says too, so that both readers of the picture are compared with the same pixels.
        var file = Build(builder =>
        {
            foreach (var mark in SvgReader.Read(Parse(Write(picture))))
            {
                var path = new Path2D(mark.Commands, mark.Points, mark.Rule);
                if (mark.Fill is { } fill)
                {
                    builder.FillPath(path, fill);
                }

                if (mark.Outline is { } pen)
                {
                    builder.DrawPath(path, pen);
                }
            }
        });

        var expected = PixelImage.Render(hand, scale);
        AssertSamePixels(expected, PixelImage.Render(picture, scale));
        AssertSamePixels(expected, PixelImage.Render(file, scale));

        static void Place(PictureBuilder builder, string text, Glyph[] glyphs, double x)
        {
            Assert.Equal(text.Length, glyphs.Length);
            foreach (var (letter, glyph) in text.Zip(glyphs))
            {
                var line = TextLayout.SingleLine($"{letter}", new TextStyle(DejaVuSans.Regular, 16));
                var outline = DejaVuSans.Regular.GetOutline(line.Runs[0].Glyphs[0].GlyphId);
                var path = new PathBuilder();
                foreach (var step in outline.Segments)
                {
                    var end = At(step.X, step.Y);
                    switch (step.Kind)
                    {
                        case OutlineSegmentKind.Move:
                            path.MoveTo(end);
                            break;
                        case OutlineSegmentKind.Line:
                            path.LineTo(end);
                            break;
                        case OutlineSegmentKind.Quadratic:
                            path.QuadraticTo(At(step.Control1X, step.Control1Y), end);
                            break;
                        default:
                            Assert.Equal(OutlineSegmentKind.Close, step.Kind);
                            path.Close();
                            break;
                    }
                }

                builder.FillPath(path.Build(), Colors.Black);

                PointD At(double u, double v)
                {
                    return new(x + ((glyph.X + u) / 128), 26 - (v / 128));
                }
            }
        }
    }

    [Fact]
    public void EachGlyphOfTheReportLabelIsDefinedOnce()
    {
        var root = Parse(Write(ReportLabel(new TextStyle(DejaVuSans.Regular, 16))));

        // T, e, m, p, é, r, a, t and u, then −, 1, 2, a point, 5, ° and C. The letters e and r come twice.
        Assert.Equal(16, Definitions(root).Length);
        Assert.Equal(18, root.Descendants(Svg("use")).Count());
    }

    [Fact]
    public void AGlyphIsDefinedOnceForAllSizesCallsAndPictures()
    {
        var small = Line("noon", DejaVuSans.Regular, 10);
        var large = Line("on", DejaVuSans.Regular, 24.5);
        var child = Build(builder => builder.DrawText(large, new(0, 20), Colors.Red));
        var root = Parse(Write(Build(builder =>
        {
            builder.DrawText(small, new(10, 20), Colors.Black);
            builder.DrawText(small, new(10, 40), Colors.Blue);
            builder.DrawText(large, new(60, 40), Colors.Black);
            builder.DrawPicture(child, Affine2D.Translation(200, 0));
            builder.DrawPicture(child, Affine2D.Translation(240, 0));
        })));

        Assert.Equal(2, Definitions(root).Length);

        // Each call draws its own copies: 4 in each small line, 2 in each large one.
        Assert.Equal(4 + 4 + 2 + 2 + 2, SvgReader.Read(root).Count);
    }

    [Fact]
    public void ThreadsShareTheShapesOfAFont()
    {
        var face = LoadNoto();
        var pictures = new Picture[16];

        _ = Parallel.For(0, pictures.Length, i =>
            pictures[i] = Build(builder => builder.DrawText(Line("abcdefgh", face, 10 + i), new(0, 20), Colors.Black)));
        var root = Parse(Write(Build(builder =>
        {
            foreach (var picture in pictures)
            {
                builder.DrawPicture(picture, Affine2D.Identity);
            }
        })));

        Assert.Equal(8, Definitions(root).Length);
    }

    [Fact]
    public void ClosingTheFontStreamChangesNothing()
    {
        var expected = Write(ReportLabel(new TextStyle(DejaVuSans.Regular, 16)));
        var bytes = File.ReadAllBytes(FontPath("DejaVuSans.ttf"));
        FontFace face;
        using (var stream = new MemoryStream(bytes))
        {
            face = FontFace.Load(stream);
        }

        // Nothing can read the font again: the stream is closed and its bytes are gone.
        Array.Clear(bytes);

        Assert.Equal(expected, Write(ReportLabel(new TextStyle(face, 16))));
    }

    [Fact]
    public void APictureDoesNotKeepItsFont()
    {
        var (picture, font) = Draw();

        for (var i = 0; i < 20 && font.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(font.IsAlive);
        Assert.Equal(6, SvgReader.Read(Parse(Write(picture))).Count);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (Picture Picture, WeakReference Font) Draw()
        {
            var face = LoadNoto();
            return (Build(builder => builder.DrawText(Line("Report", face, 16), new(10, 20), Colors.Black)), new(face));
        }
    }

    [Fact]
    public void FontsKeepTheirOwnShapesAndScales()
    {
        // Glyph 82 is the letter o in both fonts. Noto Sans has 1000 units per em. "ffi" is one glyph in each.
        Glyph[] dejaVu =
            [new(0, 0, 113, 1147, 1028, 1176), new(1253, 0, 47, 1556, 1741, 1556), new(3233, 0, 113, 1147, 886, 1176), new(4359, 0, 113, 1147, 1038, 1176)];
        Glyph[] noto =
            [new(0, 0, 55, 546, 496, 556), new(605, 0, 15, 765, 854, 765), new(1551, 0, 55, 546, 392, 556), new(2031, 0, 55, 546, 458, 556)];

        var root = Parse(Write(Build(builder =>
        {
            builder.DrawText(Line("office", DejaVuSans.Regular, 20.48), new(5, 30), Colors.Black);
            builder.DrawText(Line("office", s_noto, 20), new(100, 30), Colors.Black);
        })));

        AssertBoxes(
            [.. dejaVu.Select(glyph => glyph.At(5, 30, 0.01)), .. noto.Select(glyph => glyph.At(100, 30, 0.02))],
            SvgReader.Read(root));
        Assert.Equal(8, Definitions(root).Length);
    }

    [Fact]
    public void AnAccentIsMovedByItsOffset()
    {
        // The second accent of x with a circumflex and an acute goes 229 units up, and 535 to the right of the pen.
        Glyph[] expected = [new(0, 0, 18, 536, 493, 536), new(261, 0, -167, 766, 338, 160), new(535, 229, -325, 766, 201, 160)];

        var marks = Read(builder => builder.DrawText(Line("x\u0302\u0301", s_noto, 40), new(20, 40), Colors.Black));

        AssertBoxes(expected.Select(glyph => glyph.At(20, 40, 0.04)), marks);
    }

    [Fact]
    public void AReplacementBoxIsDrawn()
    {
        // A tab has no glyph. Glyph 0 is the box, 1229 units wide, and A is 1401.
        var style = new TextStyle(DejaVuSans.Regular, 20.48) { UnsupportedText = UnsupportedText.Replace };
        Glyph[] expected = [new(0, 0, 16, 1493, 1368, 1493), new(1401, 0, 102, 1444, 1024, 1806), new(2630, 0, 16, 1493, 1368, 1493)];

        var marks = Read(builder => builder.DrawText(TextLayout.SingleLine("A\tA", style), new(5, 30), Colors.Black));

        AssertBoxes(expected.Select(glyph => glyph.At(5, 30, 0.01)), marks);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("   ")]
    public void ATextWithNoInkRecordsNothing(string text)
    {
        var line = Line(text, DejaVuSans.Regular, 16);

        var picture = Build(builder => builder.DrawText(line, new(12, 26), Colors.Black));

        Assert.Empty(picture.Commands);
        Assert.Null(picture.InkBounds);
    }

    [Fact]
    public void ATransparentTextRecordsNothing()
    {
        var picture = Build(builder =>
            builder.DrawText(Line("Report", DejaVuSans.Regular, 16), new(12, 26), Colors.Transparent));

        Assert.Empty(picture.Commands);
    }

    [Fact]
    public void ATextKeepsItsColorAndItsPlaceInThePaintOrder()
    {
        var color = new Rgba32(200, 30, 60, 128);

        var marks = Read(builder =>
        {
            builder.FillRectangle(new(0, 0, 50, 40), Colors.Yellow);
            builder.DrawText(Line("ab", DejaVuSans.Regular, 16), new(12, 26), color);
            builder.FillRectangle(new(0, 0, 20, 40), Colors.Blue);
        });

        Assert.Equal([Colors.Yellow, color, color, Colors.Blue], marks.Select(mark => mark.Fill!.Value));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ATextCanBeTurnedAndScaled(double scale)
    {
        // An axis title that reads upward. In font units, the box of A runs from 16 to 1384 across and 0 to 1493 up. At
        // size 20.48 a unit is 0.01. A quarter turn to the left sends (x, y) to (y, -x).
        var label = Build(builder => builder.DrawText(Line("A", DejaVuSans.Regular, 20.48), new(0, 0), Colors.Black));
        var place = Affine2D.Scaling(scale).Then(Affine2D.RotationDegrees(-90)).Then(Affine2D.Translation(60, 50));

        var marks = Read(builder => builder.DrawPicture(label, place));

        AssertBoxes(
            [RectD.FromCorners(new(60 - (14.93 * scale), 50 - (13.84 * scale)), new(60, 50 - (0.16 * scale)))],
            marks);
    }

    [Fact]
    public void TheInkOfAPictureHoldsTheInkOfItsText()
    {
        // V in "AV" is moved to the left by 40 units. In Noto Sans, the ink runs from 0 to 1199 and up to 717.
        var line = Line("AV", s_noto, 50);
        var baseline = new PointD(10, 40);

        var ink = Build(builder => builder.DrawText(line, baseline, Colors.Black)).InkBounds!.Value;

        AssertBox(new(10, 40 - 35.85, 59.95, 35.85), ink, 1e-9);
        AssertBox(ink, line.InkBounds!.Value.ToRectD(baseline), 1e-9);
    }

    [Fact]
    public void BoundsAreMovedToTheBaseline()
    {
        // The example in docs/typography.md, under "Coordinates and metrics".
        Assert.Equal(new RectD(39, 46, 12, 18), new TextBounds(-1, -14, 11, 4).ToRectD(new(40, 60)));
    }

    [Fact]
    public void BoundsThatDoNotFitAreRejected()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new TextBounds(double.NaN, 0, 1, 1).ToRectD(default));
        _ = Assert.Throws<OverflowException>(() => new TextBounds(0, 0, 1e308, 1).ToRectD(new(1e308, 0)));
    }

    [Theory]
    [InlineData(1e-160)]
    [InlineData(1e160)]
    public void ASizeTooExtremeToDrawIsRejected(double size)
    {
        var line = Line("A", DejaVuSans.Regular, size);
        var builder = new PictureBuilder(s_page);

        _ = Assert.Throws<ArgumentException>("line", () => builder.DrawText(line, new(0, 0), Colors.Black));
        Assert.Empty(builder.Build().Commands);
    }

    [Fact]
    public void ACallThatFailsRecordsNothing()
    {
        // The baseline is near the largest double, and the text is as large.
        var line = Line("A", DejaVuSans.Regular, 1e150);
        var builder = new PictureBuilder(s_page);
        builder.FillRectangle(new(-1.7e308, 0, 1e300, 1), Colors.Black);

        _ = Assert.Throws<OverflowException>(() => builder.DrawText(line, new(1.7e308, 0), Colors.Black));
        _ = Assert.Single(builder.Build().Commands);
    }

    [Fact]
    public void MissingArgumentsAreRejected()
    {
        var line = Line("A", DejaVuSans.Regular, 16);

        _ = Assert.Throws<ArgumentNullException>(
            "picture", () => TextDrawing.DrawText(null!, line, default, Colors.Black));
        _ = Assert.Throws<ArgumentNullException>(
            "line", () => new PictureBuilder(s_page).DrawText(null!, default, Colors.Black));
    }

    [Fact]
    public void TheFileDoesNotDependOnTheRunOrTheCulture()
    {
        var expected = Write(ReportLabel(new TextStyle(DejaVuSans.Regular, 15.3)));
        var culture = CultureInfo.CurrentCulture;
        try
        {
            var changed = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            changed.NumberFormat.NumberDecimalSeparator = ",";
            changed.NumberFormat.NegativeSign = "minus";
            CultureInfo.CurrentCulture = changed;

            Assert.Equal("minus0,5", $"{-0.5}");
            Assert.Equal(expected, Write(ReportLabel(new TextStyle(DejaVuSans.Regular, 15.3))));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>The label in docs/drawing.md.</summary>
    private static Picture ReportLabel(TextStyle style)
    {
        var left = TextLayout.SingleLine("Température", style);
        var right = TextLayout.SingleLine("−12.5 °C", style);
        return Build(builder =>
        {
            builder.FillRectangle(new(0, 0, 300, 44), Colors.White);
            builder.DrawText(left, new(12, 26), Colors.Black);
            builder.DrawText(right, new(288 - right.Advance, 26), Colors.Black);
            builder.DrawLine(new(12, 36), new(288, 36), new(Colors.Gray, 1));
        });
    }

    private static void AssertBoxes(IEnumerable<RectD> expected, List<PageMark> marks)
    {
        // A picture draws all copies of a glyph together, so put both lists in one order.
        var boxes = marks.Select(mark => new Path2D(mark.Commands, mark.Points, mark.Rule).Bounds!.Value);
        var pairs = Sort(expected).Zip(Sort(boxes)).ToArray();

        Assert.Equal(expected.Count(), marks.Count);
        Assert.All(pairs, pair => AssertBox(pair.First, pair.Second, Tolerance));

        static IEnumerable<RectD> Sort(IEnumerable<RectD> boxes)
        {
            return boxes.OrderBy(box => Math.Round(box.X, 1)).ThenBy(box => box.Y);
        }
    }

    private static void AssertBox(RectD expected, RectD actual, double tolerance)
    {
        Assert.Equal(expected.X, actual.X, tolerance);
        Assert.Equal(expected.Y, actual.Y, tolerance);
        Assert.Equal(expected.Right, actual.Right, tolerance);
        Assert.Equal(expected.Bottom, actual.Bottom, tolerance);
    }

    private static void AssertSamePixels(PixelImage expected, PixelImage actual)
    {
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        var painted = 0;
        for (var y = 0; y < expected.Height; y++)
        {
            for (var x = 0; x < expected.Width; x++)
            {
                // Rounding can put an edge on the other side of one column or row of the points in a pixel. A glyph has
                // at most a few edges in one pixel.
                var difference = Vector4.Abs(expected[x, y] - actual[x, y]);
                Assert.True(
                    Math.Max(difference.X, difference.W) <= 2.0 / PixelImage.PointsAcross,
                    $"{actual[x, y]} and not {expected[x, y]} at {x}, {y}.");
                painted += expected[x, y] == Vector4.One ? 0 : 1;
            }
        }

        Assert.True(painted > 500, $"Only {painted}.");
    }

    private static TextLine Line(string text, FontFace face, double size)
    {
        return TextLayout.SingleLine(text, new TextStyle(face, size));
    }

    private static FontFace LoadNoto()
    {
        using var stream = File.OpenRead(FontPath("NotoSans-Regular.ttf"));
        return FontFace.Load(stream);
    }

    private static string FontPath(string name)
    {
        return Path.Combine(AppContext.BaseDirectory, "Fonts", name);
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
        SvgWriter.Write(picture, stream, options ?? new());
        return stream.ToArray();
    }

    private static XElement Parse(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return XDocument.Load(stream).Root!;
    }

    private static List<PageMark> Read(Action<PictureBuilder> draw)
    {
        return SvgReader.Read(Parse(Write(Build(draw))));
    }

    private static XElement[] Definitions(XElement root)
    {
        return [.. root.Element(Svg("defs"))!.Elements(Svg("path"))];
    }

    private static XName Svg(string name)
    {
        return XName.Get(name, "http://www.w3.org/2000/svg");
    }

    /// <summary>A glyph and its box in font units, with y pointing up, as HarfBuzz gives them.</summary>
    /// <param name="X">The pen position and the offset together.</param>
    /// <param name="Y">The offset above the baseline.</param>
    /// <param name="Left">The left edge of the box from the origin of the glyph.</param>
    /// <param name="Top">The top edge.</param>
    /// <param name="Width">The width of the box.</param>
    /// <param name="Height">The height of the box.</param>
    private sealed record Glyph(int X, int Y, int Left, int Top, int Width, int Height)
    {
        internal RectD At(double x, double y, double scale)
        {
            return new(x + (scale * (X + Left)), y - (scale * (Y + Top)), scale * Width, scale * Height);
        }
    }
}

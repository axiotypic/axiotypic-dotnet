// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;
using Axiotypic.Drawing.Raster;
using Axiotypic.Drawing.Text;
using Axiotypic.Testing;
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
    // The writer's target for coordinate rounding on the page.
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
        using var bitmap = Rasterizer.Render(picture, scale, cancellationToken: TestContext.Current.CancellationToken);
        RasterizerTests.AssertMatches(expected, bitmap, 2.0 / PixelImage.PointsAcross);
        PngWriterTests.AssertPictureMatches(picture, scale, bitmap);

        static void Place(PictureBuilder builder, string text, Glyph[] glyphs, double x)
        {
            Assert.Equal(text.Length, glyphs.Length);
            foreach (var (letter, glyph) in text.Zip(glyphs))
            {
                var line = TextLayout.SingleLine($"{letter}", new TextStyle(DejaVuSans.Regular, 16), TestContext.Current.CancellationToken);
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

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AClipTurnsWithTheGlyphAtBothScales(int scale)
    {
        // The report label's minus sign is a rectangle. At size 32 there are 64 font units per page unit.
        // Put its right and top edges on quarter units so the sampler can measure their coverage exactly.
        var minus = Line("−", DejaVuSans.Regular, 32);
        var origin = new PointD(2 + (5.0 / 64), 16 + (7.0 / 64));
        var label = Build(builder => builder.DrawText(minus, origin, Colors.Black));
        var turn = Affine2D.CreateRotationDegrees(90).Then(Affine2D.CreateTranslation(12, 2));
        var page = new PictureBuilder(new SizeD(12, 32));
        page.DrawPicture(label, turn, new(10.25, 3, 17.75, 3.5));
        var picture = page.Build();

        // The turn sends (x, y) to (12 - y, 2 + x). Check the unclipped glyph and its clip separately in SVG.
        var mark = Assert.Single(SvgReader.Read(Parse(Write(picture))));
        var path = new Path2D(mark.Commands, mark.Points, mark.Rule);
        var box = s_value[0].At(origin.X, origin.Y, 1.0 / 64);
        AssertBox(new(12 - box.Bottom, 2 + box.X, box.Height, box.Width), path.Bounds!.Value, Tolerance);
        Assert.Equal<PointD>([new(9, 12.25), new(9, 30), new(5.5, 30), new(5.5, 12.25)], Assert.Single(mark.Clips));

        // Two visible edges come from the glyph and two from the clip. Integrate their intersection by hand.
        var image = PixelImage.Render(picture, scale);
        using var bitmap = Rasterizer.Render(picture, scale, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal((12 * scale, 32 * scale), (image.Width, image.Height));
        PngWriterTests.AssertPictureMatches(picture, scale, bitmap);
        for (var y = 0; y < image.Height; y++)
        {
            var height = Overlap(y, 12.25 * scale, 27.5 * scale);
            for (var x = 0; x < image.Width; x++)
            {
                var width = Overlap(x, 5.5 * scale, 7.25 * scale);
                Assert.Equal(new Vector4(0, 0, 0, (float)(width * height)), image[x, y]);
                Assert.Equal((byte)Math.Round(width * height * 255), bitmap.GetRowSpan(y)[(4 * x) + 3]);
            }
        }

        static double Overlap(int pixel, double start, double end)
        {
            return Math.Max(0, Math.Min(pixel + 1, end) - Math.Max(pixel, start));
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
            builder.DrawPicture(child, Affine2D.CreateTranslation(200, 0));
            builder.DrawPicture(child, Affine2D.CreateTranslation(240, 0));
        })));

        Assert.Equal(2, Definitions(root).Length);

        // Each call draws its own copies: 4 in each small line, 2 in each large one.
        Assert.Equal(4 + 4 + 2 + 2 + 2, SvgReader.Read(root).Count);
    }

    [Fact]
    public async Task ThreadsShareTheShapesOfAFont()
    {
        // The threads start each round together, with a font whose shapes nobody has asked for yet. One round can pass by
        // luck if the threads happen to take turns.
        const string Letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const int Rounds = 40;
        var lines = new TextLine[Rounds];
        for (var round = 0; round < Rounds; round++)
        {
            lines[round] = Line(Letters, LoadNoto(), 10);
        }

        const int Workers = 4;
        using var start = new Barrier(Workers);
        var token = TestContext.Current.CancellationToken;
        var pictures = await Task.WhenAll(Enumerable.Range(0, Workers).Select(_ => Task.Factory.StartNew(
            () =>
            {
                var own = new Picture[Rounds];
                for (var round = 0; round < Rounds; round++)
                {
                    // Bound the wait in case another worker fails.
                    Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(30), token));
                    own[round] = Build(builder => builder.DrawText(lines[round], new(0, 20), Colors.Black));
                }

                return own;
            }, token, TaskCreationOptions.LongRunning, TaskScheduler.Default)));

        for (var round = 0; round < Rounds; round++)
        {
            var root = Parse(Write(Build(builder =>
            {
                foreach (var own in pictures)
                {
                    builder.DrawPicture(own[round], Affine2D.Identity);
                }
            })));

            Assert.Equal(Letters.Length, Definitions(root).Length);
        }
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
    public void AFallbackGlyphUsesItsOwnScaleBetweenTwoRunsOfTheFirstFont()
    {
        var style = new TextStyle(s_noto, 16) { FallbackFaces = [DejaVuSans.Regular] };
        var line = TextLayout.SingleLine("o−o", style, TestContext.Current.CancellationToken);
        var root = Parse(Write(Build(builder => builder.DrawText(line, new(5, 30), Colors.Black))));

        // Noto Sans advances 605 of its 1000 units for o. DejaVu Sans advances 1716 of its 2048 units for −.
        var letter = new Glyph(0, 0, 55, 546, 496, 556);
        const double MinusX = 5 + (605 * 0.016);
        AssertBoxes(
            [letter.At(5, 30, 0.016), s_value[0].At(MinusX, 30, 1.0 / 128), letter.At(MinusX + (1716.0 / 128), 30, 0.016)],
            SvgReader.Read(root));
        Assert.Equal(2, Definitions(root).Length);
    }

    [Fact]
    public void ASoftHyphenKeepsItsPlaceInTheTitleWithoutPaintingAGlyph()
    {
        var line = Line("A\u00adV", s_noto, 20);
        var root = Parse(Write(Build(builder => builder.DrawText(line, new(5, 30), Colors.Black))));

        // The hidden slot leaves the kerning of AV intact.
        Glyph[] expected = [new(0, 0, 0, 717, 638, 717), new(599, 0, 0, 714, 600, 714)];
        AssertBoxes(expected.Select(glyph => glyph.At(5, 30, 0.02)), SvgReader.Read(root));
        Assert.Equal(["A\u00adV"], Titles(root));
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

        var marks = Read(builder => builder.DrawText(TextLayout.SingleLine("A\tA", style, TestContext.Current.CancellationToken), new(5, 30), Colors.Black));

        AssertBoxes(expected.Select(glyph => glyph.At(5, 30, 0.01)), marks);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("   ")]
    [InlineData("\u00ad")]
    [InlineData("\u200b\u200c\u200d")]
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
    public void DrawingInvisibleTextAllocatesNothing()
    {
        var builder = new PictureBuilder(s_page);
        var spaces = Line("   ", DejaVuSans.Regular, 16);
        var label = Line("Report", DejaVuSans.Regular, 16);
        builder.DrawText(spaces, default, Colors.Black);
        builder.DrawText(label, default, Colors.Transparent);

        var before = AllocationCounter.Start();
        builder.DrawText(spaces, default, Colors.Black);
        builder.DrawText(label, default, Colors.Transparent);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Empty(builder.Build().Commands);
    }

    [Fact]
    public void SpacesBetweenVisibleGlyphsNeedNoStorageForPositions()
    {
        const int Spaces = 4096;
        var line = Line("−" + new string(' ', Spaces) + "−", DejaVuSans.Regular, 16);
        var builder = new PictureBuilder(s_page);
        new PictureBuilder(s_page).DrawText(line, default, Colors.Black);

        var before = AllocationCounter.Start();
        builder.DrawText(line, new(0, 20), Colors.Black);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // One PointD per space alone would take 65,536 bytes. A space advances 651 font units.
        Assert.InRange(allocated, 1, 15_000);
        var second = (1716 + (Spaces * 651)) / 128.0;
        var picture = builder.Build();
        AssertBoxes([s_value[0].At(0, 20, 1.0 / 128), s_value[0].At(second, 20, 1.0 / 128)], PageMark.Replay(picture));
        Assert.Equal([line.Text], Titles(Parse(Write(picture))));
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
        var place = Affine2D.CreateScale(scale)
            .Then(Affine2D.CreateRotationDegrees(-90))
            .Then(Affine2D.CreateTranslation(60, 50));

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
    public void ALineKeepsItsInkWhenTheBaselineIsFarAway()
    {
        // At this distance the next double in either direction lies more than one unit away.
        const double Distance = 1e20;
        var baseline = new PointD(Distance, -Distance);
        var expected = RectD.FromCorners(
            new(Math.BitDecrement(Distance), Math.BitDecrement(-Distance)),
            new(Math.BitIncrement(Distance), Math.BitIncrement(-Distance)));

        Assert.Equal(expected, new TextBounds(-1, -1, 1, 1).ToRectD(baseline));
        Assert.Equal(expected, new TextBounds(1, 1, -1, -1).ToRectD(baseline));
    }

    [Theory]
    [InlineData(double.NaN, 0, 1, 1)]
    [InlineData(0, double.NegativeInfinity, 1, 1)]
    [InlineData(0, 0, double.PositiveInfinity, 1)]
    [InlineData(0, 0, 1, double.NaN)]
    public void ANonfiniteEdgeIdentifiesTheBounds(double left, double top, double right, double bottom)
    {
        var bounds = new TextBounds(left, top, right, bottom);

        _ = Assert.Throws<ArgumentOutOfRangeException>("bounds", () => bounds.ToRectD(default));
    }

    [Fact]
    public void BoundsThatDoNotFitAreRejected()
    {
        _ = Assert.Throws<OverflowException>(() => new TextBounds(0, 0, 1e308, 1).ToRectD(new(1e308, 0)));
        _ = Assert.Throws<OverflowException>(() => new TextBounds(0, 0, 1, 1).ToRectD(new(double.MaxValue, 0)));
    }

    [Theory]
    [InlineData(1e-160)]
    [InlineData(1e160)]
    public void ASizeTooExtremeToDrawIsRejected(double size)
    {
        var line = Line("A", DejaVuSans.Regular, size);
        var space = Line(" ", DejaVuSans.Regular, size);
        var builder = new PictureBuilder(s_page);

        _ = Assert.Throws<ArgumentException>("line", () => builder.DrawText(line, new(0, 0), Colors.Black));
        _ = Assert.Throws<ArgumentException>("line", () => builder.DrawText(line, default, Colors.Transparent));
        _ = Assert.Throws<ArgumentException>("line", () => builder.DrawText(space, default, Colors.Black));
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
    public void ATextIsWrittenLikeThis()
    {
        // This also checks that the bytes are the same on every platform that runs the tests. In DejaVu Sans, a minus
        // sign is a rectangle, and its advance is 1716.
        const string expected = """
            <?xml version="1.0" encoding="utf-8"?>
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="300" height="44" viewBox="0 0 300 44">
              <desc>−−</desc>
              <defs>
                <path id="symbol1" d="M217 -727L1499 -727L1499 -557L217 -557Z" />
              </defs>
              <g transform="translate(12 26)">
                <title>−−</title>
                <g transform="matrix(0.0078125 0 0 0.0078125 0 0)">
                  <g fill="#000000">
                    <use xlink:href="#symbol1" x="0" y="0" />
                    <use xlink:href="#symbol1" x="1716" y="0" />
                  </g>
                </g>
              </g>
            </svg>

            """;

        var bytes = Write(Build(builder => builder.DrawText(Line("−−", DejaVuSans.Regular, 16), new(12, 26), Colors.Black)));

        Assert.Equal(expected.ReplaceLineEndings("\n"), Encoding.UTF8.GetString(bytes));
    }

    [Theory]
    [InlineData("a < b && \"c\" > 'd' ]]>", "a < b && \"c\" > 'd' ]]>")]
    [InlineData("  two  spaces  ", "  two  spaces  ")]
    [InlineData("tab\there", "tab\there")]
    [InlineData("chart 📈", "chart 📈")]
    [InlineData("bell\a and null\0", "bell\uFFFD and null\uFFFD")]
    [InlineData("not a character \uFFFE", "not a character \uFFFD")]
    public void TheOriginalTextIsInTheFile(string text, string expected)
    {
        AssertText(text, expected);
    }

    [Fact]
    public void HalfOfASurrogatePairIsReplacedInTheFile()
    {
        // These are not in InlineData, because the test runner stores its data as UTF-8.
        AssertText("high \uD83D, low \uDCC8", "high \uFFFD, low \uFFFD");
        AssertText("\uD83D\uD83D\uDCC8", "\uFFFD📈");
        AssertText("\uDCC8\uD83D", "\uFFFD\uFFFD");
    }

    [Fact]
    public void TheDescriptionListsEachTextOnceInPaintOrder()
    {
        var child = Build(builder =>
        {
            Draw(builder, "second");
            Draw(builder, "first");
            Draw(builder, "third");
        });
        var picture = Build(builder =>
        {
            Draw(builder, "first");
            builder.DrawPicture(child, Affine2D.CreateRotationDegrees(90).Then(Affine2D.CreateTranslation(200, 0)));
            Draw(builder, "fourth");
            builder.DrawPicture(child, Affine2D.Identity);
            Draw(builder, "first");
        });

        var plain = Parse(Write(picture));
        var described = Parse(Write(picture, new() { Title = "Labels", Description = "Some labels." }));

        Assert.Equal("first\nsecond\nthird\nfourth", plain.Element(Svg("desc"))!.Value);
        Assert.Equal("Some labels.\nfirst\nsecond\nthird\nfourth", described.Element(Svg("desc"))!.Value);

        // The child is defined once, before the marks of the page. Every label keeps its own title.
        Assert.Equal(["second", "first", "third", "first", "fourth", "first"], Titles(plain));

        static void Draw(PictureBuilder builder, string text)
        {
            builder.DrawText(Line(text, DejaVuSans.Regular, 10), new(10, 20), Colors.Black);
        }
    }

    [Fact]
    public void TextsThatLookTheSameInTheFileAreDescribedOnce()
    {
        var picture = Build(builder =>
        {
            builder.DrawText(Line("a\u0001", DejaVuSans.Regular, 10, UnsupportedText.Replace), new(10, 20), Colors.Black);
            builder.DrawText(Line("a\u0002", DejaVuSans.Regular, 10, UnsupportedText.Replace), new(10, 40), Colors.Black);
        });

        Assert.Equal("a\uFFFD", Parse(Write(picture)).Element(Svg("desc"))!.Value);
    }

    [Fact]
    public void ALabelInTwoVersionsOfAPageKeepsItsTitleOnEachCopy()
    {
        // Both pages hold the same label, so the file defines its outlines once and refers to them.
        var page = new PictureBuilder(s_page);
        page.DrawText(Line("first", DejaVuSans.Regular, 10), new(10, 20), Colors.Black);
        var before = page.Build();
        page.DrawText(Line("second", DejaVuSans.Regular, 10), new(10, 40), Colors.Black);
        var after = page.Build();

        var root = Parse(Write(Build(builder =>
        {
            builder.DrawPicture(before, Affine2D.Identity);
            builder.DrawPicture(after, Affine2D.CreateTranslation(100, 0));
        })));

        Assert.Equal(["first", "first", "second"], root.Descendants(Svg("title")).Select(title => title.Value));
    }

    [Fact]
    public void TheDefinitionOfARepeatedTextIsHiddenFromScreenReaders()
    {
        var label = Build(builder => builder.DrawText(Line("a", DejaVuSans.Regular, 10), new(0, 0), Colors.Black));
        var shape = Build(builder => builder.FillRectangle(new(0, 0, 5, 5), Colors.Red));

        Assert.Equal("true", HiddenOf(Twice(label)));
        Assert.Null(HiddenOf(label));
        Assert.Null(HiddenOf(Twice(shape)));

        static Picture Twice(Picture picture)
        {
            return Build(builder =>
            {
                builder.DrawPicture(picture, Affine2D.CreateTranslation(10, 20));
                builder.DrawPicture(picture, Affine2D.CreateTranslation(10, 40));
            });
        }

        static string? HiddenOf(Picture picture)
        {
            return Parse(Write(picture)).Element(Svg("defs"))!.Attribute("aria-hidden")?.Value;
        }
    }

    [Fact]
    public void ABaselineCanLieBetweenWholeUnits()
    {
        // The box of A in DejaVu Sans, at 0.01 units for each font unit.
        var marks = Read(builder =>
            builder.DrawText(Line("A", DejaVuSans.Regular, 20.48), new(5.25, 30.375), Colors.Black));

        AssertBoxes([new Glyph(0, 0, 16, 1493, 1368, 1493).At(5.25, 30.375, 0.01)], marks);
    }

    [Fact]
    public void ADoubledPictureIsSearchedForTextOnce()
    {
        // Searching every copy would take 2 to the power 60 steps.
        var picture = Build(builder => builder.DrawText(Line("a", DejaVuSans.Regular, 10), new(10, 20), Colors.Black));
        for (var i = 1; i <= 60; i++)
        {
            var half = picture;
            picture = Build(builder =>
            {
                builder.DrawPicture(half, Affine2D.Identity);
                builder.DrawPicture(half, Affine2D.CreateTranslation(1, 0));
            });
            if (i == 3)
            {
                Assert.Equal(["a"], SvgPlan.TextsOf(picture));
            }
        }

        Assert.Equal("a", Parse(Write(picture)).Element(Svg("desc"))!.Value);
    }

    [Fact]
    public void AHiddenTextIsRecordedIfItsPictureIs()
    {
        var child = Build(builder =>
        {
            builder.FillRectangle(new(0, 0, 5, 5), Colors.Red);
            builder.DrawText(Line("hidden", DejaVuSans.Regular, 10), new(100, 30), Colors.Black);
        });

        var half = Parse(Write(Build(builder => builder.DrawPicture(child, Affine2D.Identity, new(0, 0, 10, 10)))));
        var none = Parse(Write(Build(builder => builder.DrawPicture(child, Affine2D.Identity, new(0, -20, 10, 10)))));

        Assert.Equal(["hidden"], Titles(half));
        Assert.Empty(Titles(none));
        Assert.Null(none.Element(Svg("desc")));
    }

    [Fact]
    public void ATextAtTheOriginStillHasAGroupForItsTitle()
    {
        var root = Parse(Write(Build(builder =>
            builder.DrawText(Line("a", DejaVuSans.Regular, 16), new(0, 0), Colors.Black))));

        Assert.Equal(["a"], Titles(root));
        Assert.Null(root.Element(Svg("title")));
    }

    [Fact]
    public void ManyLabelsMakeAFileInProportion()
    {
        var root = Parse(Write(Numbered(10_000), out var large));
        _ = Write(Numbered(1_000), out var small);

        // Ten digits serve all the labels. A longer number has more copies of them, and the names have more digits.
        Assert.Equal(10, Definitions(root).Length);
        Assert.Equal(10_000, Titles(root).Count());
        Assert.Equal(10_000, root.Element(Svg("desc"))!.Value.Split('\n').Length);
        Assert.InRange(large, 9 * small, 14 * small);

        static Picture Numbered(int count)
        {
            return Build(builder =>
            {
                for (var i = 0; i < count; i++)
                {
                    builder.DrawText(
                        Line(i.ToString(CultureInfo.InvariantCulture), DejaVuSans.Regular, 8),
                        new(i % 100, i / 100),
                        Colors.Black);
                }
            });
        }
    }

    [Theory]
    [InlineData(1e-100)]
    [InlineData(1e-3)]
    [InlineData(0.7)]
    [InlineData(1234.5)]
    [InlineData(1e6)]
    [InlineData(1e100)]
    public void APositionIsAsExactAtEverySize(double size)
    {
        var picture = Build(builder => builder.DrawText(Line("office", s_noto, size), new(0, 0), Colors.Black));

        // The boxes that HarfBuzz gives. The last e starts at 2031 and ends at 2031 + 55 + 458.
        var marks = PageMark.Replay(picture);
        var boxes = marks.Select(mark => new Path2D(mark.Commands, mark.Points, mark.Rule).Bounds!.Value).ToArray();
        Assert.Equal(4, boxes.Length);
        Assert.Equal(0.055, boxes[0].X / size, 1e-12);
        Assert.Equal(2.086, boxes[3].X / size, 1e-12);
        Assert.Equal(2.544, boxes[3].Right / size, 1e-12);
        Assert.Equal(-0.546, boxes[3].Y / size, 1e-12);
    }

    [Theory]
    [InlineData(1e-3, 20_000)]
    [InlineData(20, 1)]
    [InlineData(40_000, 0.0005)]
    public void AFileKeepsTheDetailThatShows(double size, double scale)
    {
        // Each of these shows the text at size 20, where a font unit of Noto Sans is 0.02.
        Glyph[] expected = [new(0, 0, 0, 717, 638, 717), new(599, 0, 0, 714, 600, 714)];
        var label = Build(builder => builder.DrawText(Line("AV", s_noto, size), new(0, 0), Colors.Black));

        var marks = Read(builder =>
            builder.DrawPicture(label, Affine2D.CreateScale(scale).Then(Affine2D.CreateTranslation(50, 40))));

        AssertBoxes(expected.Select(glyph => glyph.At(50, 40, 0.02)), marks);
    }

    [Fact]
    public void ATextDoesNotScaleTheLinesAroundIt()
    {
        var marks = Read(builder =>
        {
            builder.DrawLine(new(0, 30), new(50, 30), new(Colors.Gray, 0.25));
            builder.DrawText(Line("a", DejaVuSans.Regular, 64), new(0, 20), Colors.Black);
            builder.DrawLine(new(0, 40), new(50, 40), new(Colors.Gray, 0.25));
        });

        Assert.Equal([0.25, null, 0.25], marks.Select(mark => mark.Outline?.Width));
        Assert.Equal([new(0, 40), new(50, 40)], marks[2].Points);
    }

    [Fact]
    public void AGlyphIsDefinedOnceAcrossTheScriptsOfALine()
    {
        // Each script has a run of its own.
        var line = Line("aαaα", DejaVuSans.Regular, 16);
        Assert.Equal(4, line.Runs.Length);

        var root = Parse(Write(Build(builder => builder.DrawText(line, new(12, 26), Colors.Black))));

        Assert.Equal(2, Definitions(root).Length);
        Assert.Equal(4, SvgReader.Read(root).Count);
    }

    [Fact]
    public void AGlyphCostsNothingUntilItIsDrawn()
    {
        // A reference for each of the 6,253 glyphs of DejaVu Sans would take 50,024 bytes. A dictionary with a lock for
        // each processor would take 22,000 on a machine with 512 of them.
        using var stream = File.OpenRead(FontPath("DejaVuSans.ttf"));
        var line = Line("−", FontFace.Load(stream), 16);
        var builder = new PictureBuilder(s_page);
        builder.DrawText(Line("−", s_noto, 16, UnsupportedText.Replace), new(12, 26), Colors.Black);

        var before = AllocationCounter.Start();
        builder.DrawText(line, new(12, 26), Colors.Black);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.InRange(allocated, 1, 15_000);
    }

    [Fact]
    public void TheTurnedTitleOfTheReadmeIsOnItsPage()
    {
        var page = new RectD(0, 0, 300, 220);
        var name = Line("Température", DejaVuSans.Regular, 16);
        var title = new PictureBuilder(new(0, 0));
        title.DrawText(name, new(0, 0), Colors.Black);
        var chart = new PictureBuilder(new(page.Width, page.Height));
        chart.DrawPicture(title.Build(), Affine2D.CreateRotationDegrees(-90).Then(Affine2D.CreateTranslation(30, 200)));

        // In font units of 1/128, the ink runs from -6 to 11713 + 113 + 1038 along the line, 1638 up and 426 down.
        var ink = chart.Build().InkBounds!.Value;

        AssertBox(RectD.FromCorners(new(30 - (1638 / 128.0), 200 - (12864 / 128.0)), new(30 + (426 / 128.0), 200 + (6 / 128.0))), ink, 1e-9);
        Assert.True(ink.X >= 0 && ink.Y >= 0 && ink.Right <= page.Right && ink.Bottom <= page.Bottom, $"{ink}");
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

    [Theory]
    [InlineData(TextAlignment.Left, 0)]
    [InlineData(TextAlignment.Center, 0)]
    [InlineData(TextAlignment.Right, 0)]
    [InlineData(TextAlignment.Left, 90)]
    [InlineData(TextAlignment.Center, 90)]
    [InlineData(TextAlignment.Right, 90)]
    [InlineData(TextAlignment.Left, -90)]
    [InlineData(TextAlignment.Center, -90)]
    [InlineData(TextAlignment.Right, -90)]
    [InlineData(TextAlignment.Left, 37.5)]
    [InlineData(TextAlignment.Center, 37.5)]
    [InlineData(TextAlignment.Right, 37.5)]
    public void AlignedAndRotatedTextMatchesExplicitPlacement(TextAlignment alignment, double rotationDegrees)
    {
        // "ƒgy" combines left and right italic overhangs with descenders.
        var line = Line("ƒgy", DejaVuSans.Regular, 16);
        var page = new SizeD(120, 120);
        var anchor = new PointD(60, 60);
        var shift = alignment switch
        {
            TextAlignment.Left => 0,
            TextAlignment.Center => line.Advance / 2,
            TextAlignment.Right => line.Advance,
            _ => throw new InvalidOperationException(),
        };

        var direct = Build(page, builder => builder.DrawText(line, anchor, Colors.Black, alignment, rotationDegrees));
        var explicitPlace = Build(page, builder =>
        {
            if (rotationDegrees == 0)
            {
                builder.DrawText(line, new(anchor.X - shift, anchor.Y), Colors.Black);
                return;
            }

            var label = new PictureBuilder(default);
            label.DrawText(line, new(-shift, 0), Colors.Black);
            builder.DrawPicture(
                label.Build(),
                Affine2D.CreateRotationDegrees(rotationDegrees).Then(Affine2D.CreateTranslation(anchor.X, anchor.Y)));
        });

        AssertBox(explicitPlace.InkBounds!.Value, direct.InkBounds!.Value, 1e-12);
        AssertBoxes(
            PageMark.Replay(explicitPlace).Select(mark => new Path2D(mark.Commands, mark.Points, mark.Rule).Bounds!.Value),
            PageMark.Replay(direct));

        var directSvg = Write(direct);
        var explicitSvg = Write(explicitPlace);
        if (rotationDegrees == 0 || shift == 0)
        {
            Assert.Equal(explicitSvg, directSvg);
        }

        var directRoot = Parse(directSvg);
        var explicitRoot = Parse(explicitSvg);
        AssertBoxes(
            SvgReader.Read(explicitRoot).Select(mark => new Path2D(mark.Commands, mark.Points, mark.Rule).Bounds!.Value),
            SvgReader.Read(directRoot));
        Assert.Equal([line.Text], Titles(directRoot));
        Assert.Equal(line.Text, directRoot.Element(Svg("desc"))!.Value);

        using var directBitmap = Rasterizer.Render(direct, scale: 2, cancellationToken: TestContext.Current.CancellationToken);
        using var explicitBitmap = Rasterizer.Render(explicitPlace, scale: 2, cancellationToken: TestContext.Current.CancellationToken);
        AssertSameBitmap(explicitBitmap, directBitmap);
    }

    [Fact]
    public void AlignmentUsesAdvanceIncludingLeadingAndTrailingSpaces()
    {
        var line = Line("  A   ", DejaVuSans.Regular, 16);
        var ink = line.InkBounds!.Value;
        Assert.True(ink.Left > 0);
        Assert.True(ink.Right < line.Advance);

        var anchor = new PointD(150, 30);
        var left = Build(builder => builder.DrawText(line, anchor, Colors.Black, TextAlignment.Left));
        var center = Build(builder => builder.DrawText(line, anchor, Colors.Black, TextAlignment.Center));
        var right = Build(builder => builder.DrawText(line, anchor, Colors.Black, TextAlignment.Right));

        AssertBox(ink.ToRectD(anchor), left.InkBounds!.Value, 1e-12);
        AssertBox(ink.ToRectD(new(anchor.X - (line.Advance / 2), anchor.Y)), center.InkBounds!.Value, 1e-12);
        AssertBox(ink.ToRectD(new(anchor.X - line.Advance, anchor.Y)), right.InkBounds!.Value, 1e-12);

        // Trailing spaces keep the visible right edge strictly to the left of the anchor.
        Assert.True(right.InkBounds.Value.Right < anchor.X - 10);
        Assert.Equal(Write(Build(builder => builder.DrawText(line, anchor, Colors.Black))), Write(left));
    }

    [Fact]
    public void ItalicOverhangsAndDescendersRotateAboutTheAnchor()
    {
        // In DejaVu Sans, ƒ overhangs both before the first pen position and beyond its advance, and has a descender.
        var line = Line("ƒ", DejaVuSans.Regular, 16);
        var ink = line.InkBounds!.Value;
        Assert.True(ink.Left < 0);
        Assert.True(ink.Right > line.Advance);
        Assert.True(ink.Top < 0);
        Assert.True(ink.Bottom > 0);

        var anchor = new PointD(80, 80);
        var page = new SizeD(160, 160);

        // At -90 degrees, (x, y) goes to (anchor.X + y, anchor.Y - x): ascenders go left, descenders go right.
        var up = Build(page, builder => builder.DrawText(line, anchor, Colors.Black, rotationDegrees: -90));
        var expectedUp = RectD.FromCorners(
            new(anchor.X + ink.Top, anchor.Y - ink.Right),
            new(anchor.X + ink.Bottom, anchor.Y - ink.Left));
        AssertBox(expectedUp, up.InkBounds!.Value, 1e-12);
        Assert.True(up.InkBounds.Value.Right > anchor.X);
        Assert.True(up.InkBounds.Value.Bottom > anchor.Y);

        // At +90 degrees, (x, y) goes to (anchor.X - y, anchor.Y + x): descenders go left, ascenders go right.
        var down = Build(page, builder => builder.DrawText(line, anchor, Colors.Black, rotationDegrees: 90));
        var expectedDown = RectD.FromCorners(
            new(anchor.X - ink.Bottom, anchor.Y + ink.Left),
            new(anchor.X - ink.Top, anchor.Y + ink.Right));
        AssertBox(expectedDown, down.InkBounds!.Value, 1e-12);
        Assert.True(down.InkBounds.Value.Left < anchor.X);
        Assert.True(down.InkBounds.Value.Top < anchor.Y);
    }

    [Theory]
    [InlineData("ƒ")]
    [InlineData("  A   ")]
    [InlineData("gy")]
    [InlineData("Température")]
    public void GetCenteredInkBaselineCentersVisibleInkIncludingOverhangsAndDescenders(string text)
    {
        var line = Line(text, DejaVuSans.Regular, 16);
        var center = new PointD(120, 40);

        var baseline = line.GetCenteredInkBaseline(center);

        Assert.NotNull(baseline);
        var drawn = Build(new(240, 80), builder => builder.DrawText(line, baseline.Value, Colors.Black));
        var ink = drawn.InkBounds!.Value;
        Assert.Equal(center.X, ink.Center.X, 1e-12);
        Assert.Equal(center.Y, ink.Center.Y, 1e-12);
        AssertBox(ink, line.InkBounds!.Value.ToRectD(baseline.Value), 1e-12);
    }

    [Fact]
    public void CenteredInkDiffersFromAdvanceCenterWhenSpacesOrOverhangsAreAsymmetric()
    {
        var center = new PointD(120, 40);
        foreach (var text in new[] { "ƒ", "  A   " })
        {
            var line = Line(text, DejaVuSans.Regular, 16);
            var advanceCentered = Build(new(240, 80), builder =>
                builder.DrawText(line, center, Colors.Black, TextAlignment.Center));
            var inkCentered = Build(new(240, 80), builder =>
                builder.DrawText(line, line.GetCenteredInkBaseline(center)!.Value, Colors.Black));

            Assert.NotEqual(center.X, advanceCentered.InkBounds!.Value.Center.X, 1e-3);
            Assert.Equal(center.X, inkCentered.InkBounds!.Value.Center.X, 1e-12);
            Assert.Equal(center.Y, inkCentered.InkBounds!.Value.Center.Y, 1e-12);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("   ")]
    [InlineData("\u00ad")]
    [InlineData("\u200b\u200c\u200d")]
    public void GetCenteredInkBaselineReturnsNullWhenALineHasNoInk(string text)
    {
        var line = Line(text, DejaVuSans.Regular, 16);

        Assert.Null(line.GetCenteredInkBaseline(new(50, 20)));
    }

    [Fact]
    public void ASoftHyphenKeepsItsTitleWhenAlignedAndRotated()
    {
        var line = Line("A\u00adV", s_noto, 20);
        var anchor = new PointD(80, 60);
        var page = new SizeD(160, 120);

        var direct = Build(page, builder => builder.DrawText(line, anchor, Colors.Black, TextAlignment.Center, -45));
        var explicitPlace = Build(page, builder =>
        {
            var label = new PictureBuilder(default);
            label.DrawText(line, default, Colors.Black);
            builder.DrawPicture(
                label.Build(),
                Affine2D.CreateTranslation(-line.Advance / 2, 0)
                    .Then(Affine2D.CreateRotationDegrees(-45))
                    .Then(Affine2D.CreateTranslation(anchor.X, anchor.Y)));
        });

        var root = Parse(Write(direct));
        Assert.Equal(Write(explicitPlace), Write(direct));
        Assert.Equal(2, SvgReader.Read(root).Count);
        Assert.Equal(["A\u00adV"], Titles(root));
        Assert.Equal("A\u00adV", root.Element(Svg("desc"))!.Value);
    }

    [Fact]
    public void InvisibleAlignedOrRotatedTextRecordsNothingAndAllocatesNothing()
    {
        var builder = new PictureBuilder(s_page);
        var spaces = Line("   ", DejaVuSans.Regular, 16);
        var label = Line("Report", DejaVuSans.Regular, 16);
        builder.DrawText(spaces, new(50, 20), Colors.Black, TextAlignment.Center, -90);
        builder.DrawText(label, new(50, 20), Colors.Transparent, TextAlignment.Right, 45);

        var before = AllocationCounter.Start();
        builder.DrawText(spaces, new(50, 20), Colors.Black, TextAlignment.Center, -90);
        builder.DrawText(label, new(50, 20), Colors.Transparent, TextAlignment.Right, 45);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Empty(builder.Build().Commands);
    }

    [Fact]
    public void FullTurnsUseDirectBaselinePlacement()
    {
        var line = Line("Température", DejaVuSans.Regular, 16);
        var anchor = new PointD(150, 30);
        var expected = Write(Build(builder => builder.DrawText(line, anchor, Colors.Black, TextAlignment.Center)));

        Assert.Equal(expected, Write(Build(builder => builder.DrawText(line, anchor, Colors.Black, TextAlignment.Center, -0.0))));
        Assert.Equal(expected, Write(Build(builder => builder.DrawText(line, anchor, Colors.Black, TextAlignment.Center, 360))));
        Assert.Equal(expected, Write(Build(builder => builder.DrawText(line, anchor, Colors.Black, TextAlignment.Center, -360))));
    }

    [Fact]
    public void AGlyphIsDefinedOnceAcrossAlignmentsAndRotations()
    {
        var line = Line("noon", DejaVuSans.Regular, 16);
        var root = Parse(Write(Build(new(200, 200), builder =>
        {
            builder.DrawText(line, new(100, 40), Colors.Black, TextAlignment.Left);
            builder.DrawText(line, new(100, 80), Colors.Black, TextAlignment.Center);
            builder.DrawText(line, new(100, 120), Colors.Black, TextAlignment.Right);
            builder.DrawText(line, new(40, 100), Colors.Black, rotationDegrees: -90);
            builder.DrawText(line, new(160, 100), Colors.Black, TextAlignment.Center, 35);
        })));

        Assert.Equal(2, Definitions(root).Length);
        Assert.Equal(20, SvgReader.Read(root).Count);
        Assert.Equal(["noon", "noon", "noon", "noon", "noon"], Titles(root));
        Assert.Equal("noon", root.Element(Svg("desc"))!.Value);
    }

    [Fact]
    public void ClippedRotatedTextRetainsItsTitleInAVisiblePicture()
    {
        var child = Build(new(100, 100), builder =>
        {
            builder.FillRectangle(new(0, 0, 5, 5), Colors.Red);
            builder.DrawText(Line("hidden", DejaVuSans.Regular, 10), new(80, 80), Colors.Black, TextAlignment.Center, -90);
        });

        var half = Parse(Write(Build(builder => builder.DrawPicture(child, Affine2D.Identity, new(0, 0, 10, 10)))));
        var none = Parse(Write(Build(builder => builder.DrawPicture(child, Affine2D.Identity, new(0, -20, 10, 10)))));

        Assert.Equal(["hidden"], Titles(half));
        Assert.Equal("hidden", half.Element(Svg("desc"))!.Value);
        Assert.Empty(Titles(none));
        Assert.Null(none.Element(Svg("desc")));
    }

    [Fact]
    public void PictureSinkReceivesTransformAndTextForRotatedText()
    {
        var line = Line("A", DejaVuSans.Regular, 20.48);
        var anchor = new PointD(60, 50);
        var picture = Build(new(120, 120), builder => builder.DrawText(line, anchor, Colors.Black, TextAlignment.Center, -90));
        var sink = new TextTrackingSink();

        picture.Replay(sink);

        Assert.Equal(["A"], sink.Texts);
        AssertBoxes(
            PageMark.Replay(picture).Select(mark => new Path2D(mark.Commands, mark.Points, mark.Rule).Bounds!.Value),
            sink.Marks);
    }

    [Fact]
    public void InvalidAlignmentRotationAndOverflowsAreRejectedWithoutChangingThePicture()
    {
        var line = Line("A", DejaVuSans.Regular, 16);
        var spaces = Line("   ", DejaVuSans.Regular, 16);
        var builder = new PictureBuilder(s_page);
        builder.FillRectangle(new(0, 0, 5, 5), Colors.Red);

        _ = Assert.Throws<ArgumentNullException>("picture", () =>
            TextDrawing.DrawText(null!, line, default, Colors.Black, TextAlignment.Center, -90));
        _ = Assert.Throws<ArgumentNullException>("line", () =>
            builder.DrawText(null!, default, Colors.Black, TextAlignment.Center, -90));
        _ = Assert.Throws<ArgumentNullException>("line", () =>
            TextDrawing.GetCenteredInkBaseline(null!, default));

        foreach (var bad in new[] { (TextAlignment)(-1), (TextAlignment)3 })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>("alignment", () =>
                builder.DrawText(line, default, Colors.Black, bad));
            _ = Assert.Throws<ArgumentOutOfRangeException>("alignment", () =>
                builder.DrawText(line, default, Colors.Transparent, bad));
            _ = Assert.Throws<ArgumentOutOfRangeException>("alignment", () =>
                builder.DrawText(spaces, default, Colors.Black, bad));
        }

        foreach (var badAngle in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>("rotationDegrees", () =>
                builder.DrawText(line, default, Colors.Black, rotationDegrees: badAngle));
            _ = Assert.Throws<ArgumentOutOfRangeException>("rotationDegrees", () =>
                builder.DrawText(line, default, Colors.Transparent, rotationDegrees: badAngle));
            _ = Assert.Throws<ArgumentOutOfRangeException>("rotationDegrees", () =>
                builder.DrawText(spaces, default, Colors.Black, rotationDegrees: badAngle));
        }

        var huge = Line("A", DejaVuSans.Regular, 1e150);
        builder.FillRectangle(new(-1.7e308, 0, 1e300, 1), Colors.Black);
        _ = Assert.Throws<OverflowException>(() =>
            builder.DrawText(huge, new(1.7e308, 0), Colors.Black, TextAlignment.Right));
        _ = Assert.Throws<OverflowException>(() =>
            builder.DrawText(huge, new(1.7e308, 0), Colors.Black, TextAlignment.Center, 45));

        var giant = Line("A", DejaVuSans.Regular, 1e308);
        _ = Assert.Throws<OverflowException>(() =>
            giant.GetCenteredInkBaseline(new(-1.7e308, 0)));

        Assert.Equal(2, builder.Build().Commands.Length);
    }

    [Fact]
    public void ExistingBaselineCallFormsStillCompileAndProduceUnchangedOutput()
    {
        var line = Line("−−", DejaVuSans.Regular, 16);
        var positional = Write(Build(builder => builder.DrawText(line, new(12, 26), Colors.Black)));
        var named = Write(Build(builder => builder.DrawText(line, baseline: new(12, 26), color: Colors.Black)));
        Action<PictureBuilder, TextLine, PointD, Rgba32> viaDelegate = TextDrawing.DrawText;
        var delegated = Write(Build(builder => viaDelegate(builder, line, new(12, 26), Colors.Black)));

        Assert.Equal(positional, named);
        Assert.Equal(positional, delegated);
    }

    /// <summary>The label in docs/drawing.md.</summary>
    private static Picture ReportLabel(TextStyle style)
    {
        var left = TextLayout.SingleLine("Température", style, TestContext.Current.CancellationToken);
        var right = TextLayout.SingleLine("−12.5 °C", style, TestContext.Current.CancellationToken);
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
                expected.AssertPixel(x, y, actual[x, y], 2.0 / PixelImage.PointsAcross);
                painted += expected[x, y] == Vector4.One ? 0 : 1;
            }
        }

        Assert.True(painted > 500, $"Only {painted}.");
    }

    /// <summary>Checks the title of a text and the description of its file.</summary>
    private static void AssertText(string text, string expected)
    {
        var line = Line(text, DejaVuSans.Regular, 16, UnsupportedText.Replace);
        Assert.Equal(text, line.Text);

        var root = Parse(Write(Build(builder => builder.DrawText(line, new(12, 26), Colors.Black))));

        Assert.Equal([expected], Titles(root));
        Assert.Equal(expected, root.Element(Svg("desc"))!.Value);
    }

    private static TextLine Line(
        string text,
        FontFace face,
        double size,
        UnsupportedText unsupported = UnsupportedText.Reject)
    {
        return TextLayout.SingleLine(text, new TextStyle(face, size) { UnsupportedText = unsupported }, TestContext.Current.CancellationToken);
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
        return Build(s_page, draw);
    }

    private static Picture Build(SizeD page, Action<PictureBuilder> draw)
    {
        var builder = new PictureBuilder(page);
        draw(builder);
        return builder.Build();
    }

    private static void AssertSameBitmap(RasterBitmap expected, RasterBitmap actual)
    {
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        var painted = 0;
        for (var y = 0; y < expected.Height; y++)
        {
            var expectedRow = expected.GetRowSpan(y);
            var actualRow = actual.GetRowSpan(y);
            for (var x = 0; x < expectedRow.Length; x += 4)
            {
                if (expectedRow[x + 3] > 0)
                {
                    painted++;
                }

                for (var channel = 0; channel < 4; channel++)
                {
                    Assert.InRange(Math.Abs(expectedRow[x + channel] - actualRow[x + channel]), 0, 1);
                }
            }
        }

        Assert.True(painted > 50, $"Only {painted} painted pixels.");
    }

    private static byte[] Write(Picture picture, SvgOptions? options = null)
    {
        using var stream = new MemoryStream();
        SvgWriter.Write(picture, stream, options ?? new());
        return stream.ToArray();
    }

    private static byte[] Write(Picture picture, out int length)
    {
        var bytes = Write(picture);
        length = bytes.Length;
        return bytes;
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

    /// <summary>Gets the text of each label, in the order of the file.</summary>
    private static IEnumerable<string> Titles(XElement root)
    {
        return root.Descendants(Svg("g")).Elements(Svg("title")).Select(title => title.Value);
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

    private sealed class TextTrackingSink : PictureSink
    {
        private readonly Stack<Affine2D> _transforms = new([Affine2D.Identity]);

        public List<string> Texts { get; } = [];

        public List<PageMark> Marks { get; } = [];

        public override void FillPath(Path2D path, Rgba32 color)
        {
            Add(path, _transforms.Peek(), color, null);
        }

        public override void DrawPath(Path2D path, Pen pen)
        {
            Add(path, _transforms.Peek(), null, pen);
        }

        public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline)
        {
            var current = _transforms.Peek();
            foreach (var position in positions)
            {
                Add(symbol, Affine2D.CreateTranslation(position.X, position.Y).Then(current), fill, outline);
            }
        }

        public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip)
        {
            _transforms.Push(transform.Then(_transforms.Peek()));
            return true;
        }

        public override void EndPicture()
        {
            _ = _transforms.Pop();
        }

        public override bool BeginText(string text, Picture outlines, PointD baseline)
        {
            Texts.Add(text);
            return base.BeginText(text, outlines, baseline);
        }

        private void Add(Path2D path, Affine2D transform, Rgba32? fill, Pen? outline)
        {
            Marks.Add(new(
                path.Commands.ToArray(),
                Array.ConvertAll(path.Points.ToArray(), transform.Transform),
                path.FillRule,
                fill,
                outline,
                [],
                [],
                SvgNumber.Stretch(transform)));
        }
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Testing;
using Axiotypic.Typography.Internal.Unicode;
using static Axiotypic.Typography.Tests.LayoutFont;

namespace Axiotypic.Typography.Tests;

/// <summary>
/// Checks whole lines. Most use an em size equal to the units per em of the font, so that lengths are whole font units
/// and need no tolerance.
/// </summary>
/// <remarks>
/// The expected glyphs and advances of the real fonts are from HarfBuzz 15.0.0, through uharfbuzz 0.57.0. The expected
/// ink is the union of the bounds that fontTools 4.60.1 gives for the glyphs, moved to those positions.
/// </remarks>
public class TextLayoutTests
{
    private static readonly FontFace s_noto = TestFont.Load("NotoSans-Regular.ttf");
    private static readonly FontFace s_dejaVu = TestFont.Load("DejaVuSans.ttf");
    private static readonly TextStyle s_style = new(s_noto, 1000);
    private static readonly TextStyle s_replacing = new(s_noto, 1000) { UnsupportedText = UnsupportedText.Replace };

    // The F# tests have the same expected values.
    [Fact]
    public void AKernedLineWithALigatureMatchesHarfBuzz()
    {
        TextRange[] ranges = [new(0, 1), new(1, 1), new(2, 1), new(3, 1), new(4, 3), new(7, 1), new(8, 1)];

        var noto = TextLayout.SingleLine("AV office", s_style, TestContext.Current.CancellationToken);
        AssertGlyphs(noto, [(36, 599), (57, 600), (3, 260), (82, 605), (1654, 946), (70, 480), (72, 564)], ranges);
        Assert.Equal((4054, 1069, 293), (noto.Advance, noto.Ascent, noto.Descent));
        Assert.Equal(new TextBounds(0, -765, 4003, 10), noto.InkBounds);

        var dejaVu = TextLayout.SingleLine("AV office", new(s_dejaVu, 2048), TestContext.Current.CancellationToken);
        AssertGlyphs(dejaVu, [(36, 1270), (57, 1401), (3, 651), (82, 1253), (5041, 1980), (70, 1126), (72, 1260)], ranges);
        Assert.Equal((8941, 1901, 483), (dejaVu.Advance, dejaVu.Ascent, dejaVu.Descent));
        Assert.Equal(new TextBounds(16, -1556, 8832, 29), dejaVu.InkBounds);
    }

    [Fact]
    public void ALineKeepsItsTextItsFontAndItsSize()
    {
        var line = TextLayout.SingleLine("AV office", s_style, TestContext.Current.CancellationToken);

        Assert.Equal("AV office", line.Text);
        Assert.Empty(line.Diagnostics);
        var run = Assert.Single(line.Runs);
        Assert.Same(s_noto, run.Face);
        Assert.Equal(1000, run.Size);
    }

    [Fact]
    public void EveryLengthFollowsTheSize()
    {
        // A size of 16 is 0.016 of the lengths above.
        var line = TextLayout.SingleLine("AV office", new(s_noto, 16), TestContext.Current.CancellationToken);

        Assert.Equal(0.016 * 4054, line.Advance, 12);
        Assert.Equal(0.016 * 1069, line.Ascent, 12);
        Assert.Equal(0.016 * 293, line.Descent, 12);
        Assert.Equal(0.016 * -765, line.InkBounds!.Value.Top, 12);
        Assert.Equal(0.016 * 4003, line.InkBounds.Value.Right, 12);
        Assert.Equal(0.016 * (599 + 600), line.Runs[0].Glyphs[2].OriginX, 12);
        Assert.Equal(16, line.Runs[0].Size);
    }

    [Fact]
    public void InkCanLieOutsideThePenPositions()
    {
        var line = TextLayout.SingleLine("jgf", s_style, TestContext.Current.CancellationToken);

        Assert.Equal(1217, line.Advance);
        Assert.Equal(new TextBounds(-55, -765, 1260, 240), line.InkBounds);
    }

    // The F# tests have the same expected values.
    [Theory]
    [InlineData("jgf", 1217, 1315, 1315, new[] { -55, -1069, 1260, 293 })]
    [InlineData("jgf   ", 1997, 1315, 2052, new[] { -55, -1069, 1997, 293 })]
    [InlineData("   ", 780, null, 780, new[] { 0, -1069, 780, 293 })]
    [InlineData("", 0, null, 0, new[] { 0, -1069, 0, 293 })]
    public void TheLayoutBoundsHoldThePenTheHeightsAndTheInk(string text, double advance, int? inkWidth, double width, int[] edges)
    {
        ArgumentNullException.ThrowIfNull(edges);
        var line = TextLayout.SingleLine(text, s_style, TestContext.Current.CancellationToken);

        Assert.Equal((advance, (double?)inkWidth), (line.Advance, line.InkBounds?.Width));
        Assert.Equal(new TextBounds(edges[0], edges[1], edges[2], edges[3]), line.LayoutBounds);
        Assert.Equal((width, 1069 + 293), (line.LayoutBounds.Width, line.LayoutBounds.Height));
    }

    [Fact]
    public void AMarkAboveTheAscentRaisesTheLayoutBounds()
    {
        // The ink is the one that AnAccentStoredApartIsPlacedLikeHarfBuzz checks. The ascent of the font is 1901.
        var line = TextLayout.SingleLine("W\u0301o", new(s_dejaVu, 2048), TestContext.Current.CancellationToken);

        Assert.Equal(1901, line.Ascent);
        Assert.Equal(new TextBounds(0, -1906, 2025 + 1253, 483), line.LayoutBounds);
    }

    [Theory]
    [InlineData(500, 550)]
    [InlineData(650, 650)]
    public void InkOutsideEveryMetricStretchesTheLayoutBounds(int advance, int right)
    {
        // The ink of the glyph goes from -50 to 550 across and from 200 below the baseline to 700 above it. The font asks
        // for only 150 below and 600 above.
        var file = new TrueTypeFile(
            [], TrueTypeFile.Simple([(-50, -200, true), (550, -200, true), (550, 700, true), (-50, 700, true)]));
        file.Tables["hhea"] = TrueTypeFile.Words([1, 0, 600, -150, 90, .. new int[12], 2]);
        file.Tables["hmtx"] = TrueTypeFile.Words(500, 0, advance, -50);
        var line = TextLayout.SingleLine("A", new(file.Load(), 1000), TestContext.Current.CancellationToken);

        Assert.Equal((advance, 600, 150), (line.Advance, line.Ascent, line.Descent));
        Assert.Equal(new TextBounds(-50, -700, right, 200), line.LayoutBounds);
    }

    [Fact]
    public void OnlyAFallbackFaceInUseChangesTheLayoutBounds()
    {
        // The first face has only A, and asks for 800 above the baseline and 200 below it.
        var style = new TextStyle(Create(500, 500).Load(), 1000) { FallbackFaces = [s_noto] };

        Assert.Equal(new TextBounds(0, -800, 0, 200), BoundsOf(""));
        Assert.Equal(new TextBounds(0, -800, 500, 200), BoundsOf("A"));
        Assert.Equal(new TextBounds(0, -1069, 500 + 564, 293), BoundsOf("A\u00E9"));

        TextBounds BoundsOf(string text) => TextLayout.SingleLine(text, style, TestContext.Current.CancellationToken).LayoutBounds;
    }

    [Fact]
    public void TheLayoutBoundsReachBackToAPenBeforeTheStart()
    {
        // A is 400 wide with ink from 0 to 500, and B is 300 wide with none. The rule takes 1000 from the advance of A.
        var file = new TrueTypeFile([], TrueTypeFile.Simple([(0, 0, true), (500, 0, true), (500, 500, true), (0, 500, true)]), []);
        file.Tables["hmtx"] = TrueTypeFile.Words(500, 0, 400, 0, 300, 0);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments(('A', 'B', 1))));
        file.Tables["GPOS"] = TableOf([new("latn", null, null, 0)], [new("kern", 0)], AddToPair(1, 2, -1000));
        var line = TextLayout.SingleLine("AB", new(file.Load(), 1000), TestContext.Current.CancellationToken);

        Assert.Equal(-300, line.Advance);
        Assert.Equal(new TextBounds(0, -500, 500, 0), line.InkBounds);
        Assert.Equal(new TextBounds(-300, -800, 500, 200), line.LayoutBounds);
    }

    [Fact]
    public void TheLayoutBoundsOfAnExtremeLineHaveFiniteEdges()
    {
        // The largest double is 1.798e308. The edges reach 1.260 times the size, but the width is 1.315 times the size.
        const double Size = 1.4e308;
        var bounds = TextLayout.SingleLine("jgf", new(s_noto, Size), TestContext.Current.CancellationToken).LayoutBounds;

        Assert.Equal(-0.055, bounds.Left / Size, 12);
        Assert.Equal(-1.069, bounds.Top / Size, 12);
        Assert.Equal(1.260, bounds.Right / Size, 12);
        Assert.Equal(0.293, bounds.Bottom / Size, 12);
        Assert.Equal((double.PositiveInfinity, double.PositiveInfinity), (bounds.Width, bounds.Height));
    }

    [Fact]
    public void AMarkIsPlacedByItsOffset()
    {
        var line = TextLayout.SingleLine("l\u0302", s_style, TestContext.Current.CancellationToken);

        // Both glyphs show the letter and its mark. The mark has no width, and it sets the left, top and right edges.
        AssertGlyphs(line, [(79, 258), (2665, 0)], [new(0, 2), new(0, 2)]);
        Assert.Equal(new PositionedGlyph(2665, 258, 0, -131, -224, 0), line.Runs[0].Glyphs[1]);
        Assert.Equal([(0, 0), (127, -224)], line.Runs[0].Glyphs.Select(glyph => (glyph.DrawX, glyph.DrawY)));
        Assert.Equal(new TextBounds(-40, -990, 298, 0), line.InkBounds);
    }

    // Each row of numbers is a glyph: its ID, advance and offsets, and the start and length of its text. The offsets
    // point right and up, as in HarfBuzz.
    [Theory]
    [InlineData(true, "A\u0301", "\u00C1", new[] { 131, 639, 0, 0, 0, 2 }, new[] { 0, -944, 638, 0 })]
    [InlineData(true, "e\u0301f", "\u00E9f", new[] { 171, 564, 0, 0, 0, 2, 73, 344, 0, 0, 2, 1 }, new[] { 55, -766, 951, 10 })]
    [InlineData(true, "A\u0301V", "\u00C1V", new[] { 131, 599, 0, 0, 0, 2, 57, 600, 0, 0, 2, 1 }, new[] { 0, -944, 1199, 0 })]
    [InlineData(true, "A\u0323V", "\u1EA0V", new[] { 757, 599, 0, 0, 0, 2, 57, 600, 0, 0, 2, 1 }, new[] { 0, -717, 1199, 176 })]
    [InlineData(true, "W\u0301o", "\u1E82o", new[] { 506, 910, 0, 0, 0, 2, 82, 605, 0, 0, 2, 1 }, new[] { 12, -944, 1461, 10 })]
    [InlineData(true, "a\u0301\u0304", "\u00E1\u0304", new[] { 163, 561, 0, 0, 0, 3, 2670, 0, -281, 230, 0, 3 }, new[] { 46, -907, 480, 10 })]
    [InlineData(true, "fi\u0301", "f\u00ED", new[] { 73, 344, 0, 0, 0, 1, 175, 258, 0, 0, 1, 2 }, new[] { 15, -766, 621, 0 })]
    [InlineData(false, "A\u0301V", "\u00C1V", new[] { 131, 1270, 0, 0, 0, 2, 57, 1401, 0, 0, 2, 1 }, new[] { 16, -1899, 2654, 0 })]
    [InlineData(false, "A\u0323V", "\u1EA0V", new[] { 2461, 1401, 0, 0, 0, 2, 57, 1401, 0, 0, 2, 1 }, new[] { 16, -1493, 2785, 375 })]
    [InlineData(false, "W\u0301o", "\u1E82o", new[] { 2431, 2025, 0, 0, 0, 2, 82, 1253, 0, 0, 2, 1 }, new[] { 68, -1906, 3166, 29 })]
    [InlineData(false, "a\u0301\u0304", "\u00E1\u0304", new[] { 163, 1255, 0, 0, 0, 3, 693, 0, 0, 0, 0, 3 }, new[] { 123, -1638, 1069, 29 })]
    [InlineData(false, "fi\u0301", "f\u00ED", new[] { 73, 721, 0, 0, 0, 1, 175, 569, 0, 0, 1, 2 }, new[] { 47, -1638, 1344, 0 })]
    public void AnAccentStoredApartIsPlacedLikeHarfBuzz(bool isNoto, string text, string composed, int[] glyphs, int[] ink)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        ArgumentNullException.ThrowIfNull(ink);
        var style = isNoto ? s_style : new(s_dejaVu, 2048);
        var line = TextLayout.SingleLine(text, style, TestContext.Current.CancellationToken);

        AssertPlaced(line, glyphs, ink);

        // The same text with composed letters looks the same. Only the ranges differ.
        var other = TextLayout.SingleLine(composed, style, TestContext.Current.CancellationToken);
        Assert.Equal(other.Runs.SelectMany(run => run.Glyphs), line.Runs.SelectMany(run => run.Glyphs));
        Assert.Equal((other.Advance, other.InkBounds), (line.Advance, line.InkBounds));
    }

    [Fact]
    public void AnAccentDoesNotStackOnTheAccentOfAnEarlierLetter()
    {
        // The rule of DejaVu Sans that stacks two marks skips ligatures. The mark on the ligature must not find the first one.
        var line = TextLayout.SingleLine("\u0308ff\u0308", new(s_dejaVu, 2048), TestContext.Current.CancellationToken);

        AssertPlaced(
            line, [697, 0, 0, 0, 0, 1, 5038, 1411, 0, 0, 1, 3, 5910, 0, 0, 0, 1, 3], [-809, -1556, 1450, 0]);
    }

    [Theory]
    [InlineData("A\u0301A\u0301", 0)]
    [InlineData("A\u0301\u0301", -150)]
    public void ARuleThatSkipsLettersStacksOnlyTheMarksOfOneLetter(string text, int offsetY)
    {
        // The font has a letter that is 400 wide and an accent without a width. Its rule raises an accent by 150 above the
        // one before it, and skips letters. HarfBuzz 15.0.0 gives the same positions for this font.
        var file = Create(500, 400, 0);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments(('A', 'A', 1), (0x301, 0x301, 2))));
        file.Tables["GPOS"] = TableOf([new("latn", null, null, 0)], [new("mkmk", 0)], StackMark(2, 150) with { Flags = 2 });

        var glyphs = Assert.Single(TextLayout.SingleLine(text, new(file.Load(), 1000), TestContext.Current.CancellationToken).Runs).Glyphs;

        Assert.All(glyphs.SkipLast(1), glyph => Assert.Equal((0, 0), (glyph.OffsetX, glyph.OffsetY)));
        Assert.Equal((2, 0, offsetY), (glyphs[^1].GlyphId, glyphs[^1].OffsetX, glyphs[^1].OffsetY));
    }

    [Fact]
    public void AStackedMarkRisesWithTheMarkBelowIt()
    {
        // The anchors of DejaVu Sans, by hand. The acute goes from (-512, 1147) to (287, 1556) on the letter, and the
        // diaeresis from (-512, 1282) to (-512, 1640) on the acute. HarfBuzz 15.0.0 forgets that the acute went up by 409.
        var glyphs = Assert.Single(TextLayout.SingleLine("\u012B\u0301\u0308", new(s_dejaVu, 2048), TestContext.Current.CancellationToken).Runs).Glyphs;

        Assert.Equal([237, 690, 697], glyphs.Select(glyph => glyph.GlyphId));
        Assert.Equal((287 + 512 - 569, 1147 - 1556), (glyphs[1].OffsetX, glyphs[1].OffsetY));
        Assert.Equal((287 + 512 - 569, 1147 - 1556 + 1282 - 1640), (glyphs[2].OffsetX, glyphs[2].OffsetY));
    }

    [Fact]
    public void TheFixtureOfTheDesignHasItsPublishedBounds()
    {
        // docs/typography.md gives this glyph, its placement at (40, 60) and the results.
        var file = new TrueTypeFile(
            [], TrueTypeFile.Simple([(-50, -200, true), (550, -200, true), (550, 700, true), (-50, 700, true)]));
        file.Tables["hmtx"] = TrueTypeFile.Words(500, 0, 650, -50);
        var line = TextLayout.SingleLine("A", new(file.Load(), 20), TestContext.Current.CancellationToken);

        Assert.Equal(53, 40 + line.Advance, 12);
        var ink = line.InkBounds!.Value;
        Assert.Equal(39, 40 + ink.Left, 12);
        Assert.Equal(46, 60 + ink.Top, 12);
        Assert.Equal(51, 40 + ink.Right, 12);
        Assert.Equal(64, 60 + ink.Bottom, 12);
    }

    [Fact]
    public void ACurveIsMeasuredWhereItTurnsAndNotAtItsControlPoints()
    {
        // Halfway along, each curve is halfway from its ends to its control point. The third contour is only a point.
        var file = new TrueTypeFile([], TrueTypeFile.Simple(
            [(0, 0, true), (50, 200, false), (100, 0, true)],
            [(0, 0, true), (-100, -50, false), (0, -100, true)],
            [(900, 900, true)]));
        var line = TextLayout.SingleLine("A", new(file.Load(), 1000), TestContext.Current.CancellationToken);

        Assert.Equal(new TextBounds(-50, -100, 100, 100), line.InkBounds);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void ALineThatPaintsNothingHasNoInk(int spaces)
    {
        var line = TextLayout.SingleLine(new(' ', spaces), s_style, TestContext.Current.CancellationToken);

        Assert.Null(line.InkBounds);
        Assert.Equal((260 * spaces, 1069, 293), (line.Advance, line.Ascent, line.Descent));
        Assert.Equal(spaces, line.Runs.Sum(run => run.Glyphs.Length));
        Assert.Equal(spaces == 0, line.Runs.IsEmpty);
    }

    [Fact]
    public void AContourOnOneLineHasNoInk()
    {
        // Each contour goes along a slanted line and back, the last two with a control point on the line.
        Assert.Null(InkOf((0, 0, true), (200, 200, true)));
        Assert.Null(InkOf((10, 0, true), (110, 300, true), (60, 150, true)));
        Assert.Null(InkOf((0, 0, true), (50, 25, false), (200, 100, true)));
        Assert.Null(InkOf((0, 0, true), (200, 200, false)));
        for (var part = 1; part < 1000; part += 7)
        {
            Assert.Null(InkOf((0, 0, true), (3 * 1001, 7 * 1001, true), (3 * part, 7 * part, true)));
            Assert.Null(InkOf((0, 0, true), (1001, 1001, true), (part, part, true)));
        }

        // One unit away from the line is enough for some area.
        Assert.NotNull(InkOf((0, 0, true), (110, 300, true), (60, 151, true)));
        Assert.NotNull(InkOf((0, 0, true), (50, 26, false), (200, 100, true)));
        Assert.NotNull(InkOf((-16_000, -16_000, true), (-15_999, -15_999, true), (16_000, 15_999, true)));

        // Each letter after A is a copy of the one before it at a third of the size. By E, the points are rounded,
        // and the offset of each copy makes the rounding larger than the points alone would.
        static TextBounds? InkOf(params (int X, int Y, bool IsOnCurve)[] contour)
        {
            var copies = Enumerable.Range(1, 4).Select(glyph => TrueTypeFile.Composite(0, [0x0B, glyph, 1000, 700, 0x1555]));
            var file = new TrueTypeFile([[], TrueTypeFile.Simple(contour), .. copies]);
            file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments(('A', 'E', 1))));
            return TextLayout.SingleLine("ABCDE", new(file.Load(), 1000), TestContext.Current.CancellationToken).InkBounds;
        }
    }

    [Fact]
    public void SpacesAfterAWordChangeTheAdvanceAndNotTheInk()
    {
        var word = TextLayout.SingleLine("office", s_style, TestContext.Current.CancellationToken);
        var spaced = TextLayout.SingleLine("office  ", s_style, TestContext.Current.CancellationToken);

        Assert.Equal(word.Advance + (2 * 260), spaced.Advance);
        Assert.Equal(word.InkBounds, spaced.InkBounds);
    }

    [Fact]
    public void EachScriptHasARunThatStartsWhereTheLastOneEnds()
    {
        var line = TextLayout.SingleLine("A\u03B1\u0416", s_style, TestContext.Current.CancellationToken); // Aα and a Cyrillic letter

        Assert.Equal([1, 1, 1], line.Runs.Select(run => run.Glyphs.Length));
        Assert.Equal([0, 639, 639 + 623], line.Runs.Select(run => run.Glyphs[0].OriginX));
        Assert.Equal([new(0, 1), new(1, 1), new(2, 1)], line.Runs.SelectMany(run => run.TextRanges));
        Assert.Equal(639 + 623 + 854, line.Advance);
        Assert.Equal(new TextBounds(0, -717, 639 + 623 + 852, 10), line.InkBounds);
    }

    [Fact]
    public void RoundingErrorsDoNotAddUpAlongTheRuns()
    {
        // A third is not exact. With 1000 runs, a sum of scaled advances is wrong in its last digits.
        var style = new TextStyle(s_noto, 10.0 / 3);
        var line = TextLayout.SingleLine(string.Concat(Enumerable.Repeat("A\u03B1", 500)), style, TestContext.Current.CancellationToken);

        Assert.Equal(1000, line.Runs.Length);
        Assert.Equal(10.0 / 3 / 1000 * (500 * (639 + 623)), line.Advance);
        Assert.NotEqual(line.Advance, line.Runs.Aggregate(0.0, (pen, run) => pen + run.Glyphs[0].Advance));
    }

    [Theory]
    [InlineData("\u05E9\u05DC\u05D5\u05DD", "Hebr", 0, 4)]
    [InlineData("\u0633\u0644\u0627\u0645", "Arab", 0, 4)]
    [InlineData("\u0915\u094D\u0937\u093F", "Deva", 0, 4)]
    [InlineData("Height \u05E9\u05DC\u05D5\u05DD cm", "Hebr", 7, 5)] // A space has the script of the text before it.
    [InlineData("a\u0643b", "Arab", 1, 1)]
    [InlineData("\u4E2D", "Hani", 0, 1)]
    public void AScriptThatTheLibraryLacksStopsTheLine(string text, string script, int start, int length)
    {
        // DejaVu Sans has glyphs for Hebrew and Arabic, so a missing glyph is not the reason.
        foreach (var face in new[]
        {
            s_dejaVu, s_noto, TestFont.Load("NotoSansHebrew-Regular.ttf"), TestFont.Load("NotoSansArabic-Regular.ttf"),
            TestFont.Load("NotoSansDevanagari-Regular.ttf"),
        })
        {
            var diagnostic = AssertFails(TextDiagnosticCode.UnsupportedScript, start, length, text, new(face, 12))
                .First(diagnostic => diagnostic.Code == TextDiagnosticCode.UnsupportedScript);

            Assert.Equal(script, diagnostic.Script);
            Assert.Same(face, Assert.Single(diagnostic.Faces));
        }
    }

    [Theory]
    [InlineData("a\u200Fb", 1, 1, null)] // The right-to-left mark
    [InlineData("a\u202Eb", 1, 1, null)] // An override, which would turn the b around
    [InlineData("a\u2067b", 1, 1, null)] // An isolate
    [InlineData("a \u202Bb", 2, 1, null)] // An embedding
    [InlineData("\u06DD", 0, 1, null)] // A sign for Arabic numbers. Unicode gives it no script.
    [InlineData("\u061F", 0, 1, "Arab")] // The Arabic question mark, which several scripts share
    [InlineData("a\u061F", 1, 1, "Arab")]
    [InlineData("a\u0640", 1, 1, "Arab")] // The stroke that lengthens a word
    public void TextFromRightToLeftStopsTheLine(string text, int start, int length, string? script)
    {
        var diagnostic = Assert.Single(AssertFails(TextDiagnosticCode.UnsupportedScript, start, length, text, new(s_dejaVu, 12)));

        Assert.Equal(script, diagnostic.Script);
        Assert.Same(s_dejaVu, Assert.Single(diagnostic.Faces));
    }

    [Theory]
    [InlineData("A\u05B0B", 0, 2, "Hebr")] // A Hebrew point, which joins the run of its letter
    [InlineData("AB\u0301\u05B0", 1, 3, "Hebr")] // It comes after a shared accent.
    [InlineData("1\u05B0", 0, 2, "Hebr")]
    [InlineData("A\u064E", 0, 2, "Arab")] // Arabic and Syriac share this vowel.
    [InlineData("A\u0670", 0, 2, "Arab")]
    [InlineData("A\u093F", 0, 2, "Deva")]
    [InlineData("A\u1CD1", 0, 2, "Deva")] // Unicode lists one script for this shared mark,
    [InlineData("A\u3099", 0, 2, null)] // and two for this one.
    public void AMarkOfAnotherScriptStopsTheLineWithItsLetter(string text, int start, int length, string? script)
    {
        foreach (var face in new[] { s_dejaVu, s_noto })
        {
            var diagnostic = Assert.Single(AssertFails(TextDiagnosticCode.UnsupportedScript, start, length, text, new(face, 12)));

            Assert.Equal(script, diagnostic.Script);
            Assert.Same(face, Assert.Single(diagnostic.Faces));
        }
    }

    [Fact]
    public void AMarkOfAnotherScriptIsReplacedWithItsLetter()
    {
        var line = TextLayout.SingleLine("A\u05B0B", new(s_dejaVu, 2048) { UnsupportedText = UnsupportedText.Replace }, TestContext.Current.CancellationToken);

        AssertGlyphs(line, [(0, 1229), (37, 1405)], [new(0, 2), new(2, 1)]);
        Assert.Equal([(TextDiagnosticCode.UnsupportedScript, 0, 2)], Summaries(line.Diagnostics));
    }

    [Theory]
    [InlineData("x\u0301")] // An accent for every script
    [InlineData("x\u0308")] // Unicode lists the scripts that use this one,
    [InlineData("\u03B1\u0342")] // and this one is only Greek.
    [InlineData("\u0436\u0483")] // Only Cyrillic
    public void ASharedAccentIsNotAMarkOfAnotherScript(string text)
    {
        Assert.Single(TextLayout.SingleLine(text, new(s_dejaVu, 12), TestContext.Current.CancellationToken).Runs);
    }

    [Fact]
    public void APrivateUseCharacterStopsTheLineEvenIfTheFontHasIt()
    {
        Assert.NotEqual(0, s_dejaVu.GetGlyphId(0xEF00));

        var diagnostic = Assert.Single(AssertFails(TextDiagnosticCode.UnsupportedScript, 1, 1, "a\uEF00", new(s_dejaVu, 12)));
        Assert.Equal("Zzzz", diagnostic.Script);
        Assert.Same(s_dejaVu, Assert.Single(diagnostic.Faces));
    }

    [Theory]
    [InlineData('a', false)]
    [InlineData('1', false)]
    [InlineData('(', false)]
    [InlineData('\u200E', false)]
    [InlineData('\u202A', false)]
    [InlineData('\u2066', false)]
    [InlineData('\u2068', false)]
    [InlineData('\u05D0', true)]
    [InlineData('\u0627', true)]
    [InlineData('\u0661', true)]
    [InlineData('\u200F', true)]
    [InlineData('\u202B', true)]
    [InlineData('\u202E', true)]
    [InlineData('\u2067', true)]
    public void OnlySomeCharactersCanTurnALine(char character, bool expected)
    {
        Assert.Equal(expected, UnicodeLookup.IsRightToLeft(character));
    }

    [Theory]
    [InlineData("A\U0001F600B", 1, 2, "U+1F600")]
    [InlineData("\u221212.5", 0, 1, "U+2212")] // This font has no minus sign.
    [InlineData("ab\u2211\u0301c", 2, 2, "U+2211")] // A sum sign with an accent is one unit.
    [InlineData("a\tb", 1, 1, "U+0009")]
    [InlineData("a\u007F", 1, 1, "U+007F")]
    [InlineData("a\0", 1, 1, "U+0000")] // This font maps it to a glyph.
    [InlineData("12\u206034", 2, 1, "U+2060")] // This font gives the word joiner a width.
    public void ACharacterThatTheFontCannotShowStopsTheLine(string text, int start, int length, string name)
    {
        var diagnostic = Assert.Single(AssertFails(TextDiagnosticCode.MissingGlyph, start, length, text, s_style));

        Assert.Contains(name, diagnostic.Message, StringComparison.Ordinal);
        Assert.Null(diagnostic.Script);
        Assert.Same(s_noto, Assert.Single(diagnostic.Faces));
    }

    [Fact]
    public void AnInvisibleCharacterMayHaveAGlyphThatAddsNothing()
    {
        var line = TextLayout.SingleLine("12\u200B34", new(s_dejaVu, 2048), TestContext.Current.CancellationToken);

        Assert.Equal(TextLayout.SingleLine("1234", new(s_dejaVu, 2048), TestContext.Current.CancellationToken).Advance, line.Advance);
        Assert.Equal(new TextRange(2, 1), line.Runs[0].TextRanges[2]);
    }

    [Theory]
    [InlineData("a\nb", 1, 1)]
    [InlineData("a\r\nb", 1, 2)]
    [InlineData("a\r", 1, 1)]
    [InlineData("\vb", 0, 1)]
    [InlineData("a\fb", 1, 1)]
    [InlineData("a\u0085b", 1, 1)]
    [InlineData("a\u2028b", 1, 1)]
    [InlineData("a\u2029b", 1, 1)]
    public void ALineBreakStopsTheLineWhateverTheStyle(string text, int start, int length)
    {
        foreach (var style in new[] { s_style, s_replacing })
        {
            Assert.Empty(Assert.Single(AssertFails(TextDiagnosticCode.LineBreak, start, length, text, style)).Faces);
        }
    }

    [Fact]
    public void EveryProblemOfOneKindIsReported()
    {
        AssertProblems("\n\r\n\n\ra", (TextDiagnosticCode.LineBreak, 0, 1), (TextDiagnosticCode.LineBreak, 1, 2),
            (TextDiagnosticCode.LineBreak, 3, 1), (TextDiagnosticCode.LineBreak, 4, 1));

        // Two halves in the wrong order, and one at the end.
        AssertProblems("\uDC00\uD800a\U0001F600\uD83D", (TextDiagnosticCode.InvalidText, 0, 1),
            (TextDiagnosticCode.InvalidText, 1, 1), (TextDiagnosticCode.InvalidText, 5, 1));

        AssertProblems("\u2211a\u05D0\u05D1b\t", (TextDiagnosticCode.MissingGlyph, 0, 1),
            (TextDiagnosticCode.UnsupportedScript, 2, 2), (TextDiagnosticCode.MissingGlyph, 5, 1));

        static void AssertProblems(string text, params (TextDiagnosticCode, int, int)[] expected)
        {
            Assert.False(TextLayout.TrySingleLine(text, s_style, out var line, out var diagnostics));
            Assert.Null(line);
            Assert.Equal(expected, Summaries(diagnostics));
        }
    }

    [Fact]
    public void AReplacementShowsTheMissingGlyphAndIsListed()
    {
        var line = TextLayout.SingleLine("A\U0001F600B", s_replacing, TestContext.Current.CancellationToken);

        AssertGlyphs(line, [(36, 639), (0, 600), (37, 650)], [new(0, 1), new(1, 2), new(3, 1)]);
        Assert.Equal(1889, line.Advance);
        Assert.Equal([(TextDiagnosticCode.MissingGlyph, 1, 2)], Summaries(line.Diagnostics));

        // It counts as ink: the box starts at 94 and ends at 505.
        Assert.Equal(new TextBounds(94, -714, 505, 0), TextLayout.SingleLine("\u2212", s_replacing, TestContext.Current.CancellationToken).InkBounds);
    }

    [Fact]
    public void AScriptIsReplacedByOneBoxForEachLetter()
    {
        // The first Hebrew letter has a mark. DejaVu Sans has glyphs for all of these.
        var style = new TextStyle(s_dejaVu, 2048) { UnsupportedText = UnsupportedText.Replace };
        var line = TextLayout.SingleLine("A\u05E9\u05C1\u05DC\u05D5B", style, TestContext.Current.CancellationToken);

        AssertGlyphs(
            line,
            [(36, 1401), (0, 1229), (0, 1229), (0, 1229), (37, 1405)],
            [new(0, 1), new(1, 2), new(3, 1), new(4, 1), new(5, 1)]);
        var diagnostic = Assert.Single(line.Diagnostics);
        Assert.Equal(("Hebr", 1, 4), (diagnostic.Script, diagnostic.Start, diagnostic.Length));
    }

    [Fact]
    public void ReplacedTextDoesNotChangeTheShapingAroundIt()
    {
        // Each part between two boxes is shaped as one text, with its kerning and its ligature.
        var line = TextLayout.SingleLine("AV\tAV\toffice", s_replacing, TestContext.Current.CancellationToken);

        AssertGlyphs(
            line,
            [(36, 599), (57, 600), (0, 600), (36, 599), (57, 600), (0, 600), (82, 605), (1654, 946), (70, 480), (72, 564)],
            [
                new(0, 1), new(1, 1), new(2, 1), new(3, 1), new(4, 1), new(5, 1), new(6, 1), new(7, 3), new(10, 1), new(11, 1),
            ]);
        Assert.Equal([(TextDiagnosticCode.MissingGlyph, 2, 1), (TextDiagnosticCode.MissingGlyph, 5, 1)], Summaries(line.Diagnostics));
    }

    [Fact]
    public void AReplacementKeepsTextThatIsNotValid()
    {
        const string Text = "a\uD800\u0301b\uDC00";
        var line = TextLayout.SingleLine(Text, s_replacing, TestContext.Current.CancellationToken);

        // The mark belongs to the character before it. This font has U+FFFD, which must not appear.
        Assert.Equal(Text, line.Text);
        Assert.Equal([68, 0, 69, 0], line.Runs[0].Glyphs.Select(glyph => glyph.GlyphId));
        Assert.Equal([(TextDiagnosticCode.InvalidText, 1, 2), (TextDiagnosticCode.InvalidText, 4, 1)], Summaries(line.Diagnostics));

        // In a script that the library lacks, each problem has a range of its own.
        var hebrew = TextLayout.SingleLine("\u05D0\uD800\u05D1\u05D2\uDC00\uDC00", s_replacing, TestContext.Current.CancellationToken);
        Assert.Equal([0, 0, 0, 0, 0, 0], hebrew.Runs.SelectMany(run => run.Glyphs).Select(glyph => glyph.GlyphId));
        Assert.Equal(
            [
                (TextDiagnosticCode.UnsupportedScript, 0, 1), (TextDiagnosticCode.InvalidText, 1, 1),
                (TextDiagnosticCode.UnsupportedScript, 2, 2), (TextDiagnosticCode.InvalidText, 4, 1),
                (TextDiagnosticCode.InvalidText, 5, 1),
            ],
            Summaries(hebrew.Diagnostics));
        Assert.Equal(["Hebr", null, "Hebr", null, null], hebrew.Diagnostics.Select(diagnostic => diagnostic.Script));

        // The same character is fine when the caller typed it.
        Assert.Equal(1000, TextLayout.SingleLine("\uFFFD", s_style, TestContext.Current.CancellationToken).Advance);
    }

    [Fact]
    public void AMissingGlyphThatALayoutRuleGivesIsNoticed()
    {
        // The rule turns A into glyph 0.
        var file = Create(500, 400, 400);
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("liga", 0)], Replace(1, 0));
        var face = file.Load();

        Assert.Single(AssertFails(TextDiagnosticCode.MissingGlyph, 1, 1, "BAB", new(face, 1000)));
        var both = AssertFails(TextDiagnosticCode.MissingGlyph, 1, 1, "BA\tB", new(face, 1000));
        Assert.Equal([1, 2], both.Select(diagnostic => diagnostic.Start));

        var line = TextLayout.SingleLine("BAB", new(face, 1000) { UnsupportedText = UnsupportedText.Replace }, TestContext.Current.CancellationToken);
        AssertGlyphs(line, [(2, 400), (0, 500), (2, 400)], [new(0, 1), new(1, 1), new(2, 1)]);
        Assert.Equal([(TextDiagnosticCode.MissingGlyph, 1, 1)], Summaries(line.Diagnostics));
    }

    [Fact]
    public void ALetterIsReplacedWithItsMarkWhenARuleLosesOnlyTheMark()
    {
        // The font has a letter for A, a mark for U+0301 and a rule that turns the mark into glyph 0.
        var file = Create(500, 400, 0);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments(('A', 'A', 1), (0x301, 0x301, 2))));
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("ccmp", 0)], Replace(2, 0));
        var face = file.Load();

        _ = AssertFails(TextDiagnosticCode.MissingGlyph, 1, 2, "AA\u0301A", new(face, 1000));

        var line = TextLayout.SingleLine("AA\u0301A", new(face, 1000) { UnsupportedText = UnsupportedText.Replace }, TestContext.Current.CancellationToken);
        AssertGlyphs(line, [(1, 400), (0, 500), (1, 400)], [new(0, 1), new(1, 2), new(3, 1)]);
        Assert.Equal([(TextDiagnosticCode.MissingGlyph, 1, 2)], Summaries(line.Diagnostics));
    }

    [Fact]
    public void TextThatARuleRemovesIsNotLost()
    {
        // The rule replaces A with no glyphs.
        var file = Create(500, 400, 400);
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("ccmp", 0)], Expand(1, 0));
        var face = file.Load();
        var replacing = new TextStyle(face, 1000) { UnsupportedText = UnsupportedText.Replace };

        Assert.Equal([0, 1], AssertFails(TextDiagnosticCode.MissingGlyph, 0, 1, "AA", new(face, 1000)).Select(problem => problem.Start));
        AssertGlyphs(TextLayout.SingleLine("AA", replacing, TestContext.Current.CancellationToken), [(0, 500), (0, 500)], [new(0, 1), new(1, 1)]);

        // A font can also use such a rule to join letters, so a glyph beside the text covers it.
        AssertGlyphs(TextLayout.SingleLine("BA", new(face, 1000), TestContext.Current.CancellationToken), [(2, 400)], [new(0, 2)]);

        // The box of a replacement never takes in other text.
        AssertGlyphs(TextLayout.SingleLine("\tAB", replacing, TestContext.Current.CancellationToken), [(0, 500), (2, 400)], [new(0, 1), new(1, 2)]);
    }

    [Fact]
    public void AHiddenSlotCannotStandInForARemovedLetter()
    {
        var file = Create(500, 400, 0);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap(
            (3, 1, TrueTypeFile.Segments(('A', 'A', 1), (0x200D, 0x200D, 2))));
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("ccmp", 0)], Expand(1, 0));
        var face = file.Load();

        Assert.Single(AssertFails(TextDiagnosticCode.MissingGlyph, 0, 2, "A\u200D", new(face, 1000)));
        var style = new TextStyle(face, 1000) { UnsupportedText = UnsupportedText.Replace };
        var line = TextLayout.SingleLine("\u200DA", style, TestContext.Current.CancellationToken);
        AssertGlyphs(line, [(2, 0), (0, 500)], [new(0, 1), new(1, 1)]);
        Assert.True(line.Runs[0].Glyphs[0].IsHidden);
        Assert.Equal([(TextDiagnosticCode.MissingGlyph, 1, 1)], Summaries(line.Diagnostics));
    }

    [Fact]
    public void ASelectorWarningFollowsEarlierShapingErrorsAndRequiresASurvivingBase()
    {
        var file = Create(500, 400, 400);
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("liga", 0)], Replace(1, 0));
        var face = file.Load();
        const string Text = "AB\uFE0FA\uFE0F";

        // The rule replaces each A with glyph zero. Only B keeps its base glyph.
        (TextDiagnosticCode, int, int)[] expected =
        [
            (TextDiagnosticCode.MissingGlyph, 0, 1),
            (TextDiagnosticCode.UnsupportedPresentation, 1, 2),
            (TextDiagnosticCode.MissingGlyph, 3, 2),
        ];
        Assert.False(TextLayout.TrySingleLine(Text, new(face, 1000), out _, out var problems));
        Assert.Equal(expected, Summaries(problems));

        var replacing = new TextStyle(face, 1000) { UnsupportedText = UnsupportedText.Replace };
        var line = TextLayout.SingleLine(Text, replacing, TestContext.Current.CancellationToken);
        Assert.Equal(expected, Summaries(line.Diagnostics));
    }

    [Fact]
    public void ASelectorWarningKeepsItsOriginalClusterInsideALigature()
    {
        var file = Create(500, 400, 400, 700);
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("liga", 0)], Join(3, 1, 2));
        var line = TextLayout.SingleLine("AB\uFE0F", new(file.Load(), 1000), TestContext.Current.CancellationToken);

        Assert.Equal(3, line.Runs[0].Glyphs[0].GlyphId);
        Assert.Equal(new TextRange(0, 3), line.Runs[0].TextRanges[0]);
        Assert.Equal([(TextDiagnosticCode.UnsupportedPresentation, 1, 2)], Summaries(line.Diagnostics));
    }

    [Fact]
    public void AnExceptionExplainsTheFailureEvenAfterASelectorWarning()
    {
        var error = Assert.Throws<TypographyException>(() =>
            TextLayout.SingleLine("A\uFE0F\t", s_style, TestContext.Current.CancellationToken));

        Assert.Equal([TextDiagnosticCode.UnsupportedPresentation, TextDiagnosticCode.MissingGlyph],
            error.Diagnostics.Select(diagnostic => diagnostic.Code));
        Assert.Equal(error.Diagnostics[1].Message, error.Message);
    }

    [Fact]
    public void AnInvisibleCharacterThatARuleRemovesIsNoProblem()
    {
        // The rule removes glyph 1, which this font has for A and for the joiner. The joiner's glyph is empty.
        var file = Create(500, 0, 400);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap(
            (3, 1, TrueTypeFile.Segments(('A', 'A', 1), ('B', 'B', 2), (0x200D, 0x200D, 1))));
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("ccmp", 0)], Expand(1, 0));
        var style = new TextStyle(file.Load(), 1000);

        var line = TextLayout.SingleLine("\u200D\u200D", style, TestContext.Current.CancellationToken);
        AssertGlyphs(line, [(1, 0)], [new(0, 2)]);
        Assert.Null(line.InkBounds);
        AssertGlyphs(TextLayout.SingleLine("B\u200D", style, TestContext.Current.CancellationToken), [(2, 400)], [new(0, 2)]);

        // A letter that disappears with a joiner is still a problem.
        Assert.Single(AssertFails(TextDiagnosticCode.MissingGlyph, 0, 2, "A\u200D", style));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFontHasOneLimitForAllTheRunsOfALine(bool isNested)
    {
        // Each A makes 4,096 glyphs, in three steps of 16, or runs a lookup that changes nothing 4,096 times. The limit for
        // a short text is 16,384, so four of them reach it, and no part between two tabs comes near it.
        var file = Create(500, 1);
        file.Tables["GSUB"] = isNested
            ? TableOf([new("latn", null, null, 0)], [new("ccmp", 0)], RunAt([1], [.. Enumerable.Repeat((0, 1), 4096)]), Replace(2, 2))
            : TableOf([new("latn", null, null, 0)], [new("ccmp", 0, 1, 2)], Expand(1, 16), Expand(1, 16), Expand(1, 16));
        var style = new TextStyle(file.Load(), 1000) { UnsupportedText = UnsupportedText.Replace };

        var line = TextLayout.SingleLine("A\tA\tA\tA\t", style, TestContext.Current.CancellationToken);
        Assert.Equal(4 + (isNested ? 4 : 16_384), line.Runs.Sum(run => run.Glyphs.Length));
        _ = AssertFails(TextDiagnosticCode.LimitExceeded, 0, 0, "A\tA\tA\tA\tA", style);
    }

    [Fact]
    public void GlyphsThatARuleRemovesAgainCountTowardsTheLimit()
    {
        // As above, each A makes 4,096 glyphs, and then the last lookup removes them all.
        var file = Create(500, 1);
        file.Tables["GSUB"] = TableOf(
            [new("latn", null, null, 0)], [new("ccmp", 0, 1, 2, 3)], Expand(1, 16), Expand(1, 16), Expand(1, 16), Expand(1, 0));
        var style = new TextStyle(file.Load(), 1000) { UnsupportedText = UnsupportedText.Replace };

        Assert.Equal(8, TextLayout.SingleLine("A\tA\tA\tA\t", style, TestContext.Current.CancellationToken).Diagnostics.Length);
        _ = AssertFails(TextDiagnosticCode.LimitExceeded, 0, 0, "A\tA\tA\tA\tA", style);
        _ = AssertFails(TextDiagnosticCode.LimitExceeded, 0, 0, "AAAAA", style);
    }

    [Fact]
    public void ARuleCanRemoveAGlyphAfterTheLimitIsReached()
    {
        // The first part uses all 16,384 glyphs. The second is longer than what is left, and only gets shorter.
        var file = Create(500, 1, 1, 1);
        file.Tables["GSUB"] = TableOf(
            [new("latn", null, null, 0)], [new("ccmp", 0, 1, 2, 3)],
            Expand(1, 32), Expand(1, 32), Expand(1, 16), Expand(2, 0));
        var style = new TextStyle(file.Load(), 1000) { UnsupportedText = UnsupportedText.Replace };

        var line = TextLayout.SingleLine("A\tBBBC", style, TestContext.Current.CancellationToken);

        Assert.Equal(new TextRange(2, 4), line.Runs[^1].TextRanges[^1]);
    }

    [Theory]
    [InlineData("\u200B", 0)]
    [InlineData("B\u200BB", 1)]
    public void AFontRuleCannotMakeAZeroWidthSpaceVisible(string text, int start)
    {
        ArgumentNullException.ThrowIfNull(text);
        // The zero-width space has glyph 1, which adds nothing. The first font gives it the glyph of B instead, and the
        // second adds 50 to its advance.
        var replaced = Create(500, 0, 400);
        replaced.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("ccmp", 0)], Replace(1, 2));
        var widened = Create(500, 0, 400);
        widened.Tables["GPOS"] = TableOf([new("latn", null, null, 0)], [new("kern", 0)], new Lookup(1, 1, 8, 4, 50, 1, 1, 1));
        foreach (var file in new[] { replaced, widened })
        {
            file.Tables["cmap"] = TrueTypeFile.CharacterMap(
                (3, 1, TrueTypeFile.Segments(('B', 'B', 2), (0x200B, 0x200B, 1))));
            var face = file.Load();

            var line = TextLayout.SingleLine(text, new(face, 1000), TestContext.Current.CancellationToken);
            Assert.True(line.Runs[0].Glyphs[start].IsHidden);
            Assert.Equal(0, line.Runs[0].Glyphs[start].Advance);
            Assert.Equal(400 * (text.Length - 1), line.Advance);
            Assert.Empty(line.Diagnostics);
        }
    }

    [Fact]
    public void AMissingLetterGetsABoxButAZeroWidthSpaceDoesNot()
    {
        // The first rule turns A into glyph 0, and the second gives the zero-width space the glyph of B.
        var file = Create(500, 400, 400, 0);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap(
            (3, 1, TrueTypeFile.Segments(('A', 'B', 1), (0x200B, 0x200B, 3))));
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("ccmp", 0, 1)], Replace(1, 0), Replace(3, 2));

        var line = TextLayout.SingleLine("A\u200BB", new(file.Load(), 1000) { UnsupportedText = UnsupportedText.Replace }, TestContext.Current.CancellationToken);

        AssertGlyphs(line, [(0, 500), (2, 0), (2, 400)], [new(0, 1), new(1, 1), new(2, 1)]);
        Assert.True(line.Runs[0].Glyphs[1].IsHidden);
        Assert.Equal([(TextDiagnosticCode.MissingGlyph, 0, 1)], Summaries(line.Diagnostics));
    }

    [Fact]
    public void TheHeightsArePositiveWhateverTheirSignsInTheFont()
    {
        // HarfBuzz 15.0.0 also takes the size of each number and ignores its sign.
        foreach (var (ascender, descender) in new[] { (800, -200), (800, 200), (-800, 200) })
        {
            var file = Create(500, 500);
            file.Tables["hhea"] = TrueTypeFile.Words([1, 0, ascender, descender, 90, .. new int[12], 2]);
            var line = TextLayout.SingleLine("A", new(file.Load(), 1000), TestContext.Current.CancellationToken);

            Assert.Equal((800, 200), (line.Ascent, line.Descent));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("\t")]
    [InlineData("\u05D0")]
    public void AStyleIsCheckedEvenIfNothingIsShaped(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var unsupported in new[] { UnsupportedText.Reject, UnsupportedText.Replace })
        {
            Assert.Single(AssertFails(
                TextDiagnosticCode.UnsupportedLanguage, 0, text.Length, text, new(s_noto, 12) { Language = "zz", UnsupportedText = unsupported }));
            Assert.Single(AssertFails(
                TextDiagnosticCode.UnsupportedFeature, 0, text.Length, text, new(s_noto, 12) { Features = [new("salt")], UnsupportedText = unsupported }));
        }
    }

    [Fact]
    public void AStyleThatCannotBeFollowedStopsTheLineEvenWithReplacement()
    {
        foreach (var unsupported in new[] { UnsupportedText.Reject, UnsupportedText.Replace })
        {
            _ = AssertFails(TextDiagnosticCode.UnsupportedLanguage, 0, 3, "abc", new(s_noto, 12) { Language = "zz", UnsupportedText = unsupported });
            _ = AssertFails(
                TextDiagnosticCode.UnsupportedFeature, 0, 2, "12", new(s_dejaVu, 12) { Features = [new("tnum")], UnsupportedText = unsupported });
        }
    }

    [Theory]
    [InlineData("\uA7D0")] // A Latin letter that the font lacks
    [InlineData("\uA7D0A")]
    [InlineData("\t")]
    [InlineData("A\u05B0")] // Only the mark has a script that the library lacks.
    public void AFeatureThatTheFontLacksIsReportedEvenIfEveryLetterIsReplaced(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var style = new TextStyle(s_dejaVu, 12) { Features = [new("tnum")], UnsupportedText = UnsupportedText.Replace };

        Assert.Single(AssertFails(TextDiagnosticCode.UnsupportedFeature, 0, text.Length, text, style));

        // The library never shapes Hebrew, so what the font has for it does not matter.
        Assert.Single(TextLayout.SingleLine("\u05D0", style, TestContext.Current.CancellationToken).Diagnostics);
    }

    [Theory]
    [InlineData("\u061F", "Arab")]
    [InlineData("\u064E", "Arab")]
    [InlineData("\u200F", null)]
    [InlineData("\u05D0", "Hebr")]
    [InlineData("\uE000", "Zzzz")] // A private character
    [InlineData("\u0378", "Zzzz")] // An unassigned one
    public void AFeatureDoesNotMatterForTextThatTheLibraryNeverShapes(string character, string? script)
    {
        // The font has the feature for Greek only, and the library asks for the Latin rules for shared characters.
        var file = Create(500, 400);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments((0x3B1, 0x3B1, 1))));
        file.Tables["GSUB"] = TableOf([new("grek", null, null, 0)], [new("tnum", 0)], Replace(1, 1));
        var style = new TextStyle(file.Load(), 1000) { Features = [new("tnum")], UnsupportedText = UnsupportedText.Replace };

        foreach (var text in new[] { character, character + "\u03B1" })
        {
            var line = TextLayout.SingleLine(text, style, TestContext.Current.CancellationToken);

            var diagnostic = Assert.Single(line.Diagnostics);
            Assert.Equal((TextDiagnosticCode.UnsupportedScript, 0, 1), (diagnostic.Code, diagnostic.Start, diagnostic.Length));
            Assert.Equal(script, diagnostic.Script);
            Assert.Equal(text.Length == 1 ? [0] : [0, 1], line.Runs.SelectMany(run => run.Glyphs).Select(glyph => glyph.GlyphId));
        }

        _ = AssertFails(TextDiagnosticCode.UnsupportedFeature, 0, 1, "1", style);
    }

    [Fact]
    public void ALanguageAndFeaturesReachTheShaper()
    {
        var plain = TextLayout.SingleLine("office", s_style, TestContext.Current.CancellationToken);
        var apart = TextLayout.SingleLine("office", new(s_noto, 1000) { Features = [new("liga", 0)] }, TestContext.Current.CancellationToken);

        Assert.Equal(4, plain.Runs[0].Glyphs.Length);
        Assert.Equal(6, apart.Runs[0].Glyphs.Length);

        // Serbian has its own form of this letter.
        var russian = TextLayout.SingleLine("\u0431", new(s_noto, 1000) { Language = "ru" }, TestContext.Current.CancellationToken);
        var serbian = TextLayout.SingleLine("\u0431", new(s_noto, 1000) { Language = "sr" }, TestContext.Current.CancellationToken);
        Assert.NotEqual(russian.Runs[0].Glyphs[0].GlyphId, serbian.Runs[0].Glyphs[0].GlyphId);
    }

    [Fact]
    public void ADamagedGlyphStopsOnlyTheLinesThatUseIt()
    {
        var file = new TrueTypeFile([], TrueTypeFile.Words(0, 0), []);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments(('A', 'B', 1))));
        var style = new TextStyle(file.Load(), 1000);

        Assert.Equal(500, TextLayout.SingleLine("B", style, TestContext.Current.CancellationToken).Advance);
        _ = AssertFails(TextDiagnosticCode.UnsupportedFont, 0, 0, "BA", style);
    }

    [Theory]
    [InlineData(double.MaxValue)]
    [InlineData(1e308)]
    [InlineData(1e-308)]
    [InlineData(double.Epsilon)]
    public void ASizeThatDoubleCannotHoldStopsTheLine(double size)
    {
        // The first two give an advance of more than 1.8e308. The others give font units with few digits, or none.
        _ = AssertFails(TextDiagnosticCode.LimitExceeded, 0, 9, "AV office", new(s_noto, size) { UnsupportedText = UnsupportedText.Replace });
    }

    [Fact]
    public void ALineFitsIfEveryPositionFits()
    {
        // The largest distance is 3,325 font units, which is 1.7e308 here. The offsets of the mark are -110 and 429.
        var line = TextLayout.SingleLine("Wg\u0316", new(s_dejaVu, 1.05e308), TestContext.Current.CancellationToken);

        Assert.True(double.IsFinite(line.Advance));
        Assert.Equal(3325.0 / 2048, line.Advance / 1.05e308, 12);
        _ = AssertFails(TextDiagnosticCode.LimitExceeded, 0, 3, "Wg\u0316", new(s_dejaVu, 1.2e308));
    }

    [Theory]
    [InlineData(1e300)]
    [InlineData(1e-300)]
    public void AnExtremeSizeKeepsItsDigits(double size)
    {
        var line = TextLayout.SingleLine("AV office", new(s_noto, size), TestContext.Current.CancellationToken);

        Assert.Equal(4.054, line.Advance / size, 12);
        Assert.Equal(4.003, line.InkBounds!.Value.Right / size, 12);
        Assert.Equal(-0.765, line.InkBounds.Value.Top / size, 12);
    }

    [Fact]
    public void BothMethodsReportTheSame()
    {
        Assert.False(TextLayout.TrySingleLine("a\tb\u05D0", s_style, out _, out var expected));
        var exception = Assert.Throws<TypographyException>(() => TextLayout.SingleLine("a\tb\u05D0", s_style, TestContext.Current.CancellationToken));

        Assert.Equal(2, expected.Length);
        Assert.Equal(Summaries(expected), Summaries(exception.Diagnostics));
        Assert.Equal(expected[0].Message, exception.Message);

        Assert.True(TextLayout.TrySingleLine("a\tb", s_replacing, out var line, out var replaced));
        Assert.Equal(3, line.Runs[0].Glyphs.Length);
        Assert.Equal(line.Diagnostics, replaced);
        Assert.Single(replaced);
    }

    [Fact]
    public void ATextAndAStyleAreRequired()
    {
        Assert.Equal("text", Assert.Throws<ArgumentNullException>(() => TextLayout.SingleLine(null!, s_style, TestContext.Current.CancellationToken)).ParamName);
        Assert.Equal("style", Assert.Throws<ArgumentNullException>(() => TextLayout.SingleLine("", null!, TestContext.Current.CancellationToken)).ParamName);
        Assert.Throws<ArgumentNullException>(() => TextLayout.TrySingleLine(null!, s_style, out _, out _));
        Assert.Throws<ArgumentNullException>(() => TextLayout.TrySingleLine("", null!, out _, out _));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheMemoryGrowsWithTheTextAndNotWithItsSquare()
    {
        // Four times the text takes four times the bytes. A copy of the whole text for each part of it would take sixteen
        // times as many. This says nothing about work that allocates no memory, such as a scan.
        foreach (var part in new[] { "a\u03B1", "a\t", "a\uD800", "ab", "\u05D0\u05B8", "a\u0301" })
        {
            var line = TextLayout.SingleLine(string.Concat(Enumerable.Repeat(part, 4_096)), s_replacing, TestContext.Current.CancellationToken);
            Assert.Equal(2 * 4_096, line.Text.Length);
            AssertCovers(line);

            Assert.InRange((double)BytesFor(part, 4_096) / BytesFor(part, 1_024), 3, 5);
        }

        static long BytesFor(string part, int count)
        {
            var text = string.Concat(Enumerable.Repeat(part, count));
            return AllocationCounter.Allocated(() => TextLayout.SingleLine(text, s_replacing, TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public void AnyTextGivesAWholeLineOrAReason()
    {
        string[] alphabet =
        [
            "a", "V", "f", "i", "1", " ", ".", "\u00E9", "\u0301", "\u0323", "\u03B1", "\u0436", "\u2212", "\u05D0", "\u0627", "\u0915",
            "\u093F", "\t", "\u00AD", "\u200C", "\u200D", "\u200F", "\uFE0F", "\uD83D", "\uDE00", "\U0001F600", "\uFFFD", "(", ")", "\n",
        ];
        var random = new GeneratedNumbers(111);
        var lines = 0;
        for (var round = 0; round < 3_000; round++)
        {
            var text = string.Concat(Enumerable.Range(0, random.Next(9)).Select(_ => alphabet[random.Next(alphabet.Length)]));
            var hasBreak = text.Contains('\n', StringComparison.Ordinal);
            foreach (var face in new[] { s_noto, s_dejaVu })
            {
                var isLine = TextLayout.TrySingleLine(text, new(face, 1000), out var line, out var problems);
                Assert.Equal(!isLine, line is null);
                Assert.Equal(!isLine, problems.Any(problem => problem.Code != TextDiagnosticCode.UnsupportedPresentation));
                Assert.All(problems, problem => Assert.InRange(problem.Length, 1, text.Length - problem.Start));

                var replacing = new TextStyle(face, 1000) { UnsupportedText = UnsupportedText.Replace };
                Assert.Equal(!hasBreak, TextLayout.TrySingleLine(text, replacing, out var replaced, out _));
                if (replaced is null)
                {
                    continue;
                }

                // The boxes are exactly the ranges that the line lists.
                AssertCovers(replaced);
                var boxes = replaced.Runs.SelectMany(run => run.Glyphs.Zip(run.TextRanges)).Where(pair => pair.First.GlyphId == 0);
                Assert.Equal(
                    replaced.Diagnostics.Where(problem => problem.Code != TextDiagnosticCode.UnsupportedPresentation)
                        .SelectMany(problem => Enumerable.Range(problem.Start, problem.Length)),
                    boxes.SelectMany(pair => Enumerable.Range(pair.Second.Start, pair.Second.Length)));
                Assert.Equal(isLine, replaced.Diagnostics.All(problem => problem.Code == TextDiagnosticCode.UnsupportedPresentation));
                if (line is not null)
                {
                    lines++;
                    AssertSame(line, replaced);
                }
            }
        }

        Assert.InRange(lines, 500, 5_500); // Both outcomes are common.
    }

    [Fact]
    public void ManyThreadsCanSetLinesWithANewFontAtOnce()
    {
        var style = new TextStyle(TestFont.LoadNew("NotoSans-Regular.ttf"), 1000);
        var expected = TextLayout.SingleLine("AV office", s_style, TestContext.Current.CancellationToken);

        Parallel.For(0, 200, _ => AssertSame(expected, TextLayout.SingleLine("AV office", style, TestContext.Current.CancellationToken)));
    }

    // The ranges cover the text from end to end, the glyphs meet, and the advance ends at the last one.
    private static void AssertCovers(TextLine line)
    {
        var end = 0;
        double pen = 0;
        foreach (var run in line.Runs)
        {
            Assert.Equal(run.Glyphs.Length, run.TextRanges.Length);
            var previous = default(TextRange);
            for (var i = 0; i < run.Glyphs.Length; i++)
            {
                Assert.Equal(pen, run.Glyphs[i].OriginX, 6);
                pen = run.Glyphs[i].OriginX + run.Glyphs[i].Advance;
                if (run.TextRanges[i] != previous)
                {
                    previous = run.TextRanges[i];
                    Assert.Equal(end, previous.Start);
                    end += previous.Length;
                }
            }
        }

        Assert.Equal(line.Text.Length, end);
        Assert.Equal(pen, line.Advance, 6);
    }

    private static void AssertSame(TextLine expected, TextLine actual)
    {
        Assert.Equal(expected.Runs.SelectMany(run => run.Glyphs), actual.Runs.SelectMany(run => run.Glyphs));
        Assert.Equal(expected.Runs.SelectMany(run => run.TextRanges), actual.Runs.SelectMany(run => run.TextRanges));
        Assert.Equal((expected.Advance, expected.InkBounds), (actual.Advance, actual.InkBounds));
    }

    private static void AssertGlyphs(TextLine line, (int GlyphId, double Advance)[] glyphs, TextRange[] ranges)
    {
        Assert.Equal(glyphs, line.Runs.SelectMany(run => run.Glyphs).Select(glyph => (glyph.GlyphId, glyph.Advance)));
        Assert.Equal(ranges, line.Runs.SelectMany(run => run.TextRanges));

        // Each glyph starts where the one before it ends.
        double pen = 0;
        foreach (var glyph in line.Runs.SelectMany(run => run.Glyphs))
        {
            Assert.Equal((pen, 0), (glyph.OriginX, glyph.OriginY));
            pen += glyph.Advance;
        }

        Assert.Equal(pen, line.Advance);
    }

    // Checks the glyphs, their places and text, and the ink. A row is an ID, an advance, two offsets and a range.
    private static void AssertPlaced(TextLine line, int[] glyphs, int[] ink)
    {
        var rows = glyphs.Chunk(6).ToArray();
        AssertGlyphs(line, [.. rows.Select(row => (row[0], (double)row[1]))], [.. rows.Select(row => new TextRange(row[4], row[5]))]);
        Assert.Equal(
            rows.Select(row => ((double)row[2], (double)row[3])),
            line.Runs.SelectMany(run => run.Glyphs).Select(glyph => (glyph.OffsetX, 0 - glyph.OffsetY)));
        Assert.Equal(new TextBounds(ink[0], ink[1], ink[2], ink[3]), line.InkBounds);
        AssertCovers(line);
    }

    private static ImmutableArray<TextDiagnostic> AssertFails(TextDiagnosticCode code, int start, int length, string text, TextStyle style)
    {
        Assert.False(TextLayout.TrySingleLine(text, style, out var line, out var diagnostics));
        Assert.Null(line);
        Assert.Contains((code, start, length), Summaries(diagnostics));
        return diagnostics;
    }

    private static IEnumerable<(TextDiagnosticCode Code, int Start, int Length)> Summaries(ImmutableArray<TextDiagnostic> diagnostics)
    {
        return diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Start, diagnostic.Length));
    }
}

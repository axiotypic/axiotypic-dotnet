// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Testing;
using static Axiotypic.Typography.Tests.LayoutFont;
using static Axiotypic.Typography.Tests.TrueTypeFile;

namespace Axiotypic.Typography.Tests;

/// <summary>Checks how a line chooses a font for each part of the text, and what it does with variation selectors.</summary>
/// <remarks>
/// The expected glyphs, advances and ink of the real fonts are from HarfBuzz 15.0.0 and fontTools 4.60.1, which shaped
/// each part in its own font.
/// </remarks>
public class FallbackFaceTests
{
    private const int Heart = 0x2764;
    private const int Smile = 0x1F600;

    private static readonly FontFace s_noto = TestFont.Load("NotoSans-Regular.ttf");
    private static readonly FontFace s_dejaVu = TestFont.Load("DejaVuSans.ttf");
    private static readonly FontFace s_inter = TestFont.Load("Inter-Regular.ttf");

    // A font unit is 1.024 long in Noto Sans and 0.5 in DejaVu Sans.
    private static readonly TextStyle s_style = new(s_noto, 1024) { FallbackFaces = [s_dejaVu] };

    // The F# tests have the same expected values.
    [Fact]
    public void AMinusSignComesFromTheSecondFont()
    {
        var line = TextLayout.SingleLine("\u221212.5 \u00B0C", s_style);

        Assert.Empty(line.Diagnostics);
        AssertRuns(line, (s_dejaVu, [3228], 0, 1), (s_noto, [20, 21, 17, 24, 3, 114, 38], 1, 7));
        Assert.Equal(0.5 * 1716, line.Runs[1].Glyphs[0].OriginX);
        Assert.Equal((0.5 * 1716) + (1.024 * 3304), line.Advance, 9);

        // The minus sign has the left edge, and the digits have the others.
        var ink = line.InkBounds!.Value;
        Assert.Equal(0.5 * 217, ink.Left, 9);
        Assert.Equal(1.024 * -724, ink.Top, 9);
        Assert.Equal((0.5 * 1716) + (1.024 * 3273), ink.Right, 9);
        Assert.Equal(1.024 * 14, ink.Bottom, 9);
    }

    [Fact]
    public void TheInkOfTheSecondFontHasItsOwnScale()
    {
        Assert.Equal(new TextBounds(0.5 * 217, 0.5 * -727, 0.5 * 1499, 0.5 * -557), TextLayout.SingleLine("\u2212", s_style).InkBounds);
    }

    [Fact]
    public void ALineIsAsHighAsTheFontsThatItUses()
    {
        // The first font counts even if it has no glyph in the line. The second counts only if it has one.
        var high = Create(500, 400);
        high.Tables["hhea"] = Words([1, 0, 1500, -100, 0, .. new int[12], 2]);
        high.Tables["cmap"] = CharacterMap((3, 1, Segments(('B', 'B', 1))));
        var style = new TextStyle(Create(500, 400).Load(), 1000) { FallbackFaces = [high.Load()] };
        Assert.Equal((800, 200), HeightsOf(""));
        Assert.Equal((800, 200), HeightsOf("A"));

        high = Create(500, 400);
        high.Tables["hhea"] = Words([1, 0, 1500, -100, 0, .. new int[12], 2]);
        high.Tables["cmap"] = CharacterMap((3, 1, Segments((0x3B1, 0x3B1, 1))));
        style = new TextStyle(style.Face, 1000) { FallbackFaces = [high.Load()] };
        Assert.Equal((800, 200), HeightsOf("A"));
        Assert.Equal((1500, 200), HeightsOf("A\u03B1"));
        Assert.Equal((1500, 200), HeightsOf("\u03B1"));

        (double, double) HeightsOf(string text)
        {
            var line = TextLayout.SingleLine(text, style);
            return (line.Ascent, line.Descent);
        }
    }

    [Fact]
    public void TheFirstFontInTheOrderThatHasTheTextSuppliesIt()
    {
        // All three have the letter, and the last two have the minus sign.
        Assert.Equal([s_inter, s_noto], FacesOf("\u2212A", new(s_noto, 10) { FallbackFaces = [s_inter, s_dejaVu] }));
        Assert.Equal([s_dejaVu, s_noto], FacesOf("\u2212A", new(s_noto, 10) { FallbackFaces = [s_dejaVu, s_inter] }));
        Assert.Equal([s_dejaVu], FacesOf("\u2212A", new(s_dejaVu, 10) { FallbackFaces = [s_noto, s_inter] }));

        // Only the last has this character outside the basic plane.
        Assert.Equal([s_noto, s_dejaVu], FacesOf("A\U0001D538", new(s_noto, 10) { FallbackFaces = [s_inter, s_dejaVu] }));
    }

    [Fact]
    public void ALetterAndItsMarkComeFromOneFont()
    {
        // The first font has the letters. The second has x and the mark, and the third has only the composed letter.
        var letters = FontOf(('e', 1), ('x', 2));
        var marks = FontOf(('x', 1), (0x301, 2));
        var composed = FontOf((0xE9, 1));
        var style = new TextStyle(letters, 1000) { FallbackFaces = [marks, composed] };

        AssertRuns(
            TextLayout.SingleLine("xx\u0301e\u0301e", style),
            (letters, [2], 0, 1), (marks, [1, 2], 1, 2), (composed, [1], 3, 2), (letters, [1], 5, 1));

        // No font has both of these, although each has a glyph somewhere.
        Assert.False(TextLayout.TrySingleLine("e\u0301", new(letters, 1000) { FallbackFaces = [marks] }, out _, out var problems));
        var problem = Assert.Single(problems);
        Assert.Equal((TextDiagnosticCode.MissingGlyph, 0, 2), (problem.Code, problem.Start, problem.Length));
        Assert.Contains("U+0301", problem.Message, StringComparison.Ordinal);
        Assert.Equal([letters, marks], problem.Faces);
    }

    [Theory]
    [InlineData("\u2212\u200D\u2212")]
    [InlineData("\u2212\u200B\u2212")]
    [InlineData("\u2212\u00AD\u200C\u2212")]
    public void AnInvisibleCharacterStaysWithTheTextBeforeIt(string text)
    {
        // Both fonts have a space to stand for it, and it does not go back to the first one.
        var line = TextLayout.SingleLine(text, s_style);

        Assert.Same(s_dejaVu, Assert.Single(line.Runs).Face);
        Assert.Equal(0.5 * 3432, line.Advance);
        AssertCovers(line);
    }

    [Fact]
    public void TextInOneFontIsShapedTogether()
    {
        // The words keep their kerning and ligatures on both sides of the minus sign.
        var line = TextLayout.SingleLine("AV\u2212office", s_style);

        AssertRuns(line, (s_noto, [36, 57], 0, 2), (s_dejaVu, [3228], 2, 1), (s_noto, [82, 1654, 70, 72], 3, 6));
        Assert.Equal(1.024 * 599, line.Runs[0].Glyphs[0].Advance, 9);
        AssertCovers(line);
    }

    [Fact]
    public void AFeatureMustBeInTheFirstFontOnly()
    {
        // DejaVu Sans has no figures of equal width. The digits of Inter get them, and the minus sign is as before.
        var features = ImmutableArray.Create(new FontFeature("tnum"));
        var line = TextLayout.SingleLine("\u22121\u21D01", new(NoMinus(), 2048) { FallbackFaces = [s_dejaVu], Features = features });
        Assert.Equal([3228, 1360], line.Runs.Take(2).Select(run => run.Glyphs[0].GlyphId));
        Assert.Equal((1716, 1328), (line.Runs[0].Glyphs[0].Advance, line.Runs[1].Glyphs[0].Advance));

        // The other way round, the digits would not get them. That is an error whichever font the text needs.
        foreach (var text in new[] { "1", "1\u2212", "\uA7D0" })
        {
            var style = new TextStyle(s_dejaVu, 2048) { FallbackFaces = [s_inter, FontOf((0xA7D0, 1))], Features = features };
            Assert.False(TextLayout.TrySingleLine(text, style, out _, out var problems));
            Assert.Equal(TextDiagnosticCode.UnsupportedFeature, Assert.Single(problems).Code);
        }

        // Inter without its minus sign, so that a second font must supply it.
        static FontFace NoMinus()
        {
            var file = new TrueTypeFile();
            foreach (var tag in new[] { "head", "maxp", "hhea", "hmtx", "loca", "glyf", "GSUB", "GPOS", "GDEF" })
            {
                file.Tables[tag] = s_inter.GetTable(tag)!.Value.ToArray();
            }

            file.Tables["cmap"] = CharacterMap((3, 1, Segments((' ', ' ', 1777), ('1', '1', 1342))));
            return file.Load();
        }
    }

    [Fact]
    public void ACharacterThatNoFontHasGetsTheBoxOfTheFirst()
    {
        Assert.False(TextLayout.TrySingleLine("\u2212\uA7D0A", s_style, out _, out var problems));
        var problem = Assert.Single(problems);
        Assert.Equal((TextDiagnosticCode.MissingGlyph, 1, 1), (problem.Code, problem.Start, problem.Length));
        Assert.Equal([s_noto, s_dejaVu], problem.Faces);

        // The last character is in a script that the library lacks. Its box is the same.
        var line = TextLayout.SingleLine("\u2212\uA7D0\u2212A\u4E00", new(s_noto, 1024) { FallbackFaces = [s_dejaVu], UnsupportedText = UnsupportedText.Replace });
        AssertRuns(
            line, (s_dejaVu, [3228], 0, 1), (s_noto, [0], 1, 1), (s_dejaVu, [3228], 2, 1), (s_noto, [36], 3, 1), (s_noto, [0], 4, 1));
        Assert.Equal(
            [TextDiagnosticCode.MissingGlyph, TextDiagnosticCode.UnsupportedScript], line.Diagnostics.Select(item => item.Code));
        Assert.All(line.Diagnostics, item => Assert.Equal([s_noto, s_dejaVu], item.Faces));
    }

    [Fact]
    public void AGlyphNumberBelongsToTheFontOfItsRun()
    {
        // Both fonts have a glyph 1. The first is a square of 100 units and the second one of 300.
        var small = Square('A', 100);
        var large = Square('B', 300);
        var line = TextLayout.SingleLine("AB", new(small, 1000) { FallbackFaces = [large] });

        AssertRuns(line, (small, [1], 0, 1), (large, [1], 1, 1));
        Assert.Equal(new TextBounds(0, -300, 800, 0), line.InkBounds);

        static FontFace Square(char letter, int side)
        {
            var file = new TrueTypeFile([], Simple([(0, 0, true), (side, 0, true), (side, side, true), (0, side, true)]));
            file.Tables["cmap"] = CharacterMap((3, 1, Segments((letter, letter, 1))));
            return file.Load();
        }
    }

    [Fact]
    public void AFontThatNoTextNeedsIsNotRead()
    {
        // The second font has a damaged table. It matters only when the font sets a part of the text.
        var damaged = Create(500, 400, 410);
        damaged.Tables["GSUB"] = [0];
        damaged.Tables["cmap"] = CharacterMap((3, 1, Segments(('A', 'B', 1))));
        var style = new TextStyle(FontOf(('A', 1)), 1000) { FallbackFaces = [damaged.Load()] };

        Assert.Equal(400, TextLayout.SingleLine("A", style).Advance);
        Assert.False(TextLayout.TrySingleLine("AB", style, out _, out var problems));
        Assert.Equal(TextDiagnosticCode.UnsupportedFont, Assert.Single(problems).Code);
    }

    [Fact]
    public void AFallbackFontThatLacksTheTextIsReadNoFurther()
    {
        // The second font lacks the minus sign, and its rules are damaged. The third font has the sign.
        var damaged = Create(500, 400);
        damaged.Tables["cmap"] = CharacterMap((3, 1, Segments(('A', 'A', 1))));
        damaged.Tables["GSUB"] = [0];
        var style = new TextStyle(s_noto, 1000) { FallbackFaces = [damaged.Load(), s_dejaVu] };

        Assert.Same(s_dejaVu, Assert.Single(TextLayout.SingleLine("\u2212", style).Runs).Face);
    }

    [Fact]
    public void AnInvisibleCharacterAtTheStartGoesWithTheTextAfterIt()
    {
        // The first font has no space, so it cannot hold the place of the character alone.
        var digits = FontOf(('1', 1));

        var line = TextLayout.SingleLine("\u200B\u2212", new(digits, 1000) { FallbackFaces = [s_dejaVu] });

        AssertRuns(line, (s_dejaVu, [3, 3228], 0, 2));
        AssertRuns(TextLayout.SingleLine("\u200B1", new(digits, 1000) { FallbackFaces = [s_dejaVu] }), (digits, [1], 0, 2));
    }

    [Theory]
    [InlineData("\u200C")]
    [InlineData("\u00AD")]
    [InlineData("\u200C\u200C")]
    public void AMarkAfterANonJoinerComesFromTheFontOfItsLetter(string invisible)
    {
        // The first font has no accent. The second one places it 90 units to the left.
        var letters = FontOf((' ', 2), ('x', 1));

        var line = TextLayout.SingleLine("x" + invisible + "\u0301x", new(letters, 2048) { FallbackFaces = [s_dejaVu] });

        Assert.Equal([s_dejaVu, letters], line.Runs.Select(run => run.Face));
        Assert.Equal((690, -90), (line.Runs[0].Glyphs[^1].GlyphId, line.Runs[0].Glyphs[^1].OffsetX));

        // If no font has both, the letter and the accent still come from the ones that have them.
        var accents = FontOf((0x301, 1));
        Assert.Equal([letters, accents, letters], FacesOf("x" + invisible + "\u0301x", new(letters, 10) { FallbackFaces = [accents] }));
    }

    [Fact]
    public void RoundingErrorsDoNotAddUpAlongTheFonts()
    {
        // A third is not exact. With 1000 runs, a sum of scaled advances would be wrong in its last digits.
        const int Count = 500;
        var size = 10.0 / 3;
        var text = string.Concat(Enumerable.Repeat("1\u2212", Count));
        var line = TextLayout.SingleLine(text, new(s_noto, size) { FallbackFaces = [s_dejaVu] });

        Assert.Equal(2 * Count, line.Runs.Length);
        Assert.Equal((size / 1000 * (Count * 572)) + (size / 2048 * (Count * 1716)), line.Advance);
    }

    [Fact]
    public void AFontThatComesAgainChangesNothing()
    {
        var plain = TextLayout.SingleLine("\u221212", s_style);
        var repeated = TextLayout.SingleLine("\u221212", new(s_noto, 1024) { FallbackFaces = [s_noto, s_dejaVu, s_noto, s_dejaVu] });

        Assert.Equal(plain.Runs.Select(run => run.Face), repeated.Runs.Select(run => run.Face));
        Assert.Equal(plain.Runs.SelectMany(run => run.Glyphs), repeated.Runs.SelectMany(run => run.Glyphs));
        Assert.False(TextLayout.TrySingleLine("\uA7D0", new(s_noto, 10) { FallbackFaces = [s_noto, s_dejaVu, s_dejaVu] }, out _, out var problems));
        Assert.Equal([s_noto, s_dejaVu], problems[0].Faces);
    }

    [Fact]
    public void AStyleChecksItsFallbackFonts()
    {
        Assert.Empty(new TextStyle(s_noto, 1).FallbackFaces);
        Assert.Empty(new TextStyle(s_noto, 1) { FallbackFaces = default }.FallbackFaces);
        Assert.Equal([s_inter, s_dejaVu], new TextStyle(s_noto, 1) { FallbackFaces = [s_inter, s_dejaVu] }.FallbackFaces);

        Assert.Throws<ArgumentException>(() => new TextStyle(s_noto, 1) { FallbackFaces = [s_inter, null!] });
        Assert.Equal(32, new TextStyle(s_noto, 1) { FallbackFaces = [.. Enumerable.Repeat(s_inter, 32)] }.FallbackFaces.Length);
        Assert.Throws<ArgumentException>(() => new TextStyle(s_noto, 1) { FallbackFaces = [.. Enumerable.Repeat(s_inter, 33)] });
    }

    [Fact]
    public void ASizeMustSuitEveryFont()
    {
        // The largest em has 16,384 units, so one of them is a subnormal number at this size.
        var file = Create(500, 400);
        file.Tables["head"] = Words([1, 0, 0, 0, 0, 0, 0x5F0F, 0x3CF5, 0, 16_384, .. new int[15], 1, 0]);

        Assert.True(TextLayout.TrySingleLine("1", new(s_noto, 1e-304), out _, out _));
        Assert.False(TextLayout.TrySingleLine("1", new(s_noto, 1e-304) { FallbackFaces = [file.Load()] }, out _, out var problems));
        Assert.Equal(TextDiagnosticCode.LimitExceeded, Assert.Single(problems).Code);
    }

    // Glyph 3 is the space, here without a width.
    [Fact]
    public void ASelectorAfterACharacterWithoutOtherFormsAddsNothing()
    {
        // These are the last two recorded runs of docs/typography-shaping-work.md.
        var noto = TextLayout.SingleLine("A\uFE0FB", new(s_noto, 1000));
        AssertRuns(noto, (s_noto, [36, 3, 37], 0, 3));
        Assert.Equal([639, 0, 650], noto.Runs[0].Glyphs.Select(glyph => glyph.Advance));
        Assert.Equal([new(0, 2), new(0, 2), new(2, 1)], noto.Runs[0].TextRanges);
        Assert.Equal(new TextBounds(0, -717, 1235, 0), noto.InkBounds);

        var dejaVu = TextLayout.SingleLine("A\uFE0FB", new(s_dejaVu, 2048));
        AssertRuns(dejaVu, (s_dejaVu, [36, 3, 37], 0, 3));
        Assert.Equal([1401, 0, 1405], dejaVu.Runs[0].Glyphs.Select(glyph => glyph.Advance));
        Assert.Equal([new(0, 2), new(0, 2), new(2, 1)], dejaVu.Runs[0].TextRanges);
        Assert.Equal(new TextBounds(16, -1493, 2661, 0), dejaVu.InkBounds);
    }

    // HarfBuzz gives the same glyphs for this font. Each is its ID, the start of its text and its advance.
    [Theory]
    [InlineData("A\uFE00", new[] { 1, 0, 400 })] // The font says that the ordinary glyph is right.
    [InlineData("B\uFE00", new[] { 4, 0, 600 })]
    [InlineData("A\uFE0F", new[] { 1, 0, 400, 3, 0, 0 })]
    [InlineData("\u2764\uFE0F", new[] { 5, 0, 610 })]
    [InlineData("\u2764\uFE0E", new[] { 2, 0, 410, 3, 0, 0 })]
    [InlineData("\u2764\U000E0100", new[] { 2, 0, 410 })]
    [InlineData("A\U000E0100", new[] { 6, 0, 620 })]
    [InlineData("\U0001F600\U000E0100", new[] { 4, 0, 600 })] // The font has this one only with the selector.
    [InlineData("AB\uFE00\uFE00A", new[] { 1, 0, 400, 4, 1, 600, 3, 1, 0, 1, 4, 400 })]
    [InlineData("A\u200D\uFE00", new[] { 1, 0, 400, 3, 0, 0, 3, 0, 0 })]
    public void AFontCanHaveAGlyphForACharacterWithItsSelector(string text, int[] glyphs)
    {
        var line = TextLayout.SingleLine(text, new(PairFont(), 1000));

        var rows = glyphs.Chunk(3).ToArray();
        Assert.Equal(rows.Select(row => (row[0], (double)row[2])), line.Runs.SelectMany(run => run.Glyphs).Select(glyph => (glyph.GlyphId, glyph.Advance)));
        Assert.Equal(rows.Select(row => row[1]), line.Runs.SelectMany(run => run.TextRanges).Select(range => range.Start));
        AssertCovers(line);
    }

    [Theory]
    [InlineData("a\u2764\uFE0F", 1, 2)] // A colored heart
    [InlineData("1\uFE0F", 0, 2)] // Digits have an emoji form too.
    [InlineData("0\uFE00", 0, 2)] // A zero with a stroke
    [InlineData("a\U000E0100", 0, 3)]
    public void AFormThatNoFontHasIsReported(string text, int start, int length)
    {
        ArgumentNullException.ThrowIfNull(text);
        var style = new TextStyle(s_noto, 1024) { FallbackFaces = [s_dejaVu] };
        Assert.False(TextLayout.TrySingleLine(text, style, out _, out var problems));
        var problem = Assert.Single(problems);
        Assert.Equal((TextDiagnosticCode.UnsupportedPresentation, start, length), (problem.Code, problem.Start, problem.Length));
        Assert.Equal([s_noto, s_dejaVu], problem.Faces);

        // With replacement, the line shows the ordinary form of the character and no box.
        var replacing = new TextStyle(s_noto, 1024) { FallbackFaces = [s_dejaVu], UnsupportedText = UnsupportedText.Replace };
        var line = TextLayout.SingleLine(text, replacing);
        var selector = text.EnumerateRunes().Last().ToString();
        var plain = TextLayout.SingleLine(text[..^selector.Length], replacing);
        Assert.Equal((TextDiagnosticCode.UnsupportedPresentation, start, length), Assert.Single(line.Diagnostics.Select(item => (item.Code, item.Start, item.Length))));
        Assert.Equal((plain.Advance, plain.InkBounds), (line.Advance, line.InkBounds));
        AssertCovers(line);
    }

    [Fact]
    public void ProblemsKeepTheOrderOfTheText()
    {
        // A rule turns A into glyph 0, which comes to light only when the text is shaped.
        var file = Create(500, 400, 400);
        file.Tables["cmap"] = CharacterMap((3, 1, Segments(('1', '1', 2), ('A', 'A', 1))));
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("liga", 0)], Replace(1, 0));
        var line = TextLayout.SingleLine("A1\uFE0F", new(file.Load(), 1000) { UnsupportedText = UnsupportedText.Replace });

        Assert.Equal(
            [(TextDiagnosticCode.MissingGlyph, 0), (TextDiagnosticCode.UnsupportedPresentation, 1)],
            line.Diagnostics.Select(problem => (problem.Code, problem.Start)));
    }

    [Theory]
    [InlineData("\u2764")]
    [InlineData("\u2764\uFE0E")] // The plain form is what the outline is.
    [InlineData("\uFE0F")] // Nothing to change
    [InlineData("a\u0301\uFE0F")]
    [InlineData("a\u0301\uFE00")] // Neither a mark nor a letter with one has a special form.
    [InlineData("\u00E1\uFE00")]
    public void ASelectorThatAsksForNothingElseIsNoProblem(string text)
    {
        Assert.Empty(TextLayout.SingleLine(text, s_style).Diagnostics);
    }

    [Fact]
    public void AFontWithTheFormIsBetterThanAnEarlierOneWithoutIt()
    {
        var plain = FontOf(('A', 1), ('B', 2), (Heart, 3));
        var pairs = PairFont();
        var style = new TextStyle(plain, 1000) { FallbackFaces = [pairs] };

        AssertRuns(TextLayout.SingleLine("B\uFE00B", style), (pairs, [4], 0, 2), (plain, [2], 2, 1));
        AssertRuns(TextLayout.SingleLine("\u2764\uFE0F\u2764", style), (pairs, [5], 0, 2), (plain, [3], 2, 1));

        // The first font will do if none has the form.
        var replacing = new TextStyle(plain, 1000) { FallbackFaces = [pairs], UnsupportedText = UnsupportedText.Replace };
        var line = TextLayout.SingleLine("B\uFE01\u4E00B\uFE01", replacing);
        Assert.All(line.Runs, run => Assert.Same(plain, run.Face));
        Assert.Equal([0, 2, 3], line.Diagnostics.Select(item => item.Start));

        // A joiner tries the font of the text before it first, but another one can still have the form.
        AssertRuns(TextLayout.SingleLine("A\u200CB\uFE00", style), (plain, [1], 0, 2), (pairs, [4], 2, 2));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheMemoryGrowsWithTheTextAndNotWithItsSquare()
    {
        // Each of these changes font at every character, or finds none.
        var style = new TextStyle(s_noto, 10) { FallbackFaces = [s_inter, s_dejaVu], UnsupportedText = UnsupportedText.Replace };
        foreach (var part in new[] { "1\u2212", "\uA7D0a", "\u2764\uFE0F" })
        {
            Assert.InRange((double)BytesFor(part, 4_096) / BytesFor(part, 1_024), 3, 5);
        }

        long BytesFor(string part, int count)
        {
            var text = string.Concat(Enumerable.Repeat(part, count));
            return AllocationCounter.Allocated(() => TextLayout.SingleLine(text, style));
        }
    }

    [Fact]
    public void AnyTextInTwoFontsGivesAWholeLine()
    {
        string[] alphabet =
        [
            "A", "V", "f", "i", "1", " ", "e\u0301", "\u0301", "\u2212", "\u03B1", "\u05D0", "\t", "\u00AD", "\u200C", "\u200D", "\uFE0E",
            "\uFE0F", "\uFE00", "\u2764", "\U0001F600", "\uD83D", "\uA7D0", "\U0001D538", "\u20E3",
        ];
        var random = new GeneratedNumbers(114);
        for (var round = 0; round < 3_000; round++)
        {
            var text = string.Concat(Enumerable.Range(0, random.Next(9)).Select(_ => alphabet[random.Next(alphabet.Length)]));
            var isLine = TextLayout.TrySingleLine(text, s_style, out var line, out var problems);
            var replaced = TextLayout.SingleLine(
                text, new(s_noto, 1024) { FallbackFaces = [s_dejaVu], UnsupportedText = UnsupportedText.Replace });

            AssertCovers(replaced);
            Assert.Equal(isLine, replaced.Diagnostics.IsEmpty);
            if (problems.All(problem => problem.Code != TextDiagnosticCode.InvalidText))
            {
                // Without replacement, text that is not valid is the only problem that a line reports.
                var (first, other) = (problems.FirstOrDefault(), replaced.Diagnostics.FirstOrDefault());
                Assert.Equal((first?.Code, first?.Start), (other?.Code, other?.Start));
            }

            Assert.Equal(replaced.Diagnostics.Select(problem => problem.Start).Order(), replaced.Diagnostics.Select(problem => problem.Start));
            Assert.All(replaced.Runs.Zip(replaced.Runs.Skip(1)), pair => Assert.True(
                pair.First.Face != pair.Second.Face || pair.First.TextRanges[^1] != pair.Second.TextRanges[0]));
            if (line is not null)
            {
                Assert.Equal(line.Runs.SelectMany(run => run.Glyphs), replaced.Runs.SelectMany(run => run.Glyphs));
            }

            // A box appears exactly where a font lacks something.
            var boxes = replaced.Runs.SelectMany(run => run.Glyphs.Zip(run.TextRanges)).Where(pair => pair.First.GlyphId == 0);
            Assert.Equal(
                replaced.Diagnostics.Where(problem => problem.Code != TextDiagnosticCode.UnsupportedPresentation)
                    .SelectMany(problem => Enumerable.Range(problem.Start, problem.Length)),
                boxes.SelectMany(pair => Enumerable.Range(pair.Second.Start, pair.Second.Length)));
        }
    }

    // Glyphs: 1 A, 2 heart, 3 space, and three that only a selector gives.
    private static FontFace PairFont()
    {
        var file = Create(500, 400, 410, 250, 600, 610, 620);
        file.Tables["cmap"] = CharacterMap(
            (0, 5, Pairs(
                (0xFE00, [('A', 'A')], [('B', 4)]),
                (0xFE0F, [], [(Heart, 5)]),
                (0xE0100, [(Heart, Heart)], [('A', 6), (Smile, 4)]))),
            (3, 10, Groups((' ', ' ', 3), ('A', 'B', 1), (Heart, Heart, 2))));
        return file.Load();
    }

    // Makes a font with the given characters. Every glyph is 400 wide and has no outline.
    private static FontFace FontOf(params (int Scalar, int Glyph)[] characters)
    {
        var file = Create([500, .. characters.Select(_ => 400)]);
        file.Tables["cmap"] = CharacterMap((3, 1, Segments([.. characters.Select(item => (item.Scalar, item.Scalar, item.Glyph))])));
        return file.Load();
    }

    private static IEnumerable<FontFace> FacesOf(string text, TextStyle style)
    {
        return TextLayout.SingleLine(text, style).Runs.Select(run => run.Face);
    }

    private static void AssertRuns(TextLine line, params (FontFace Face, int[] Glyphs, int Start, int Length)[] expected)
    {
        Assert.Equal(expected.Select(run => run.Face), line.Runs.Select(run => run.Face));
        Assert.Equal(expected.Select(run => run.Glyphs), line.Runs.Select(run => run.Glyphs.Select(glyph => glyph.GlyphId).ToArray()));
        Assert.Equal(
            expected.Select(run => (run.Start, run.Length)),
            line.Runs.Select(run => (run.TextRanges[0].Start, run.TextRanges[^1].Start + run.TextRanges[^1].Length - run.TextRanges[0].Start)));
        AssertCovers(line);
    }

    // The ranges cover the text from end to end, and each glyph starts where the one before it ends.
    private static void AssertCovers(TextLine line)
    {
        var end = 0;
        double pen = 0;
        foreach (var range in line.Runs.SelectMany(run => run.TextRanges).Distinct())
        {
            Assert.Equal(end, range.Start);
            end += range.Length;
        }

        foreach (var glyph in line.Runs.SelectMany(run => run.Glyphs))
        {
            Assert.Equal(pen, glyph.OriginX, 6);
            pen = glyph.OriginX + glyph.Advance;
        }

        Assert.Equal(line.Text.Length, end);
        Assert.Equal(pen, line.Advance, 6);
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro;
using Axiotypic.Typography.Internal.Unicode;
using static Axiotypic.Typography.Tests.LayoutFont;

namespace Axiotypic.Typography.Tests;

/// <summary>
/// Checks joiners, soft hyphens and other characters that draw nothing. They add no ink and no width, and a font can
/// still have a rule for one.
/// </summary>
/// <remarks>The expected glyphs and positions are from HarfBuzz 15.0.0, which shaped the same fonts.</remarks>
public class InvisibleCharacterTests
{
    // The glyphs of the made-up font. The four invisible ones have widths, which no line may show.
    private const int A = 1;
    private const int B = 2;
    private const int Space = 3;
    private const int Joiner = 5;
    private const int Hyphen = 6;
    private const int Ligature = 8;
    private const int Other = 9;

    private static readonly Dictionary<string, Lookup[]> s_rules = new()
    {
        ["joins A and B"] = [Join(Ligature, A, B)],
        ["joins A, B and A"] = [Join(Ligature, A, B, A)],
        ["joins a joiner and B"] = [Join(Ligature, Joiner, B)],
        ["joins A, a joiner and B"] = [Join(Ligature, A, Joiner, B)],
        ["doubles a joiner"] = [Expand(Joiner, 2)],
        ["replaces a joiner"] = [Replace(Joiner, Other)],
        ["replaces A in the sequence A B"] = [RunAt([A, B], (0, 1)), Replace(A, Other)],
        ["replaces A in the sequence A, joiner, B"] = [RunAt([A, Joiner, B], (0, 1)), Replace(A, Other)],
        ["replaces A before B"] = [RunBeside(null, A, B, 1), Replace(A, Other)],
        ["replaces A before a joiner"] = [RunBeside(null, A, Joiner, 1), Replace(A, Other)],
        ["replaces B after A"] = [RunBeside(A, B, null, 1), Replace(B, Other)],
    };

    // Each glyph is its ID, the start of its text and its advance. The font also moves B closer to A by 80. A rule can
    // name a joiner. If it does not, it passes over one, and a non-joiner stops only a rule that would change both letters.
    [Theory]
    [InlineData("joins A and B", "AB", new[] { 8, 0, 700 })]
    [InlineData("joins A and B", "A\u200DB", new[] { 8, 0, 700, 3, 0, 0 })]
    [InlineData("joins A and B", "A\u200CB", new[] { 1, 0, 320, 3, 1, 0, 2, 2, 410 })]
    [InlineData("joins A and B", "A\u00ADB", new[] { 8, 0, 700, 3, 0, 0 })]
    [InlineData("joins A and B", "A\u200BB", new[] { 8, 0, 700, 3, 0, 0 })]
    [InlineData("joins A and B", "A\u200D\u00ADB", new[] { 8, 0, 700, 3, 0, 0, 3, 0, 0 })]
    [InlineData("joins A and B", "AB\u200CA", new[] { 8, 0, 700, 3, 2, 0, 1, 3, 400 })]
    [InlineData("joins A, B and A", "A\u200DB\u00ADA", new[] { 8, 0, 700, 3, 0, 0, 3, 0, 0 })]
    [InlineData("joins a joiner and B", "\u200DB", new[] { 8, 0, 700 })]
    [InlineData("joins A, a joiner and B", "AB", new[] { 1, 0, 320, 2, 1, 410 })]
    [InlineData("joins A, a joiner and B", "A\u200DB", new[] { 8, 0, 700 })]
    [InlineData("joins A, a joiner and B", "A\u200CB", new[] { 1, 0, 320, 3, 1, 0, 2, 2, 410 })]
    [InlineData("joins A, a joiner and B", "A\u200D\u00ADB", new[] { 8, 0, 700, 3, 0, 0 })]
    [InlineData("doubles a joiner", "A\u200DB", new[] { 1, 0, 400, 5, 0, 91, 5, 0, 91, 2, 2, 410 })]
    [InlineData("replaces a joiner", "A\u200DB", new[] { 1, 0, 400, 9, 0, 420, 2, 2, 410 })]
    [InlineData("replaces a joiner", "A\u200CB", new[] { 1, 0, 320, 3, 1, 0, 2, 2, 410 })]
    [InlineData("replaces A in the sequence A B", "A\u200DB", new[] { 9, 0, 420, 3, 0, 0, 2, 2, 410 })]
    [InlineData("replaces A in the sequence A B", "A\u200CB", new[] { 1, 0, 320, 3, 1, 0, 2, 2, 410 })]
    [InlineData("replaces A in the sequence A B", "A\u200BB", new[] { 9, 0, 420, 3, 1, 0, 2, 2, 410 })]
    [InlineData("replaces A in the sequence A, joiner, B", "AB", new[] { 1, 0, 320, 2, 1, 410 })]
    [InlineData("replaces A in the sequence A, joiner, B", "A\u200DB", new[] { 9, 0, 420, 3, 0, 0, 2, 2, 410 })]
    [InlineData("replaces A in the sequence A, joiner, B", "A\u00ADB", new[] { 1, 0, 320, 3, 1, 0, 2, 2, 410 })]
    [InlineData("replaces A before B", "A\u200DB", new[] { 9, 0, 420, 3, 0, 0, 2, 2, 410 })]
    [InlineData("replaces A before B", "A\u200CB", new[] { 9, 0, 420, 3, 1, 0, 2, 2, 410 })]
    [InlineData("replaces A before a joiner", "AB", new[] { 1, 0, 320, 2, 1, 410 })]
    [InlineData("replaces A before a joiner", "A\u200DB", new[] { 9, 0, 420, 3, 0, 0, 2, 2, 410 })]
    [InlineData("replaces A before a joiner", "A\u200CB", new[] { 1, 0, 320, 3, 1, 0, 2, 2, 410 })]
    [InlineData("replaces B after A", "A\u200DB", new[] { 1, 0, 400, 3, 0, 0, 9, 2, 420 })]
    [InlineData("replaces B after A", "A\u200CB", new[] { 1, 0, 400, 3, 1, 0, 9, 2, 420 })]
    public void ARuleSeesAnInvisibleCharacterOnlyWhenItNamesIt(string rule, string text, int[] glyphs)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var line = TextLayout.SingleLine(text, new(FontWith(s_rules[rule]).Load(), 1000));

        AssertGlyphs(line, glyphs);
        Assert.Null(line.InkBounds);
    }

    [Theory]
    [InlineData("\u00AD")]
    [InlineData("\u200B")]
    [InlineData("\u200C")]
    [InlineData("\u200D")]
    [InlineData("\u2060")]
    [InlineData("\uFEFF")]
    [InlineData("\u034F")]
    [InlineData("\u200D\u00AD\u200B\u200C")]
    public void LettersKernAcrossAnInvisibleCharacter(string invisible)
    {
        ArgumentNullException.ThrowIfNull(invisible);
        foreach (var name in new[] { "NotoSans-Regular.ttf", "DejaVuSans.ttf", "Inter-Regular.ttf" })
        {
            var face = TestFont.Load(name);
            var style = new TextStyle(face, face.UnitsPerEm);
            var plain = TextLayout.SingleLine("AV", style);
            var line = TextLayout.SingleLine("A" + invisible + "V", style);

            Assert.NotEqual(face.GetAdvance(face.GetGlyphId('A')), plain.Runs[0].Glyphs[0].Advance);
            Assert.Equal((plain.Advance, plain.InkBounds), (line.Advance, line.InkBounds));
            Assert.Equal(plain.Runs[0].Glyphs, line.Runs[0].Glyphs.Where(glyph => glyph.GlyphId != face.GetGlyphId(' ')));
            Assert.Equal(invisible.Length + 2, line.Runs[0].Glyphs.Length);
        }
    }

    // Lines decline Arabic so far, but the shaper handles it. Glyphs are from right to left in the text.
    [Theory]
    [InlineData("\u0628", new[] { 100 })] // Beh alone
    [InlineData("\u0628\u200D", new[] { 3, 102 })] // Its first form, because it joins to the left
    [InlineData("\u200D\u0628", new[] { 101, 3 })] // Its last form
    [InlineData("\u0628\u200C\u0628", new[] { 100, 3, 100 })] // Two letters kept apart
    [InlineData("\u0628\u200D\u0628", new[] { 101, 3, 102 })]
    [InlineData("\u0644\u0627", new[] { 704 })] // Lam and alef have a ligature
    [InlineData("\u0644\u200D\u0627", new[] { 47, 3, 668 })] // They join without it
    [InlineData("\u0644\u200C\u0627", new[] { 46, 3, 666 })]
    public void AJoinerChoosesTheFormOfAnArabicLetter(string text, int[] glyphs)
    {
        ArgumentNullException.ThrowIfNull(text);
        var buffer = new ShapeBuffer { Direction = ShapeDirection.RightToLeft };
        buffer.AddText(text);
        var style = new TextStyle(TestFont.Load("NotoSansArabic-Regular.ttf"), 1000);

        var shaped = RunShaper.Shape(style, new ScriptRun(new(0, text.Length), "Arab"), buffer);

        Assert.Equal(glyphs, shaped.Select(glyph => glyph.GlyphId));
        Assert.All(shaped.Where(glyph => glyph.GlyphId == 3), glyph => Assert.Equal((0, 0), (glyph.Advance, glyph.OffsetX)));
    }

    [Theory]
    [InlineData("\u00AD")]
    [InlineData("\u200B")]
    [InlineData("\u200D")]
    public void ALongRunOfInvisibleCharactersStaysWithinTheLimits(string invisible)
    {
        // If each character looked past all the ones after it, this would need 200 million comparisons for one rule.
        ArgumentNullException.ThrowIfNull(invisible);
        const int Count = 40_000;
        var text = "A" + string.Concat(Enumerable.Repeat(invisible, Count)) + "V";
        foreach (var name in new[] { "NotoSans-Regular.ttf", "DejaVuSans.ttf", "Inter-Regular.ttf" })
        {
            var face = TestFont.Load(name);
            var line = TextLayout.SingleLine(text, new(face, face.UnitsPerEm));

            Assert.Equal(Count + 2, Assert.Single(line.Runs).Glyphs.Length);
            Assert.Equal(TextLayout.SingleLine("AV", new(face, face.UnitsPerEm)).Advance, line.Advance);
        }
    }

    [Theory]
    [InlineData("joins the hyphen and B")]
    [InlineData("changes the hyphen before B")]
    [InlineData("changes the hyphen after B")]
    public void ARuleThatStartsAtEachInvisibleCharacterStaysWithinTheLimits(string rule)
    {
        // Glyph 6 is the soft hyphen, which this rule names. Each one looks for a B past all the others.
        const int Count = 40_000;
        Lookup[] lookups = rule switch
        {
            "joins the hyphen and B" => [Join(Ligature, Hyphen, B)],
            "changes the hyphen before B" => [RunBeside(null, Hyphen, B, 1), Replace(Hyphen, Other)],
            _ => [RunBeside(B, Hyphen, null, 1), Replace(Hyphen, Other)],
        };
        var line = TextLayout.SingleLine("A" + new string('\u00AD', Count) + "A", new(FontWith(lookups).Load(), 1000));

        Assert.Equal(Count + 2, Assert.Single(line.Runs).Glyphs.Length);
        Assert.Equal(800, line.Advance);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(0)]
    public void ARuleCanChangeEachGlyphOfALongRun(int copies)
    {
        // Every hyphen has a B after it, past the other hyphens. The rule puts copies in its place, which are visible.
        const int Count = 40_000;
        var face = FontWith(RunBeside(null, Hyphen, B, 1), Expand(Hyphen, copies)).Load();
        var buffer = new ShapeBuffer();
        buffer.AddText("A" + new string('\u00AD', Count) + "B");

        var glyphs = RunShaper.Shape(new TextStyle(face, 1000), new ScriptRun(new(0, Count + 2), "Latn"), buffer);

        Assert.Equal([A, .. Enumerable.Repeat(Hyphen, copies * Count), B], glyphs.Select(glyph => glyph.GlyphId));
    }

    [Fact]
    public void ARuleFindsItsGlyphPastALongRunOfInvisibleCharacters()
    {
        // Each search after the first can use its result, until the last hyphen joins the B.
        var hyphens = new string('\u00AD', 100);
        var joined = TextLayout.SingleLine(hyphens + "AB" + hyphens + "B", new(FontWith(Join(Ligature, Hyphen, B)).Load(), 1000));
        var after = TextLayout.SingleLine(
            "B" + hyphens + "A", new(FontWith(RunBeside(B, A, null, 1), Replace(A, Other)).Load(), 1000));

        Assert.Equal([.. Enumerable.Repeat(Space, 100), A, B, Ligature, .. Enumerable.Repeat(Space, 99)], GlyphsOf(joined));
        Assert.Equal([B, .. Enumerable.Repeat(Space, 100), Other], GlyphsOf(after));

        static IEnumerable<int> GlyphsOf(TextLine line)
        {
            return Assert.Single(line.Runs).Glyphs.Select(glyph => glyph.GlyphId);
        }
    }

    [Fact]
    public void AnAccentIsPlacedAcrossANonJoinerButNotAcrossAJoiner()
    {
        // The features that place marks see a joiner, in HarfBuzz too.
        var style = new TextStyle(TestFont.Load("DejaVuSans.ttf"), 2048);

        var apart = Assert.Single(TextLayout.SingleLine("x\u200C\u0301", style).Runs).Glyphs;
        Assert.Equal((690, 1212, -90), (apart[2].GlyphId, apart[2].OriginX, apart[2].OffsetX));
        var joined = Assert.Single(TextLayout.SingleLine("x\u200D\u0301", style).Runs).Glyphs;
        Assert.Equal((690, 1212, 0), (joined[2].GlyphId, joined[2].OriginX, joined[2].OffsetX));
    }

    [Fact]
    public void TheWidthThatAFontGivesAnInvisibleCharacterDoesNotMoveAnAccent()
    {
        // This font gives the soft hyphen a width. The accent belongs 529 + 6 units after the start of the x.
        var line = TextLayout.SingleLine("x\u00AD\u0301", new(TestFont.Load("NotoSans-Regular.ttf"), 1000));
        var accent = Assert.Single(line.Runs).Glyphs[2];

        Assert.Equal((2663, 529, 6), (accent.GlyphId, accent.OriginX, accent.OffsetX));
    }

    [Fact]
    public void ARuleThatMovesAnInvisibleCharacterHasNoEffect()
    {
        // Position type 1 moves glyph 6, the soft hyphen, 30 units to the right.
        var file = FontWith(s_rules["joins A, B and A"]);
        file.Tables["GPOS"] = TableOf([new("latn", null, null, 0)], [new("kern", 0)], new Lookup(1, 1, 8, 1, 30, 1, 1, 6));
        var line = TextLayout.SingleLine("A\u00ADB", new(file.Load(), 1000));

        AssertGlyphs(line, [1, 0, 400, 3, 1, 0, 2, 2, 410]);
        Assert.All(line.Runs[0].Glyphs, glyph => Assert.Equal(0, glyph.OffsetX));
    }

    [Fact]
    public void ARuleThatIgnoresMarksStillSeesAnInvisibleMark()
    {
        // Without glyph classes in the font, they come from Unicode, where a variation selector is a mark. The rule joins
        // the letter and the selector, and its flag tells it to ignore marks.
        var rules = MadeUpFont.LayoutTableOf((4, [1, 8, 1, 14, 1, 1, 1, 1, 4, 3, 2, 2]));
        rules[21] = 8;
        var font = new MadeUpFont(new Dictionary<uint, ushort> { ['a'] = 1, ['\uFE00'] = 2, ['\u0301'] = 2 }, [500], rules);

        Assert.Equal([3u], Shape(font, "a\uFE00").GlyphIds);
        Assert.Equal([1u, 2u], Shape(font, "a\u0301").GlyphIds);
    }

    [Fact]
    public void AGraphemeJoinerCountsOnlyWhereItSeparatesMarks()
    {
        // Between letters it does not stop a ligature. Between an acute and a dot below it keeps their order, so a
        // substitution must see it.
        var noto = new TextStyle(TestFont.Load("NotoSans-Regular.ttf"), 1000);
        AssertGlyphs(TextLayout.SingleLine("f\u034Fi", noto), [1652, 0, 602, 3, 0, 0]);

        var glyphs = new Dictionary<uint, ushort> { ['e'] = 1, ['\u0301'] = 2, ['\u0323'] = 3, ['\u034F'] = 4, [' '] = 5, ['\u00E9'] = 6 };
        var font = new MadeUpFont(glyphs, [500], MadeUpFont.LayoutTableOf((4, [1, 8, 1, 14, 1, 1, 2, 1, 4, 7, 2, 3])));
        Assert.Equal([1u, 2u, 5u, 3u], Shape(font, "e\u0301\u034F\u0323").GlyphIds);
        Assert.Equal([1u, 2u, 5u, 2u], Shape(font, "e\u0301\u034F\u0301").GlyphIds);

        // The acute can be part of a composed letter. Without marks out of order, the rule for the two letters applies.
        var composed = new MadeUpFont(glyphs, [500], MadeUpFont.LayoutTableOf((4, [1, 8, 1, 14, 1, 1, 6, 1, 4, 7, 2, 3])));
        Assert.Equal([6u, 5u, 3u], Shape(composed, "\u00E9\u034F\u0323").GlyphIds);
        var letter = new MadeUpFont(glyphs, [500], MadeUpFont.LayoutTableOf((4, [1, 8, 1, 14, 1, 1, 1, 1, 4, 7, 2, 3])));
        Assert.Equal([7u, 5u], Shape(letter, "e\u034F\u0323").GlyphIds);
    }

    [Fact]
    public void AFontWithoutASpaceDropsTheGlyphAndKeepsTheText()
    {
        // The letters have widths and no outline. This font has a glyph for A and B only.
        var style = new TextStyle(Create(500, 400, 410).Load(), 1000);

        AssertGlyphs(TextLayout.SingleLine("A\u00ADB", style), [1, 0, 400, 2, 2, 410]);
        AssertGlyphs(TextLayout.SingleLine("\u200BA", style), [1, 0, 400]);

        // Nothing can hold the place of this one.
        Assert.False(TextLayout.TrySingleLine("\u200B", style, out _, out var problems));
        Assert.Equal((TextDiagnosticCode.MissingGlyph, 0, 1), (problems[0].Code, problems[0].Start, problems[0].Length));
    }

    [Fact]
    public void ASpaceThatDrawsSomethingIsNotUsedAsABlank()
    {
        var box = TrueTypeFile.Simple([(0, 0, true), (100, 0, true), (100, 100, true)]);
        var file = new TrueTypeFile([], [], box);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments((' ', ' ', 2), ('A', 'A', 1))));

        var line = TextLayout.SingleLine("A\u200B", new(file.Load(), 1000));

        AssertGlyphs(line, [1, 0, 500]);
        Assert.Null(line.InkBounds);
    }

    [Fact]
    public void ALineOfOnlyInvisibleCharactersHasNoWidth()
    {
        var line = TextLayout.SingleLine("\u200B\u00AD\u200C", new(TestFont.Load("DejaVuSans.ttf"), 2048));

        AssertGlyphs(line, [3, 0, 0, 3, 1, 0, 3, 2, 0]);
        Assert.Equal(0, line.Advance);
        Assert.Null(line.InkBounds);
    }

    // Checks the glyphs, and that their ranges cover the text from end to end.
    private static void AssertGlyphs(TextLine line, int[] glyphs)
    {
        var rows = glyphs.Chunk(3).ToArray();
        var run = Assert.Single(line.Runs);
        Assert.Equal(rows.Select(row => (row[0], (double)row[2])), run.Glyphs.Select(glyph => (glyph.GlyphId, glyph.Advance)));
        Assert.Equal(rows.Sum(row => row[2]), line.Advance);

        var starts = rows.Select(row => row[1]).Append(line.Text.Length).ToArray();
        Assert.Equal(rows.Select(row => new TextRange(row[1], starts.First(start => start > row[1]) - row[1])), run.TextRanges);
    }

    private static ShapeBuffer Shape(ShapingFont font, string text)
    {
        var buffer = new ShapeBuffer();
        buffer.AddText(text);
        Shaper.Shape(font, new(new("latn"), [new(0, 1)], [], []), buffer);
        return buffer;
    }

    private static TrueTypeFile FontWith(params Lookup[] lookups)
    {
        var file = Create(500, 400, 410, 250, 90, 91, 92, 93, 700, 420);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments(
            (' ', ' ', Space), ('A', 'B', A), (0xAD, 0xAD, 6), (0x200B, 0x200B, 7), (0x200C, 0x200D, 4))));
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("liga", 0)], lookups);
        file.Tables["GPOS"] = TableOf([new("latn", null, null, 0)], [new("kern", 0)], AddToPair(A, B, -80));
        return file;
    }
}

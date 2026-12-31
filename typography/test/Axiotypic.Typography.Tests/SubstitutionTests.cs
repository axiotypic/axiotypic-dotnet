// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro;
using static Axiotypic.Typography.Tests.LayoutFont;

namespace Axiotypic.Typography.Tests;

/// <summary>
/// Checks lookups that run others, and the class of a new glyph. The letter A is glyph 1, B is glyph 2, and so on. The
/// acute accent is glyph 27. The reference glyphs and widths come from HarfBuzz 15. The deletion cases check
/// empty substitutions, and the nested flag case follows the OpenType lookup table rules.
/// </summary>
public class SubstitutionTests
{
    [Theory]
    [InlineData("ABC", new[] { 30 })]
    [InlineData("ZABCZABC", new[] { 26, 30, 26, 30 })]
    public void ANestedLigatureCanTakeGlyphsAfterTheSequence(string text, int[] expected)
    {
        // The context is only glyph 1, and the ligature takes the two glyphs after it as well.
        Assert.Equal(expected, Glyphs(text, RunAt([1], (0, 1)), Join(30, 1, 2, 3)));
    }

    [Theory]
    [InlineData(1, new[] { 30, 29 })]
    [InlineData(2, new[] { 30, 3 })]
    public void APlaceCountsInTheSequenceThatALigatureLeft(int place, int[] expected)
    {
        // The first record joins A and B, so C moves from place 2 to place 1.
        Assert.Equal(expected, Glyphs("ABC", RunAt([1, 2, 3], (0, 1), (place, 2)), Join(30, 1, 2), Replace(3, 29)));
    }

    [Fact]
    public void ANestedLookupFiltersItsTargetWithItsOwnFlags()
    {
        // The context includes the acute. Only the nested lookup ignores marks.
        // https://learn.microsoft.com/typography/opentype/spec/chapter2#lookup-table
        var context = RunAt([1, 27], (1, 1));
        var replace = Replace(27, 29);

        Assert.Equal([1, 29], Glyphs("A\u0301", context, replace));
        Assert.Equal([1, 27], Glyphs("A\u0301", context, replace with { Flags = 8 }));
    }

    [Fact]
    public void DeletingTheLastInputDoesNotExposeTheFollowingGlyphToAnotherAction()
    {
        // Both actions target A. Once it is gone, neither action can reach B outside the match.
        Assert.Equal([2], Glyphs("AB", RunAt([1], (0, 1), (0, 2)), Expand(1, 0), Replace(2, 29)));
    }

    [Fact]
    public void DeletingAnInputKeepsThePositionsOfTheOtherMatchedGlyphs()
    {
        // IgnoreMarks skips the accent. After removing A, B is input zero even though it follows the accent.
        var context = RunAt([1, 2], (0, 1), (0, 2)) with { Flags = 8 };
        Assert.Equal([27, 29], Glyphs("A\u0301B", context, Expand(1, 0), Replace(2, 29)));
    }

    [Fact]
    public void AJoinedMarkThatTheContextSkippedDoesNotRemoveAnotherInput()
    {
        // The context matched A and B. Only the ligature includes the accent.
        var context = RunAt([1, 2], (0, 1), (1, 2)) with { Flags = 8 };
        Assert.Equal([30, 29], Glyphs("A\u0301B", context, Join(30, 1, 27), Replace(2, 29)));
    }

    [Fact]
    public void ADeletionInsideAnotherContextKeepsTheOuterMatch()
    {
        // Both contexts skip the mark. The inner one deletes A, leaving B as the first input of the outer one.
        var outer = RunAt([1, 2], (0, 1), (0, 3)) with { Flags = 8 };
        var inner = RunAt([1, 2], (0, 2)) with { Flags = 8 };
        Assert.Equal([27, 29], Glyphs("A\u0301B", outer, inner, Expand(1, 0), Replace(2, 29)));
    }

    [Fact]
    public void AnExpansionInsideAnotherContextAddsInputsWhereItHappened()
    {
        // B expands after the skipped mark. The first copy of B is still the second input.
        var outer = RunAt([1, 2], (0, 1), (1, 3)) with { Flags = 8 };
        var inner = RunAt([1, 2], (1, 2)) with { Flags = 8 };
        Assert.Equal([1, 27, 29, 2], Glyphs("A\u0301B", outer, inner, Expand(2, 2), Replace(2, 29)));
    }

    [Fact]
    public void TheOuterInputsCanMoveEvenWhenTheLengthStaysTheSame()
    {
        // Removing A and doubling B leaves three glyphs. The accent is now before both inputs.
        var outer = RunAt([1, 2], (0, 1), (0, 4)) with { Flags = 8 };
        var inner = RunAt([1, 2], (0, 2), (0, 3)) with { Flags = 8 };
        Assert.Equal([27, 29, 2], Glyphs("A\u0301B", outer, inner, Expand(1, 0), Expand(2, 2), Replace(2, 29)));
    }

    [Fact]
    public void APlaceCountsTheGlyphsThatALookupAdded()
    {
        // The first record turns glyph 1 into 1 and 24, so place 1 has the new glyph.
        var add = new Lookup(2, 1, 8, 1, 14, 1, 1, 1, 2, 1, 24);

        Assert.Equal([1, 25, 2, 3], Glyphs("ABC", RunAt([1, 2, 3], (0, 1), (1, 2)), add, Replace(24, 25)));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void SkippedRulesStillCountTowardTheWorkLimit(int type)
    {
        // Each nested lookup scans 4,096 absent ligatures or contextual rules without comparing a glyph.
        var rules = new Lookup(type, [1, 8, 1, 14, 1, 1, 1, 4096, .. new int[4096]]);
        var repeat = RunAt([1], [.. Enumerable.Repeat((0, 1), 257)]);

        var exception = Assert.Throws<TypographyException>(() => Glyphs("A", repeat, rules));

        Assert.Equal(TextDiagnosticCode.LimitExceeded, Assert.Single(exception.Diagnostics).Code);
    }

    [Fact]
    public void ASequenceThatGrowsPastTheLimitIsUnsupported()
    {
        // Each record adds 31 glyphs, so the third makes a sequence of 94. The limit is 64.
        var multiply = new Lookup(2, [1, 8, 1, 14, 1, 1, 1, 32, .. Enumerable.Repeat(1, 32)]);

        var exception = Assert.Throws<TypographyException>(
            () => Glyphs("A", RunAt([1], (0, 1), (0, 1), (0, 1)), multiply));

        var diagnostic = Assert.Single(exception.Diagnostics);
        Assert.Equal(TextDiagnosticCode.UnsupportedLookup, diagnostic.Code);
        Assert.Contains("makes a sequence of 94 glyphs", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongSequenceIsUnsupportedOnlyIfItMatches()
    {
        var sixtyFour = Enumerable.Repeat(1, 64).ToArray();
        var lookup = Replace(1, 29);

        // Each rule needs more than 64 glyphs, and then its first, last or no glyph differs.
        Assert.Equal([1], Glyphs(new string('A', 65), RunAt([1, .. Enumerable.Repeat(2, 64)], (0, 1)), lookup).Distinct());
        Assert.Equal([1], Glyphs(new string('A', 66), RunAt([1, .. sixtyFour, 2], (0, 1)), lookup).Distinct());
        AssertUnsupported("depends on a sequence of 65 glyphs", RunAt([1, .. sixtyFour], (0, 1)), lookup);
        Assert.Equal(29, Glyphs(new string('A', 64), RunAt(sixtyFour, (0, 1)), lookup)[0]);

        // The same holds for a ligature, which can have 16 glyphs.
        Assert.Equal([1], Glyphs(new string('A', 30), Join(30, [.. sixtyFour[..17], 2])).Distinct());
        AssertUnsupported("has a ligature of 17 glyphs", Join(30, sixtyFour[..17]));

        static void AssertUnsupported(string reason, params Lookup[] lookups)
        {
            var exception = Assert.Throws<TypographyException>(() => Glyphs(new string('A', 65), lookups));
            var diagnostic = Assert.Single(exception.Diagnostics);
            Assert.Equal(TextDiagnosticCode.UnsupportedLookup, diagnostic.Code);
            Assert.Contains(reason, diagnostic.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(65, 0, 65)]
    [InlineData(0, 65, 0)]
    public void TheGlyphsAroundASequenceHaveNoLimit(int before, int after, int expected)
    {
        // Each rule replaces an A that has 65 others on one side. Type 6 runs lookup 1, and type 8 replaces the glyph itself.
        var chain = new Lookup(6, [3, .. Around(8, before), 1, Start(8), .. Around(8, after), 1, 0, 1, 1, 1, 1]);
        var reverse = new Lookup(8, [1, Start(6), .. Around(6, before), .. Around(6, after), 1, 29, 1, 1, 1]);

        Assert.Equal([expected], Changed(Glyphs(new string('A', 66), chain, Replace(1, 29))));
        Assert.Equal([expected], Changed(Glyphs(new string('A', 66), reverse)));

        // The list of glyphs, which has only A, comes after the numbers of the rule.
        int Start(int numbers) => 2 * (numbers + before + after);

        int[] Around(int numbers, int count) => [count, .. Enumerable.Repeat(Start(numbers), count)];

        static int[] Changed(int[] glyphs) => [.. Enumerable.Range(0, glyphs.Length).Where(i => glyphs[i] == 29)];
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(100, false)]
    public void ManyLongRulesAreTooMuchWork(int rules, bool isAllowed)
    {
        // Each rule looks at up to 1,000 more glyphs, and only the last one differs. The limit is 16,384 for each letter.
        // At each of 2,000 letters, ten rules look at 7,500 glyphs on average.
        int[] rule = [0, 1, 1000, .. Enumerable.Repeat(1, 999), 2, 0];
        var lookup = new Lookup(6, [1, 8, 1, 14, 1, 1, 1, rules, .. Enumerable.Repeat(2 + (2 * rules), rules), .. rule]);
        var text = new string('A', 2000);

        if (isAllowed)
        {
            Assert.Equal([1], Glyphs(text, lookup).Distinct());
        }
        else
        {
            var exception = Assert.Throws<TypographyException>(() => Glyphs(text, lookup));
            Assert.Equal(TextDiagnosticCode.LimitExceeded, Assert.Single(exception.Diagnostics).Code);
        }
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(2, 500)]
    public void AJoinedGlyphHasTheClassThatTheFontGives(int glyphClass, int expected)
    {
        // Glyphs 2 and 3 are marks. Class 3 makes glyph 30 a mark too, which takes no width, and class 2 a ligature.
        var file = WithLookups(Join(30, 2, 3));
        file.Tables["GDEF"] = TrueTypeFile.Words(1, 0, 12, 0, 0, 0, 2, 3, 1, 1, 1, 2, 3, 3, 30, 30, glyphClass);

        Assert.Equal([(1, 500), (30, expected)], Shape(file, "ABC"));
    }

    [Fact]
    public void ANewGlyphForAMarkStaysAMarkInAFontWithoutClasses()
    {
        Assert.Equal([(1, 500), (28, 0)], Shape(WithLookups(Replace(27, 28)), "A\u0301"));

        var two = new Lookup(2, 1, 8, 1, 14, 1, 1, 27, 2, 28, 29);
        Assert.Equal([(1, 500), (28, 0), (29, 0)], Shape(WithLookups(two), "A\u0301"));

        Assert.Equal([(1, 500), (30, 0)], Shape(WithLookups(Join(30, 27, 27)), "A\u0301\u0301"));
    }

    // Only the first lookup runs by itself. The others run where it says.
    private static TrueTypeFile WithLookups(params Lookup[] lookups)
    {
        var file = Create([.. Enumerable.Repeat(500, 32)]);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap(
            (3, 1, TrueTypeFile.Segments(('A', 'Z', 1), ('\u0301', '\u0301', 27))));
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("liga", 0)], lookups);
        return file;
    }

    private static int[] Glyphs(string text, params Lookup[] lookups)
    {
        return [.. Shape(WithLookups(lookups), text).Select(glyph => glyph.Glyph)];
    }

    private static (int Glyph, int Advance)[] Shape(TrueTypeFile file, string text)
    {
        var buffer = new ShapeBuffer();
        buffer.AddText(text);
        var glyphs = RunShaper.Shape(new TextStyle(file.Load(), 1), new(new(0, text.Length), "Latn"), buffer);
        return [.. glyphs.Select(glyph => (glyph.GlyphId, glyph.Advance))];
    }
}

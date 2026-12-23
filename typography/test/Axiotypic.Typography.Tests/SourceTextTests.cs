// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Tests;

public class SourceTextTests
{
    [Fact]
    public void MalformedTextIsRejectedAtItsOriginalPosition()
    {
        // These are not test arguments, because an attribute cannot hold half of a pair.
        AssertInvalid("\uD83D", 0); // The first half at the end
        AssertInvalid("ab\uDE00", 2); // The second half alone
        AssertInvalid("a\uD83Db\uDE00", 1); // A character between the halves
        AssertInvalid("\U0001F600\uDE00\uD83D", 2); // The halves in the wrong order, after a good pair
        AssertInvalid("e\u0301\uD83D\U0001F600", 2); // The first half twice

        static void AssertInvalid(string text, int start)
        {
            Assert.False(SourceText.TryCreate(text, out var source, out var invalid));
            Assert.Null(source);
            Assert.Equal(new SourceRange(start, 1), invalid);
        }
    }

    [Fact]
    public void AnEmptyTextHasNoGraphemesAndNoRuns()
    {
        var source = Read("");

        Assert.Empty(source.GraphemeStarts);
        Assert.Empty(source.SplitRuns());
        Assert.Empty(source.SplitRuns(0));
    }

    [Fact]
    public void GraphemesMatchTheUnicodeTestFile()
    {
        // Each line has code points with ÷ where a grapheme starts or ends, and × where none does.
        var count = 0;
        Assert.All(UnicodeDataFile.ReadLines("auxiliary/GraphemeBreakTest.txt"), fields =>
        {
            var graphemes = fields[0].Split('÷', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(grapheme => UnicodeDataFile.ParseText(grapheme.Replace("×", "", StringComparison.Ordinal)))
                .ToArray();
            var starts = new List<int>();
            var start = 0;
            foreach (var grapheme in graphemes)
            {
                starts.Add(start);
                start += grapheme.Length;
            }

            Assert.Equal(starts, Read(string.Concat(graphemes)).GraphemeStarts);
            count++;
        });
        Assert.Equal(853, count);
    }

    [Fact]
    public void GraphemesInARangeAreThePartsOfALigature()
    {
        // The accent belongs to the second f, and the emoji takes two units.
        var source = Read("off\u0301i\U0001F600");

        Assert.Equal([1, 2, 4], source.GraphemesIn(new(1, 4)));
        Assert.Equal([5], source.GraphemesIn(new(5, 2)));
        Assert.Empty(source.GraphemesIn(new(0, 0)).ToArray());
    }

    [Fact]
    public void RunsSplitWhereTheScriptChanges()
    {
        // Shared characters stay with the letters before them, but the first ones join the letters after them.
        Assert.Equal(
            [Run(0, 7, "Latn"), Run(7, 4, "Grek"), Run(11, 2, "Cyrl")],
            Read("12 AV, \u03B1\u0301 \u03B2\u0436.").SplitRuns());

        // The double-struck A is a shared character that takes two units.
        Assert.Equal([Run(0, 3, "Latn"), Run(3, 1, "Grek")], Read("a\U0001D538\u03B1").SplitRuns());
    }

    [Theory]
    [InlineData("124.0")]
    [InlineData("\u0301")]
    [InlineData("\u3001\u3002")] // Punctuation that several East Asian scripts share
    public void SharedCharactersAloneHaveNoScriptOfTheirOwn(string text)
    {
        Assert.Equal("Zyyy", Assert.Single(Read(text).SplitRuns()).Script);
    }

    [Fact]
    public void AStyleThatStartsInsideAClusterAppliesFromTheNextOne()
    {
        var source = Read("ae\u0301\u0323bc");

        Assert.Equal([Run(0, 1, "Latn"), Run(1, 5, "Latn")], source.SplitRuns(1));
        Assert.Equal([Run(0, 4, "Latn"), Run(4, 2, "Latn")], source.SplitRuns(2));
        Assert.Equal([Run(0, 4, "Latn"), Run(4, 2, "Latn")], source.SplitRuns(0, 2, 3, 4));
        Assert.Equal([Run(0, 4, "Latn"), Run(4, 1, "Latn"), Run(5, 1, "Latn")], source.SplitRuns(2, 5, 6));

        // Half of a pair, and a Myanmar vowel sign that Unicode counts as a grapheme but that needs its letter.
        Assert.Equal([Run(0, 2, "Zyyy")], Read("\U0001F600").SplitRuns(1));
        Assert.Equal([Run(0, 2, "Mymr"), Run(2, 1, "Mymr")], Read("\u1019\u102C\u1019").SplitRuns(1));
    }

    [Fact]
    public void AStyleThatStartsInOneScriptAndMovesPastItDoesNotSplitTheNextScript()
    {
        var source = Read("ae\u0301\u03B1\u03B2");

        Assert.Equal([Run(0, 3, "Latn"), Run(3, 2, "Grek")], source.SplitRuns(2));
        Assert.Equal([Run(0, 3, "Latn"), Run(3, 1, "Grek"), Run(4, 1, "Grek")], source.SplitRuns(2, 3, 4));
    }

    private static ScriptRun Run(int start, int length, string script)
    {
        return new(new(start, length), script);
    }

    private static SourceText Read(string text)
    {
        Assert.True(SourceText.TryCreate(text, out var source, out _));
        return source;
    }
}

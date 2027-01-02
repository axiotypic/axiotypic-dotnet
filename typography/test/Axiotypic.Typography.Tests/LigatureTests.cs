// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Typography.Tests.LayoutFont;

namespace Axiotypic.Typography.Tests;

public class LigatureTests
{
    // Absolute positions in font units, with y increasing downward. HarfBuzz 15.0.0 gives the same
    // positions for the direct and nested substitutions and the stacks on the first and last letters.
    [Theory]
    [InlineData("ABC")]
    [InlineData("(AB)C")]
    [InlineData("A(BC)")]
    public void EachMarkUsesTheAnchorOfItsOwnLetter(string order)
    {
        Lookup[] lookups = order switch
        {
            "(AB)C" => [JoinLetters(5, 1, 2), JoinLetters(6, 5, 3)],
            "A(BC)" => [JoinLetters(5, 2, 3), JoinLetters(6, 1, 5)],
            _ => [JoinLetters(6, 1, 2, 3)],
        };

        var run = Shape("A\u0301B\u0301C\u0301", lookups);

        Assert.Equal([6, 4, 4, 4], run.Glyphs.Select(glyph => glyph.GlyphId));
        Assert.All(run.TextRanges, range => Assert.Equal(new TextRange(0, 6), range));
        Assert.Equal([(100, -200), (300, -400), (500, -600)], run.Glyphs.Skip(1).Select(Position));
    }

    [Fact]
    public void MarksStackOnlyWithinOneComponent()
    {
        var run = Shape("A\u0301\u0301BC\u0301\u0301", JoinLetters(6, 1, 2, 3));

        Assert.Equal([(100, -200), (100, -350), (500, -600), (500, -750)], run.Glyphs.Skip(1).Select(Position));
    }

    [Fact]
    public void OnlyMarksOnTheSameComponentCanCombine()
    {
        var run = Shape("A\u0301\u0301B\u0301C", JoinLetters(6, 1, 2, 3), Join(4, 4, 4), Join(4, 4, 4));

        Assert.Equal([(100, -200), (300, -400)], run.Glyphs.Skip(1).Select(Position));
    }

    [Fact]
    public void ADeletedLigatureLeavesNoAnchorOnItsNeighbor()
    {
        // X maps directly to glyph 6. The mark loses its own ligature, so it uses the last anchor of X.
        var run = Shape("XA\u0301B", JoinLetters(5, 1, 2), Expand(5, 0));

        Assert.Equal((500, -600), Position(run.Glyphs[1]));
    }

    [Fact]
    public void ExpandingMarksKeepsTheirComponentsWhenTheBufferGrows()
    {
        var run = Shape("A\u0301B\u0301C\u0301", JoinLetters(6, 1, 2, 3), Expand(4, 32));

        Assert.Equal(97, run.Glyphs.Length);
        Assert.Equal((100, -200), Position(run.Glyphs[1]));
        Assert.Equal((300, -400), Position(run.Glyphs[33]));
        Assert.Equal((500, -600), Position(run.Glyphs[65]));
    }

    [Fact]
    public void ASecondLigatureKeepsItsOwnMarks()
    {
        var run = Shape("A\u0301BCAB\u0301C", JoinLetters(6, 1, 2, 3));

        Assert.Equal([(0, 0), (100, -200), (600, 0), (900, -400)], run.Glyphs.Select(Position));
    }

    [Fact]
    public void ReusingTheBufferForAnotherRunClearsTheAssociations()
    {
        // The missing question mark splits shaping into two calls on the same buffer.
        var style = new TextStyle(Face([JoinLetters(6, 1, 2, 3)]), 1000) { UnsupportedTextHandling = UnsupportedTextHandling.Replace };
        var line = TextLayout.SingleLine("A\u0301BC?X\u0301X\u0301X\u0301", style, TestContext.Current.CancellationToken);

        Assert.Single(line.Diagnostics);
        var marks = line.Runs.SelectMany(run => run.Glyphs).Where(glyph => glyph.GlyphId == 4);
        Assert.Equal([-500, -100, -100, -100], marks.Select(glyph => glyph.OffsetX));
    }

    [Fact]
    public void AComponentWithoutAnAnchorDoesNotBorrowAnotherOne()
    {
        var run = Shape("A\u0301BC", Face([JoinLetters(6, 1, 2, 3)], firstAnchor: 0));

        Assert.Equal((600, 0), Position(run.Glyphs[1]));
    }

    [Fact]
    public void AShortAnchorArrayUsesItsLastRowForExcessComponents()
    {
        var run = Shape("AB\u0301C", Face([JoinLetters(6, 1, 2, 3)], componentCount: 1));

        Assert.Equal((100, -200), Position(run.Glyphs[1]));
    }

    private static (double X, double Y) Position(PositionedGlyph glyph) => (glyph.OriginX + glyph.OffsetX, glyph.OffsetY);

    // IgnoreMarks lets a substitution match the letters across their accents.
    private static Lookup JoinLetters(int ligature, params int[] letters) => Join(ligature, letters) with { Flags = 8 };

    private static GlyphRun Shape(string text, params Lookup[] substitutions) => Shape(text, Face(substitutions));

    private static GlyphRun Shape(string text, FontFace face)
        => Assert.Single(TextLayout.SingleLine(text, new(face, 1000), TestContext.Current.CancellationToken).Runs);

    private static FontFace Face(Lookup[] substitutions, int componentCount = 3, int firstAnchor = 8)
    {
        var file = Create(500, 200, 200, 200, 0, 400, 600);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments(
            ('A', 'C', 1), ('X', 'X', 6), (0x301, 0x301, 4))));
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)],
            [new("liga", [.. Enumerable.Range(0, substitutions.Length)])], substitutions);
        // One mark class. The mark anchor (10, 20) meets a different anchor on each of the three letters.
        var attach = new Lookup(5,
            1, 12, 18, 1, 24, 36,
            1, 1, 4, 1, 1, 6,
            1, 0, 6, 1, 10, 20,
            1, 4, componentCount, firstAnchor, 14, 20,
            1, 110, 220, 1, 310, 420, 1, 510, 620);
        file.Tables["GPOS"] = TableOf([new("latn", null, null, 0, 1)], [new("mark", 0), new("mkmk", 1)],
            attach, StackMark(4, 150));
        return file.Load();
    }
}

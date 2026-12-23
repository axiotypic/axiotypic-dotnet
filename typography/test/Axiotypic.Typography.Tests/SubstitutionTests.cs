// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro;
using static Axiotypic.Typography.Tests.LayoutFont;

namespace Axiotypic.Typography.Tests;

/// <summary>
/// Checks lookups that run others, and the class of a new glyph. The letter A is glyph 1, B is glyph 2, and so on. The
/// acute accent is glyph 27. The expected glyphs and widths are those of HarfBuzz 15.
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
    public void APlaceCountsTheGlyphsThatALookupAdded()
    {
        // The first record turns glyph 1 into 1 and 24, so place 1 has the new glyph.
        var add = new Lookup(2, 1, 8, 1, 14, 1, 1, 1, 2, 1, 24);

        Assert.Equal([1, 25, 2, 3], Glyphs("ABC", RunAt([1, 2, 3], (0, 1), (1, 2)), add, Replace(24, 25)));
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

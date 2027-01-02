// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Fonts;
using Axiotypic.Typography.Internal.Layout;
using Axiotypic.Typography.Internal.SharpAstro;
using static Axiotypic.Typography.Tests.LayoutFont;

namespace Axiotypic.Typography.Tests;

public class PreviewTests
{
    private static readonly FontFace s_noto = TestFont.Load("NotoSans-Regular.ttf");
    private static readonly FontFace s_deja = TestFont.Load("DejaVuSans.ttf");

    [Fact]
    public void AFontCanRequireAJoinerInALigature()
    {
        var file = Create(700, 500, 400, 500, 630);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap(
            (3, 1, TrueTypeFile.Segments(('A', 'B', 1), (0x200D, 0x200D, 3))));
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("liga", 0)], Join(4, 1, 3, 2));
        var style = new TextStyle(file.Load(), 1000);
        var line = Set("A\u200DB", style);
        Assert.Equal(630, line.Advance);
        Assert.Equal(4, Assert.Single(line.Runs[0].Glyphs).GlyphId);
        Assert.Equal(new TextRange(0, 3), Assert.Single(line.Runs[0].TextRanges));
        Assert.Equal(900, Set("AB", style).Advance);
        Assert.Equal(900, Set("A\u200CB", style).Advance);
    }

    [Theory]
    [InlineData("f\u200Di", "fi")]
    [InlineData("12\u200B34", "1234")]
    [InlineData("A\u00ADV", "AV")]
    public void InvisibleCharactersHaveNoInkOrAdvance(string text, string visible)
    {
        foreach (var face in new[] { s_noto, s_deja })
        {
            var style = new TextStyle(face, face.UnitsPerEm);
            var line = Set(text, style);
            var expected = Set(visible, style);
            Assert.Equal(expected.Advance, line.Advance);
            Assert.Equal(expected.InkBounds, line.InkBounds);
            Assert.Equal(0, Assert.Single(line.Runs[0].Glyphs, glyph => glyph.IsHidden).Advance);
            Assert.Empty(line.Diagnostics);
        }
    }

    [Fact]
    public void TheMinusSignComesFromTheSecondFace()
    {
        var style = new TextStyle(s_noto, 16) { FallbackFaces = [s_deja] };
        var line = Set("−12.5 °C", style);
        Assert.Equal([s_deja, s_noto], line.Runs.Select(run => run.Face));
        Assert.Equal(new TextRange(0, 1), Assert.Single(line.Runs[0].TextRanges));
        var minus = Set("−", new(s_deja, 16));
        Assert.Equal(minus.Advance, line.Runs[1].Glyphs[0].OriginX);
        Assert.Equal(minus.Advance + Set("12.5 °C", new(s_noto, 16)).Advance, line.Advance);
        Assert.Empty(line.Diagnostics);
    }

    [Fact]
    public void AGlyphIsDrawnFromThePenAfterAChangeOfFace()
    {
        // The minus sign of DejaVu Sans is 1716 of its 2048 units wide. The circumflex goes 131 back and 224 up from a pen
        // that is 258 past the start of the l. Every number here is exact.
        const double Minus = 1716 * 1000 / 2048.0;
        var line = Set("−l\u0302", new(s_noto, 1000) { FallbackFaces = [s_deja] });

        Assert.Equal([s_deja, s_noto], line.Runs.Select(run => run.Face));
        var glyphs = line.Runs.SelectMany(run => run.Glyphs).ToArray();
        Assert.Equal([(0, 0), (Minus, 0), (Minus + 258, 0)], glyphs.Select(glyph => (glyph.OriginX, glyph.OriginY)));
        Assert.Equal([(0, 0), (Minus, 0), (Minus + 258 - 131, -224)], glyphs.Select(glyph => (glyph.DrawX, glyph.DrawY)));
        Assert.Equal([Minus, 258, 0], glyphs.Select(glyph => glyph.Advance));
    }

    [Fact]
    public void TheWholeClusterUsesOneFace()
    {
        var primary = Create(500, 500).Load();
        var style = new TextStyle(primary, 12) { FallbackFaces = [s_noto] };
        var line = Set("AA\u0301A", style);
        Assert.Equal([primary, s_noto, primary], line.Runs.Select(run => run.Face));
        Assert.Equal(new TextRange(1, 2), Assert.Single(line.Runs[1].TextRanges));
        var supplementary = Set("A\U0001F600A", new(primary, 12) { FallbackFaces = [s_deja] });
        Assert.Same(s_deja, supplementary.Runs[1].Face);
        Assert.Equal(new TextRange(1, 2), Assert.Single(supplementary.Runs[1].TextRanges));
    }

    [Theory]
    [InlineData(0xFE0E)]
    [InlineData(0xFE0F)]
    [InlineData(0xE0100)]
    public void ASelectorCanUseTheDefaultOrAnAlternateGlyph(int selector)
    {
        var file = Create(500, 410, 420, 430);
        // Format 14. A uses the default glyph and B has an explicit mapping to glyph 3.
        byte[] variants =
        [
            0, 14, 0, 0, 0, 38, 0, 0, 0, 1,
            (byte)(selector >> 16), (byte)(selector >> 8), (byte)selector, 0, 0, 0, 21, 0, 0, 0, 29,
            0, 0, 0, 1, 0, 0, 65, 0,
            0, 0, 0, 1, 0, 0, 66, 0, 3,
        ];
        file.Tables["cmap"] = TrueTypeFile.CharacterMap(
            (3, 1, TrueTypeFile.Segments(('A', 'B', 1))), (0, 5, variants));
        var face = file.Load();
        var style = new TextStyle(s_noto, 1000) { FallbackFaces = [face] };
        var suffix = char.ConvertFromUtf32(selector);
        var line = Set("A" + suffix + "B" + suffix, style);
        var run = Assert.Single(line.Runs);
        Assert.Same(face, run.Face);
        Assert.Equal([1, 3], run.Glyphs.Select(glyph => glyph.GlyphId));
        Assert.Equal(840, line.Advance);
        Assert.Equal(new TextRange(0, 1 + suffix.Length), run.TextRanges[0]);
        Assert.Empty(line.Diagnostics);
        var plain = Set("A" + suffix, new(s_noto, 1000));
        Assert.Equal(Set("A", new(s_noto, 1000)).Advance, plain.Advance);
        var warning = Assert.Single(plain.Diagnostics);
        Assert.Equal(TextDiagnosticCode.UnsupportedPresentation, warning.Code);
        Assert.Equal((0, 1 + suffix.Length), (warning.Start, warning.Length));
    }

    [Fact]
    public void AWordJoinerNeedsAFaceWithAnInvisibleGlyph()
    {
        var file = Create(500, 0);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments((0x2060, 0x2060, 1))));
        var fallback = file.Load();
        var line = Set("A\u2060A", new(s_noto, 1000) { FallbackFaces = [fallback] });

        Assert.Equal([s_noto, fallback, s_noto], line.Runs.Select(run => run.Face));
        Assert.Equal(Set("AA", new(s_noto, 1000) { Features = [new("kern", 0)] }).Advance, line.Advance);
        Assert.Empty(line.Diagnostics);
    }

    [Fact]
    public void AFontCannotRepairAControlAnInvalidPairOrAnUnsupportedScript()
    {
        var face = Create(500, 400).Load();
        var style = new TextStyle(face, 1000)
        {
            UnsupportedText = UnsupportedText.Replace,
            FallbackFaces = [.. Enumerable.Repeat(face, LineBuilder.MaxFallbacks + 1)],
        };

        var line = Set("\t\uD800A\u05B0", style);
        Assert.Equal([TextDiagnosticCode.MissingGlyph, TextDiagnosticCode.InvalidText, TextDiagnosticCode.UnsupportedScript],
            line.Diagnostics.Select(diagnostic => diagnostic.Code));
        Assert.Same(face, Assert.Single(line.Diagnostics[0].Faces));
        Assert.Same(face, Assert.Single(line.Diagnostics[2].Faces));
    }

    [Fact]
    public void AFailedSubstitutionReportsOnlyTheFacesTried()
    {
        var primary = Create(500, 400).Load();
        var file = Create(500, 400, 400);
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("liga", 0)], Replace(2, 0));
        var fallback = file.Load();
        var style = new TextStyle(primary, 1000) { FallbackFaces = [fallback, s_noto] };

        Assert.False(TextLayout.TrySingleLine("AB", style, out _, out var diagnostics));
        Assert.Equal([primary, fallback], Assert.Single(diagnostics).Faces);
        Assert.False(TextLayout.TrySingleLine("\U0001F600", style, out _, out diagnostics));
        Assert.Equal([primary, fallback, s_noto], Assert.Single(diagnostics).Faces);
    }

    [Fact]
    public void FallbackStopsAfterEightAttempts()
    {
        var first = Create(500, 500).Load();
        TextStyle Style(int skipped) => new(first, 10) { FallbackFaces = [.. Enumerable.Repeat(first, skipped), s_noto] };
        Assert.Same(s_noto, Assert.Single(Set("B", Style(LineBuilder.MaxFallbacks - 1)).Runs).Face);
        Assert.False(TextLayout.TrySingleLine("B", Style(LineBuilder.MaxFallbacks), out _, out var diagnostics));
        Assert.Equal(TextDiagnosticCode.LimitExceeded, Assert.Single(diagnostics).Code);
    }

    [Fact]
    public void WorkCountsAcrossRunsAndAllowsTheExactBudget()
    {
        var buffer = new ShapeBuffer();
        buffer.ShareLimits(1);
        buffer.Spend(ShapeBuffer.MinimumWork - 2);
        buffer.Clear();
        buffer.StartLimits();
        buffer.CountNestedLookup();
        buffer.CountComparisons(1);
        var error = Assert.Throws<TypographyException>(() => buffer.Spend(1));
        Assert.Equal(TextDiagnosticCode.LimitExceeded, Assert.Single(error.Diagnostics).Code);

        buffer.ShareLimits(1);
        buffer.CountComparisons(16_384);
        var comparisons = Assert.Throws<TypographyException>(() => buffer.CountComparisons(1));
        Assert.Equal(TextDiagnosticCode.LimitExceeded, Assert.Single(comparisons.Diagnostics).Code);
    }

    [Fact]
    public void CancellationAndEvictionDoNotChangeALine()
    {
        using var data = new MemoryStream(Create(500, 420, 430, 440).ToBytes());
        var face = FontFace.Load(data, FontLimits.Default with { InkSlots = 2 });
        var style = new TextStyle(face, 1000);
        var original = Set("AB", style);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => TextLayout.SingleLine("ABC", style, cancellation.Token));
        _ = Set("C", style);
        var again = Set("AB", style);
        Assert.Equal(850, original.Advance);
        Assert.Equal(original.InkBounds, again.InkBounds);
        Assert.Equal<PositionedGlyph>(original.Runs[0].Glyphs, again.Runs[0].Glyphs);
    }

    private static TextLine Set(string text, TextStyle style) =>
        TextLayout.SingleLine(text, style, TestContext.Current.CancellationToken);
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Typography.Tests;

public class TextRangeTests
{
    private static readonly FontFace s_noto = TestFont.Load("NotoSans-Regular.ttf");
    private static readonly FontFace s_dejaVu = TestFont.Load("DejaVuSans.ttf");
    private static readonly FontFace s_math = TestFont.Load("NotoSansMath-Regular.ttf");

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(4, 3, 7)]
    [InlineData(int.MaxValue, 0, int.MaxValue)]
    [InlineData(int.MinValue, 0, int.MinValue)]
    [InlineData(int.MaxValue, -1, int.MaxValue - 1)]
    [InlineData(int.MinValue, int.MaxValue, -1)]
    [InlineData(10, -3, 7)]
    public void EndIsTheExclusivePositionAfterTheRange(int start, int length, int expectedEnd)
    {
        var range = new TextRange(start, length);

        Assert.Equal(expectedEnd, range.End);
    }

    [Fact]
    public void DefaultRangeStartsAndEndsAtZero()
    {
        var range = default(TextRange);

        Assert.Equal((0, 0, 0), (range.Start, range.Length, range.End));
    }

    [Theory]
    [InlineData(int.MaxValue, 1)]
    [InlineData(1, int.MaxValue)]
    [InlineData(int.MaxValue, int.MaxValue)]
    [InlineData(2_000_000_000, 2_000_000_000)]
    [InlineData(int.MinValue, -1)]
    [InlineData(-1, int.MinValue)]
    [InlineData(int.MinValue, int.MinValue)]
    public void EndThrowsWhenStartPlusLengthOverflows(int start, int length)
    {
        var range = new TextRange(start, length);

        Assert.Throws<OverflowException>(() => range.End);
    }

    [Theory]
    [InlineData(4, 3)]
    [InlineData(int.MaxValue, 1)]
    [InlineData(int.MinValue, -1)]
    public void FormattingEqualityAndDeconstructionDoNotEvaluateEnd(int start, int length)
    {
        var range = new TextRange(start, length);
        var equal = new TextRange(start, length);
        var different = range with { Length = 0 };

        var expectedText = string.Create(CultureInfo.CurrentCulture, $"TextRange {{ Start = {start}, Length = {length} }}");
        Assert.Equal(expectedText, range.ToString());

        Assert.True(range == equal);
        Assert.False(range != equal);
        Assert.True(range.Equals(equal));
        Assert.True(range.Equals((object)equal));
        Assert.Equal(range.GetHashCode(), equal.GetHashCode());

        Assert.False(range == different);
        Assert.True(range != different);
        Assert.Equal(start, different.End);

        var (deconstructedStart, deconstructedLength) = range;
        Assert.Equal((start, length), (deconstructedStart, deconstructedLength));
    }

    [Fact]
    public void ALocationFreeFontErrorHasNoRangeWhileAnEmptyInputDiagnosticHasAnEmptyRange()
    {
        using var invalidStream = new MemoryStream([1, 2, 3, 4]);
        var loadError = Assert.Throws<TypographyException>(() => FontFace.Load(invalidStream));
        var loadDiagnostic = Assert.Single(loadError.Diagnostics);
        Assert.Equal(TextDiagnosticCode.UnsupportedFont, loadDiagnostic.Code);
        Assert.Null(loadDiagnostic.Range);
        Assert.Equal((0, 0), (loadDiagnostic.Start, loadDiagnostic.Length));

        // A damaged glyph table triggers a location-free font error during layout too.
        var file = new TrueTypeFile([], TrueTypeFile.Words(0, 0), []);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments(('A', 'B', 1))));
        var damagedStyle = new TextStyle(file.Load(), 1000);

        Assert.False(TextLayout.TrySingleLine("BA", damagedStyle, out var damagedLine, out var layoutFontDiagnostics));
        Assert.Null(damagedLine);
        var layoutFontDiagnostic = Assert.Single(layoutFontDiagnostics);
        Assert.Equal(TextDiagnosticCode.UnsupportedFont, layoutFontDiagnostic.Code);
        Assert.Null(layoutFontDiagnostic.Range);
        Assert.Equal((0, 0), (layoutFontDiagnostic.Start, layoutFontDiagnostic.Length));

        foreach (var unsupported in new[] { UnsupportedText.Reject, UnsupportedText.Replace })
        {
            var badLanguage = new TextStyle(s_noto, 12) { Language = "zz", UnsupportedText = unsupported };
            Assert.False(TextLayout.TrySingleLine("", badLanguage, out var emptyLine, out var languageDiagnostics));
            Assert.Null(emptyLine);
            var languageDiagnostic = Assert.Single(languageDiagnostics);
            Assert.Equal(TextDiagnosticCode.UnsupportedLanguage, languageDiagnostic.Code);
            Assert.NotNull(languageDiagnostic.Range);
            Assert.Equal(new TextRange(0, 0), languageDiagnostic.Range.Value);
            Assert.Equal(0, languageDiagnostic.Range.Value.End);
            Assert.Equal((0, 0), (languageDiagnostic.Start, languageDiagnostic.Length));

            var thrown = Assert.Throws<TypographyException>(() => TextLayout.SingleLine("", badLanguage, TestContext.Current.CancellationToken));
            var thrownDiagnostic = Assert.Single(thrown.Diagnostics);
            Assert.Equal(new TextRange(0, 0), thrownDiagnostic.Range);
            Assert.Equal((0, 0), (thrownDiagnostic.Start, thrownDiagnostic.Length));
        }

        var badFeature = new TextStyle(s_noto, 12) { Features = [new("salt")] };
        Assert.False(TextLayout.TrySingleLine("", badFeature, out _, out var featureDiagnostics));
        var featureDiagnostic = Assert.Single(featureDiagnostics);
        Assert.Equal(TextDiagnosticCode.UnsupportedFeature, featureDiagnostic.Code);
        Assert.Equal(new TextRange(0, 0), featureDiagnostic.Range);
        Assert.Equal((0, 0), (featureDiagnostic.Start, featureDiagnostic.Length));
    }

    [Fact]
    public void SlicingWithStartAndEndRecoversSupplementaryScalarsLigaturesAndCombiningMarks()
    {
        // Supplementary scalar (U+1D4A9 occupies two UTF-16 code units).
        var supplementary = TextLayout.SingleLine(
            "a\U0001D4A9b",
            new TextStyle(s_dejaVu, 16) { FallbackFaces = [s_math] },
            TestContext.Current.CancellationToken);
        var supplementaryRanges = supplementary.Runs.SelectMany(run => run.TextRanges).ToArray();
        Assert.Equal([new TextRange(0, 1), new TextRange(1, 2), new TextRange(3, 1)], supplementaryRanges);
        Assert.Equal([1, 3, 4], supplementaryRanges.Select(range => range.End));
        Assert.Equal(["a", "\U0001D4A9", "b"], supplementaryRanges.Select(range => supplementary.Text[range.Start..range.End]));

        // Ligature ("ffi" joins three UTF-16 code units into one glyph).
        var ligature = TextLayout.SingleLine("AV office", new TextStyle(s_noto, 16), TestContext.Current.CancellationToken);
        var ligatureRanges = ligature.Runs.SelectMany(run => run.TextRanges).ToArray();
        Assert.Equal(
            [
                new TextRange(0, 1), new TextRange(1, 1), new TextRange(2, 1), new TextRange(3, 1),
                new TextRange(4, 3), new TextRange(7, 1), new TextRange(8, 1),
            ],
            ligatureRanges);
        Assert.Equal(7, ligatureRanges[4].End);
        Assert.Equal("ffi", ligature.Text[ligatureRanges[4].Start..ligatureRanges[4].End]);
        Assert.Equal(
            ["A", "V", " ", "o", "ffi", "c", "e"],
            ligatureRanges.Select(range => ligature.Text[range.Start..range.End]));

        // Base with a combining mark (both glyphs of "g\u0316" map to the same two-unit UTF-16 cluster).
        var combining = TextLayout.SingleLine("Wg\u0316", new TextStyle(s_dejaVu, 16), TestContext.Current.CancellationToken);
        var combiningRanges = combining.Runs.SelectMany(run => run.TextRanges).ToArray();
        Assert.Equal([new TextRange(0, 1), new TextRange(1, 2), new TextRange(1, 2)], combiningRanges);
        Assert.Equal([1, 3, 3], combiningRanges.Select(range => range.End));
        Assert.Equal(["W", "g\u0316", "g\u0316"], combiningRanges.Select(range => combining.Text[range.Start..range.End]));

        // Diagnostics slice the original string the same way.
        const string MissingSupplementary = "a\U0001F600b";
        Assert.False(TextLayout.TrySingleLine(MissingSupplementary, new TextStyle(s_noto, 16), out _, out var missingDiagnostics));
        var missingRange = Assert.Single(missingDiagnostics).Range;
        Assert.NotNull(missingRange);
        Assert.Equal(new TextRange(1, 2), missingRange.Value);
        Assert.Equal(3, missingRange.Value.End);
        Assert.Equal("\U0001F600", MissingSupplementary[missingRange.Value.Start..missingRange.Value.End]);

        const string UnsupportedMark = "a\u05B8b";
        Assert.False(TextLayout.TrySingleLine(UnsupportedMark, new TextStyle(s_noto, 16), out _, out var markDiagnostics));
        var markRange = Assert.Single(markDiagnostics).Range;
        Assert.NotNull(markRange);
        Assert.Equal(new TextRange(0, 2), markRange.Value);
        Assert.Equal(2, markRange.Value.End);
        Assert.Equal("a\u05B8", UnsupportedMark[markRange.Value.Start..markRange.Value.End]);
    }
}

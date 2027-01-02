// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Typography.Tests;

/// <summary>Checks the named features against their tags, and what layout does with them.</summary>
/// <remarks>
/// The expected glyphs and advances are from HarfBuzz 15.0.0, through uharfbuzz 0.57.0. The em size is the units per em
/// of the font, so that lengths are whole font units.
/// </remarks>
public class FontFeatureTests
{
    private static readonly FontFace s_noto = TestFont.Load("NotoSans-Regular.ttf");
    private static readonly FontFace s_dejaVu = TestFont.Load("DejaVuSans.ttf");

    public static TheoryData<FontFeature, string, int> Names { get; } = new()
    {
        { FontFeature.TabularFigures, "tnum", 1 },
        { FontFeature.ProportionalFigures, "pnum", 1 },
        { FontFeature.LiningFigures, "lnum", 1 },
        { FontFeature.OldStyleFigures, "onum", 1 },
        { FontFeature.SlashedZero, "zero", 1 },
        { FontFeature.SmallCapitals, "smcp", 1 },
        { FontFeature.Kerning(true), "kern", 1 },
        { FontFeature.Kerning(false), "kern", 0 },
        { FontFeature.StandardLigatures(true), "liga", 1 },
        { FontFeature.StandardLigatures(false), "liga", 0 },
    };

    [Theory]
    [MemberData(nameof(Names))]
    public void ANameEqualsItsTagAndValue(FontFeature named, string tag, int value)
    {
        ArgumentNullException.ThrowIfNull(named);
        var raw = new FontFeature(tag, value);

        Assert.Equal((tag, value), (named.Tag, named.Value));
        Assert.Equal(raw, named);
        Assert.Equal(raw.GetHashCode(), named.GetHashCode());
        Assert.Equal(raw.ToString(), named.ToString());

        // A style takes a repeated choice, so it sees the two as the same.
        Assert.Equal([named, raw], new TextStyle(s_noto, 1) { Features = [named, raw] }.Features);
    }

    [Fact]
    public void ANameSetsTheSameLineAsItsTag()
    {
        // The usual digits of Noto Sans are lining and of equal width.
        AssertLine("0105", FontFeature.TabularFigures, new("tnum"), (19, 572), (20, 572), (19, 572), (24, 572));
        AssertLine("0105", FontFeature.ProportionalFigures, new("pnum"), (2239, 584), (2240, 441), (2239, 584), (2244, 572));
        AssertLine("0105", FontFeature.LiningFigures, new("lnum"), (19, 572), (20, 572), (19, 572), (24, 572));
        AssertLine("0105", FontFeature.OldStyleFigures, new("onum"), (2219, 547), (2220, 547), (2219, 547), (2224, 547));
        AssertLine("0105", FontFeature.SlashedZero, new("zero"), (2249, 572), (20, 572), (2249, 572), (24, 572));
        AssertLine("axis", FontFeature.SmallCapitals, new("smcp"), (1866, 528), (1985, 497), (1909, 291), (1956, 453));
        AssertLine("AV", FontFeature.Kerning(true), new("kern", 1), (36, 599), (57, 600));
        AssertLine("AV", FontFeature.Kerning(false), new("kern", 0), (36, 639), (57, 600));
        AssertLine("office", FontFeature.StandardLigatures(true), new("liga", 1), (82, 605), (1654, 946), (70, 480), (72, 564));
        AssertLine(
            "office", FontFeature.StandardLigatures(false), new("liga", 0), (82, 605), (73, 344), (73, 344), (76, 258), (70, 480), (72, 564));

        static void AssertLine(string text, FontFeature named, FontFeature raw, params (int Glyph, double Advance)[] expected)
        {
            Assert.Equal(expected, Set(text, new(s_noto, 1000) { Features = [named] }));
            Assert.Equal(expected, Set(text, new(s_noto, 1000) { Features = [raw] }));
        }
    }

    [Fact]
    public void TabularFiguresGiveDigitsOfEqualWidthInAFontWhoseUsualDigitsDiffer()
    {
        var inter = TestFont.Load("Inter-Regular.ttf");

        Assert.Equal([(1341, 1292), (1342, 833), (1341, 1292), (1347, 1215)], Set("0105", new(inter, inter.UnitsPerEm)));
        Assert.Equal(
            [(1359, 1328), (1360, 1328), (1359, 1328), (1364, 1328)],
            Set("0105", new(inter, inter.UnitsPerEm) { Features = [FontFeature.TabularFigures] }));
    }

    [Fact]
    public void NamesThatContradictEachOtherAreRefused()
    {
        AssertRefused(FontFeature.TabularFigures, FontFeature.ProportionalFigures);
        AssertRefused(FontFeature.LiningFigures, FontFeature.OldStyleFigures);
        AssertRefused(FontFeature.Kerning(true), FontFeature.Kerning(false));
        AssertRefused(FontFeature.StandardLigatures(false), FontFeature.StandardLigatures(true));

        // A name and a tag can contradict each other too.
        AssertRefused(FontFeature.TabularFigures, new("pnum"));
        AssertRefused(FontFeature.TabularFigures, new("tnum", 0));

        // The width and the height of digits are separate choices.
        ImmutableArray<FontFeature> separate = [FontFeature.TabularFigures, FontFeature.OldStyleFigures];
        Assert.Equal(separate, new TextStyle(s_noto, 1) { Features = separate }.Features);

        static void AssertRefused(FontFeature first, FontFeature second)
        {
            Assert.Throws<ArgumentException>("value", () => new TextStyle(s_noto, 1) { Features = [first, second] });
        }
    }

    [Fact]
    public void OnlyAFeatureThatIsTurnedOnNeedsTheFontToHaveIt()
    {
        // This font has no layout tables, so it has neither kerning nor ligatures.
        var plain = LayoutFont.Create(500, 400).Load();

        Assert.Equal([(1, 400)], Set("A", new(plain, 1000)));
        Assert.Equal(
            [(1, 400)], Set("A", new(plain, 1000) { Features = [FontFeature.Kerning(false), FontFeature.StandardLigatures(false)] }));
        AssertUnsupported("A", 0, 1, new(plain, 1000) { Features = [FontFeature.Kerning(true)] });
        AssertUnsupported("A", 0, 1, new(plain, 1000) { Features = [FontFeature.StandardLigatures(true)] });

        // The digits of DejaVu Sans have equal widths, but the font has no such feature to ask for.
        AssertUnsupported("0105", 0, 4, new(s_dejaVu, 2048) { Features = [FontFeature.TabularFigures] });
        Assert.Single(Set("0123456789", new(s_dejaVu, 2048)).Select(glyph => glyph.Advance).Distinct());

        // It has standard ligatures for Latin only.
        var ligatures = new TextStyle(s_dejaVu, 2048) { Features = [FontFeature.StandardLigatures(true)] };
        Assert.Equal([(5039, 1290)], Set("fi", ligatures));
        AssertUnsupported("\u0436", 0, 1, ligatures);
    }

    [Theory]
    [InlineData("ca")]
    [InlineData("es")]
    [InlineData("gl")]
    public void AFontCanLackAFeatureForOneLanguage(string language)
    {
        // DejaVu Sans has standard ligatures for Latin, but not in these languages.
        var required = new TextStyle(s_dejaVu, 2048) { Language = language, Features = [FontFeature.StandardLigatures(true)] };
        AssertUnsupported("fi", 0, 2, required);

        Assert.Equal([(73, 721), (76, 569)], Set("fi", new(s_dejaVu, 2048) { Language = language }));
    }

    [Fact]
    public void TheBundledFontsHaveTheFeaturesThatTheReadmeNames()
    {
        var math = TestFont.Load("NotoSansMath-Regular.ttf");
        var kerning = FontFeature.Kerning(true);
        foreach (var (face, text) in new[] { (s_dejaVu, "A"), (s_dejaVu, "\u03B1"), (s_dejaVu, "\u0436"), (math, "A"), (math, "\u03B1") })
        {
            Assert.Single(Set(text, new(face, 1000) { Features = [kerning] }));
        }

        AssertUnsupported("A", 0, 1, new(math, 1000) { Features = [FontFeature.StandardLigatures(true)] });
        Assert.Single(Set("0123456789", new(math, 1000)).Select(glyph => glyph.Advance).Distinct());

        FontFeature[] absent =
        [
            FontFeature.TabularFigures, FontFeature.ProportionalFigures, FontFeature.LiningFigures,
            FontFeature.OldStyleFigures, FontFeature.SlashedZero, FontFeature.SmallCapitals,
        ];
        foreach (var feature in absent)
        {
            AssertUnsupported("A", 0, 1, new(s_dejaVu, 1000) { Features = [feature] });
            AssertUnsupported("A", 0, 1, new(math, 1000) { Features = [feature] });
        }
    }

    [Fact]
    public void AFallbackFaceMustAlsoHaveAFeatureThatIsTurnedOn()
    {
        // Noto Sans has the feature but no arrow. DejaVu Sans has an arrow but not the feature.
        var style = new TextStyle(s_noto, 1000) { FallbackFaces = [s_dejaVu], Features = [FontFeature.TabularFigures] };

        Assert.Equal([(20, 572), (21, 572)], Set("12", style));
        AssertUnsupported("12\u2192", 2, 1, style, FontFeature.TabularFigures, UnsupportedFeatureReason.MissingFromFont, s_dejaVu, "Zyyy");
        AssertUnsupported(
            "ab\u2192", 2, 1, new(s_noto, 1000) { FallbackFaces = [s_dejaVu], Features = [new("tnum")] },
            new("tnum"), UnsupportedFeatureReason.MissingFromFont, s_dejaVu, "Latn");

        // Turning a feature off needs nothing from either face.
        var line = TextLayout.SingleLine(
            "12\u2192",
            new(s_noto, 1000) { FallbackFaces = [s_dejaVu], Features = [new("tnum", 0), FontFeature.StandardLigatures(false)] },
            TestContext.Current.CancellationToken);
        Assert.Equal([s_noto, s_dejaVu], line.Runs.Select(run => run.Face));
    }

    [Theory]
    [InlineData("salt", 1, UnsupportedFeatureReason.UnsupportedTag, false, null)]
    [InlineData("salt", 0, UnsupportedFeatureReason.UnsupportedTag, false, null)]
    [InlineData("salt", 2, UnsupportedFeatureReason.UnsupportedTag, false, null)]
    [InlineData("tnum", 2, UnsupportedFeatureReason.UnsupportedValue, false, null)]
    [InlineData("tnum", 1, UnsupportedFeatureReason.MissingFromFont, true, "Zyyy")]
    public void ARejectedFeatureNamesTheRequestTheReasonAndAnySelectedFace(
        string tag, int value, UnsupportedFeatureReason reason, bool hasFace, string? script)
    {
        var face = Axiotypic.Typography.Fonts.DejaVuSans.Regular;
        var requested = new FontFeature(tag, value);
        var style = new TextStyle(face, 16) { Features = [requested] };

        AssertUnsupported("1", 0, 1, style, requested, reason, hasFace ? face : null, script);
    }

    [Fact]
    public void SimultaneousFeatureFailuresKeepRequestOrderAndDistinctRequests()
    {
        var face = Axiotypic.Typography.Fonts.DejaVuSans.Regular;

        // Style problems reject before font selection, even when a supported feature is also absent from the font.
        var styleProblems = new TextStyle(face, 16)
        {
            Features = [FontFeature.SlashedZero, new("salt"), new("tnum", 2), new("salt")],
        };
        Assert.False(TextLayout.TrySingleLine("1", styleProblems, out _, out var rejected));
        Assert.Equal(
            [
                (new FontFeature("salt"), UnsupportedFeatureReason.UnsupportedTag),
                (new FontFeature("tnum", 2), UnsupportedFeatureReason.UnsupportedValue),
            ],
            rejected.Select(diagnostic => (diagnostic.Feature!, diagnostic.FeatureReason!.Value)));
        Assert.All(rejected, diagnostic =>
        {
            Assert.Equal((TextDiagnosticCode.UnsupportedFeature, 0, 1, (string?)null), (diagnostic.Code, diagnostic.Start, diagnostic.Length, diagnostic.Script));
            Assert.Null(diagnostic.Face);
            Assert.Empty(diagnostic.Faces);
        });

        // An unknown language and an unsupported feature are both reported before font selection.
        var languageAndFeature = new TextStyle(face, 16) { Language = "zz", Features = [new("salt")] };
        Assert.False(TextLayout.TrySingleLine("1", languageAndFeature, out _, out var mixed));
        Assert.Collection(
            mixed,
            language =>
            {
                Assert.Equal(TextDiagnosticCode.UnsupportedLanguage, language.Code);
                Assert.Null(language.Feature);
                Assert.Null(language.FeatureReason);
                Assert.Null(language.Face);
                Assert.Empty(language.Faces);
            },
            feature =>
            {
                Assert.Equal(TextDiagnosticCode.UnsupportedFeature, feature.Code);
                Assert.Equal(new FontFeature("salt"), feature.Feature);
                Assert.Equal(UnsupportedFeatureReason.UnsupportedTag, feature.FeatureReason);
                Assert.Null(feature.Face);
                Assert.Empty(feature.Faces);
            });

        // Missing features are reported once per tag in request order, skipping present and disabled features.
        var missingStyle = new TextStyle(face, 16)
        {
            Features = [FontFeature.TabularFigures, FontFeature.Kerning(true), new("smcp", 0), FontFeature.SlashedZero, FontFeature.TabularFigures],
        };
        Assert.False(TextLayout.TrySingleLine("1", missingStyle, out _, out var missing));
        Assert.Equal([FontFeature.TabularFigures, FontFeature.SlashedZero], missing.Select(diagnostic => diagnostic.Feature));
        Assert.All(missing, diagnostic =>
        {
            Assert.Equal(TextDiagnosticCode.UnsupportedFeature, diagnostic.Code);
            Assert.Equal(UnsupportedFeatureReason.MissingFromFont, diagnostic.FeatureReason);
            Assert.Same(face, diagnostic.Face);
            Assert.Empty(diagnostic.Faces);
            Assert.Equal((0, 1, "Zyyy"), (diagnostic.Start, diagnostic.Length, diagnostic.Script));
        });
    }

    [Fact]
    public void AFallbackRunNamesItsSelectedFaceScriptAndRangeWhenFeaturesAreMissing()
    {
        // Primary covers A and has tnum. First fallback covers B and has tnum. Second fallback covers C and lacks tnum and zero.
        var primaryFile = LayoutFont.Create(500, 400);
        primaryFile.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments(('A', 'A', 1))));
        primaryFile.Tables["GSUB"] = LayoutFont.TableOf([new("latn", null, null, 0, 1)], [new("tnum", 0), new("zero", 1)], LayoutFont.Replace(1, 1), LayoutFont.Replace(1, 1));
        var primary = primaryFile.Load();

        var firstFile = LayoutFont.Create(500, 400);
        firstFile.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments(('B', 'B', 1))));
        firstFile.Tables["GSUB"] = LayoutFont.TableOf([new("latn", null, null, 0, 1)], [new("tnum", 0), new("zero", 1)], LayoutFont.Replace(1, 1), LayoutFont.Replace(1, 1));
        var firstFallback = firstFile.Load();

        var secondFallback = Axiotypic.Typography.Fonts.DejaVuSans.Regular;

        foreach (var unsupported in new[] { UnsupportedText.Reject, UnsupportedText.Replace })
        {
            var style = new TextStyle(primary, 16)
            {
                FallbackFaces = [firstFallback, secondFallback],
                Features = [FontFeature.TabularFigures, FontFeature.SlashedZero],
                UnsupportedText = unsupported,
            };

            Assert.False(TextLayout.TrySingleLine("ABC", style, out var line, out var diagnostics));
            Assert.Null(line);
            Assert.Equal([FontFeature.TabularFigures, FontFeature.SlashedZero], diagnostics.Select(diagnostic => diagnostic.Feature));
            Assert.All(diagnostics, diagnostic =>
            {
                Assert.Equal(TextDiagnosticCode.UnsupportedFeature, diagnostic.Code);
                Assert.Equal(UnsupportedFeatureReason.MissingFromFont, diagnostic.FeatureReason);
                Assert.Same(secondFallback, diagnostic.Face);
                Assert.Empty(diagnostic.Faces);
                Assert.Equal((2, 1, "Latn"), (diagnostic.Start, diagnostic.Length, diagnostic.Script));
            });
        }

        // In a multi-script text, only the script run that lacks the feature fails, with its own range and script.
        var ligatures = new TextStyle(secondFallback, 16) { Features = [FontFeature.StandardLigatures(true)] };
        AssertUnsupported(
            "fi \u0436", 3, 1, ligatures, FontFeature.StandardLigatures(true), UnsupportedFeatureReason.MissingFromFont, secondFallback, "Cyrl");
        AssertUnsupported(
            "fi", 0, 2, new(secondFallback, 16) { Language = "es", Features = [FontFeature.StandardLigatures(true)] },
            FontFeature.StandardLigatures(true), UnsupportedFeatureReason.MissingFromFont, secondFallback, "Latn");
    }

    [Fact]
    public void OtherDiagnosticsLeaveFeatureFieldsEmpty()
    {
        var style = new TextStyle(s_noto, 1000) { FallbackFaces = [s_dejaVu] };
        foreach (var (text, language) in new[] { ("\U0001F9FF", (string?)null), ("\u05D0", null), ("a\nb", null), ("\uD800", null), ("A", "zz") })
        {
            Assert.False(TextLayout.TrySingleLine(text, new(s_noto, 1000) { FallbackFaces = [s_dejaVu], Language = language }, out _, out var diagnostics));
            Assert.All(diagnostics, diagnostic =>
            {
                Assert.Null(diagnostic.Feature);
                Assert.Null(diagnostic.FeatureReason);
                Assert.Null(diagnostic.Face);
            });
        }

        var warning = Assert.Single(TextLayout.SingleLine("A\uFE0F", style, TestContext.Current.CancellationToken).Diagnostics);
        Assert.Null(warning.Feature);
        Assert.Null(warning.FeatureReason);
        Assert.Null(warning.Face);
        Assert.Equal([s_noto, s_dejaVu], warning.Faces);
    }

    private static (int Glyph, double Advance)[] Set(string text, TextStyle style)
    {
        var line = TextLayout.SingleLine(text, style, TestContext.Current.CancellationToken);
        return [.. line.Runs.SelectMany(run => run.Glyphs).Select(glyph => (glyph.GlyphId, glyph.Advance))];
    }

    private static void AssertUnsupported(string text, int start, int length, TextStyle style)
    {
        Assert.False(TextLayout.TrySingleLine(text, style, out _, out var diagnostics));
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(
            (TextDiagnosticCode.UnsupportedFeature, start, length), (diagnostic.Code, diagnostic.Start, diagnostic.Length));
        Assert.Equal(UnsupportedFeatureReason.MissingFromFont, diagnostic.FeatureReason);
        Assert.NotNull(diagnostic.Feature);
        Assert.NotNull(diagnostic.Face);
        Assert.Empty(diagnostic.Faces);
    }

    private static void AssertUnsupported(
        string text,
        int start,
        int length,
        TextStyle style,
        FontFeature expectedFeature,
        UnsupportedFeatureReason expectedReason,
        FontFace? expectedFace,
        string? expectedScript)
    {
        Assert.False(TextLayout.TrySingleLine(text, style, out var line, out var diagnostics));
        Assert.Null(line);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(TextDiagnosticCode.UnsupportedFeature, diagnostic.Code);
        Assert.Equal((start, length, expectedScript), (diagnostic.Start, diagnostic.Length, diagnostic.Script));
        Assert.Equal(expectedFeature, diagnostic.Feature);
        Assert.Equal(expectedReason, diagnostic.FeatureReason);
        Assert.Same(expectedFace, diagnostic.Face);
        Assert.Empty(diagnostic.Faces);

        var exception = Assert.Throws<TypographyException>(() => TextLayout.SingleLine(text, style, TestContext.Current.CancellationToken));
        var thrown = Assert.Single(exception.Diagnostics);
        Assert.Equal(
            (diagnostic.Code, diagnostic.Start, diagnostic.Length, diagnostic.Script, diagnostic.Feature, diagnostic.FeatureReason),
            (thrown.Code, thrown.Start, thrown.Length, thrown.Script, thrown.Feature, thrown.FeatureReason));
        Assert.Same(expectedFace, thrown.Face);
        Assert.Empty(thrown.Faces);
    }
}

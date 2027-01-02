// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro;
using Axiotypic.Typography.Internal.Unicode;
using FontFeatures = System.Collections.Immutable.ImmutableArray<Axiotypic.Typography.FontFeature>;

namespace Axiotypic.Typography.Tests;

/// <summary>Compares shaped runs with the ones that HarfBuzz recorded.</summary>
public class RunShaperTests
{
    [Fact]
    public void EveryRunWithALanguageAndFeaturesMatches()
    {
        var cases = ReadCases("feature-cases.json").ToArray();

        Assert.Equal(50, cases.Length);
        Assert.All(cases, item => Assert.Equal(item.Expected, ShapeRaw(item)));

        // The mapped text has the same characters here, so the way that layout takes gives the same glyphs.
        Assert.All(cases, item => Assert.Equal(item.Expected, ShapeMapped(item)));
    }

    [Fact]
    public void TheRawComparisonMatchesTheSameRunsAsThePrototype()
    {
        // The prototype in docs/typography-hybrid matched 33 of these 56 runs. Compare the raw input separately
        // so that normalization and the handling of invisible characters cannot hide a change in the shaper.
        string[] marksInNoto = ["A\u0301", "e\u0301f"];
        string[] inBoth =
        [
            "A\u0301V", "A\u0323V", "W\u0301o", "a\u0301\u0304", "fi\u0301", // Marks that belong in a composed letter
            "f\u200Ci", "f\u200Di", "12\u200B34", "A\u00ADV", "A\uFE0FB", // Invisible characters
        ];
        (string Font, string Text)[] expected =
        [
            .. marksInNoto.Concat(inBoth).Select(text => ("NotoSans-Regular.ttf", text)),
            .. inBoth.Select(text => ("DejaVuSans.ttf", text)),
            ("NotoSansArabic-Regular.ttf", "\u0627\u0644\u0639\u064E\u0631\u064E\u0628\u0650\u064A\u064E\u0651\u0629\u064F"),
        ];

        var cases = ReadDefaultCases();
        var different = Different(cases, ShapeRaw);

        Assert.Equal(56, cases.Length);
        Assert.Equal(56 - 33, different.Length);
        Assert.Equal(expected.Order(), different.Order());
    }

    [Fact]
    public void EveryMappedRunExceptVocalizedArabicMatchesHarfBuzz()
    {
        // The public API declines Arabic. Compare every other run against the original, unmodified answers.
        (string Font, string Text)[] expected =
        [
            ("NotoSansArabic-Regular.ttf", "\u0627\u0644\u0639\u064E\u0631\u064E\u0628\u0650\u064A\u064E\u0651\u0629\u064F"),
        ];

        Assert.Equal(expected.Order(), Different(ReadDefaultCases(), ShapeMapped).Order());
    }

    [Fact]
    public void TheNineInvalidRequestsAreRejected()
    {
        var noto = TestFont.Load("NotoSans-Regular.ttf");
        var dejaVu = TestFont.Load("DejaVuSans.ttf");

        // A style cannot hold two choices that contradict each other.
        Assert.Throws<ArgumentException>(() => new TextStyle(noto, 1) { Features = [new("tnum"), new("pnum")] });
        Assert.Throws<ArgumentException>(() => new TextStyle(noto, 1) { Features = [new("kern"), new("kern", 0)] });

        // The library lacks numbered alternates, and does not let a caller turn off what holds a script together.
        AssertRejected(TextDiagnosticCode.UnsupportedFeature, "1", new(noto, 1) { Features = [new("sups", 2)] },
            feature: new("sups", 2), reason: UnsupportedFeatureReason.UnsupportedValue);
        AssertRejected(TextDiagnosticCode.UnsupportedFeature, "a", new(noto, 1) { Features = [new("salt")] },
            feature: new("salt"), reason: UnsupportedFeatureReason.UnsupportedTag);
        AssertRejected(TextDiagnosticCode.UnsupportedFeature, "a", new(noto, 1) { Features = [new("ccmp", 0)] },
            feature: new("ccmp", 0), reason: UnsupportedFeatureReason.UnsupportedTag);

        // This font has no such feature.
        AssertRejected(TextDiagnosticCode.UnsupportedFeature, "1", new(dejaVu, 1) { Features = [new("tnum")] },
            feature: new("tnum"), reason: UnsupportedFeatureReason.MissingFromFont, face: dejaVu);

        AssertRejected(TextDiagnosticCode.UnsupportedLanguage, "a", new(noto, 1) { Language = "zz" });
        AssertRejected(TextDiagnosticCode.UnsupportedScript, "a", new(noto, 1), "Deva");

        // Text that is not valid UTF-16 never becomes a run.
        Assert.False(SourceText.TryCreate("\uD800", out _, out var invalid));
        Assert.Equal(new SourceRange(0, 1), invalid);

        static void AssertRejected(
            TextDiagnosticCode code,
            string text,
            TextStyle style,
            string script = "Latn",
            FontFeature? feature = null,
            UnsupportedFeatureReason? reason = null,
            FontFace? face = null)
        {
            var run = new ScriptRun(new(3, text.Length), script);
            var exception = Assert.Throws<TypographyException>(() => RunShaper.Shape(style, run, BufferOf(text)));

            var diagnostic = Assert.Single(exception.Diagnostics);
            Assert.Equal((code, 3, text.Length, script), (diagnostic.Code, diagnostic.Start, diagnostic.Length, diagnostic.Script));
            Assert.Equal(feature, diagnostic.Feature);
            Assert.Equal(reason, diagnostic.FeatureReason);
            Assert.Same(face, diagnostic.Face);
            Assert.Empty(diagnostic.Faces);
        }
    }

    [Fact]
    public void AnAdvanceStartsFromTheSubstitutedGlyphAndChangesOnce()
    {
        // Substitution replaces glyph 1, which is 500 wide, with glyph 2, which is 300 wide. Then the pair 2, 2 loses 80.
        var file = LayoutFont.Create([500, 500, 300]);
        file.Tables["GSUB"] = LayoutFont.TableOf(
            [new("latn", null, null, 0)], [new("liga", 0)], LayoutFont.Replace(1, 2));
        file.Tables["GPOS"] = LayoutFont.TableOf(
            [new("latn", null, null, 0)], [new("kern", 0)], LayoutFont.AddToPair(2, 2, -80));
        var style = new TextStyle(file.Load(), 10);

        var glyphs = RunShaper.Shape(style, new(new(0, 2), "Latn"), BufferOf("AA"));

        Assert.Equal([new(2, 0, 220, 0, 0), new(2, 1, 300, 0, 0)], glyphs);
    }

    [Fact]
    public void TheLastAdvanceWidthAppliesToAllRemainingGlyphs()
    {
        var file = LayoutFont.Create(500, 600, 700);
        file.Tables["hhea"] = TrueTypeFile.Words([.. new int[17], 2]);
        file.Tables["hmtx"] = TrueTypeFile.Words(500, 0, 600, 0, 70);
        var style = new TextStyle(file.Load(), 1000);

        Assert.Equal([600, 600], ShapeText(style, "AB").Select(glyph => glyph.Advance));
    }

    [Fact]
    public void TheAdjustedAdvanceMustFitInFontUnits()
    {
        var style = new TextStyle(LayoutFont.Create(500, 500).Load(), 1000);
        var run = new ScriptRun(new(0, 1), "Latn");
        var buffer = BufferOf("A");
        buffer.AddPosition(0, int.MaxValue - 500, 0, 0);
        Assert.Equal(int.MaxValue, Assert.Single(RunShaper.Shape(style, run, buffer)).Advance);

        buffer = BufferOf("A");
        buffer.AddPosition(0, int.MaxValue - 499, 0, 0);
        var error = Assert.Throws<TypographyException>(() => RunShaper.Shape(style, run, buffer));
        Assert.Equal(TextDiagnosticCode.LimitExceeded, Assert.Single(error.Diagnostics).Code);
    }

    [Fact]
    public void TheLowestVerticalOffsetIsPositiveOnThePage()
    {
        var style = new TextStyle(LayoutFont.Create(500).Load(), 1000);
        var glyphs = RunShaper.Scale(style, [new(0, 0, 500, 0, int.MinValue)]);

        Assert.Equal(2_147_483_648d, Assert.Single(glyphs).OffsetY);
    }

    [Fact]
    public void ALengthIsScaledOnce()
    {
        // The font has 1000 units per em. A third of a unit is not exact, so adding scaled advances would drift.
        var style = new TextStyle(LayoutFont.Create([500]).Load(), 10.0 / 3);
        var run = Enumerable.Repeat(new ShapedGlyph(0, 0, 333, -7, 9), 1000).ToArray();

        var glyphs = RunShaper.Scale(style, run);

        var scale = 10.0 / 3 / 1000;
        Assert.Equal(new PositionedGlyph(0, 0, 0, -7 * scale, -9 * scale, 333 * scale), glyphs[0]);
        Assert.Equal(Enumerable.Range(0, 1000).Select(i => 333 * i * scale), glyphs.Select(glyph => glyph.OriginX));
        Assert.NotEqual(glyphs[999].OriginX, glyphs.Take(999).Aggregate(0.0, (pen, glyph) => pen + glyph.Advance));
    }

    [Fact]
    public void ALineOfTextGoesFromCharactersToPositionsAndBack()
    {
        var style = new TextStyle(TestFont.Load("NotoSans-Regular.ttf"), 20);
        Assert.True(SourceText.TryCreate("AV office", out var source, out _));
        var run = MappedRun.Create(source, Assert.Single(source.SplitRuns()), style.Face.ShapingFont);
        var buffer = new ShapeBuffer();
        run.AddTo(buffer);

        var glyphs = RunShaper.Scale(style, RunShaper.Shape(style, run.Run, buffer).AsSpan());

        // The ligature covers the three letters from position 4.
        Assert.Equal([36, 57, 3, 82, 1654, 70, 72], glyphs.Select(glyph => glyph.GlyphId));
        Assert.Equal(new SourceRange(4, 3), run.GetGlyphSources(buffer)[4]);
        Assert.Equal(0.02 * (599 + 600), glyphs[2].OriginX, 12);
    }

    [Fact]
    public void ManyThreadsCanShapeWithANewFontAtOnce()
    {
        var cases = ReadCases("feature-cases.json").ToArray();
        var fonts = cases.Select(item => item.Font).Distinct().ToDictionary(name => name, TestFont.LoadNew);

        Parallel.For(0, 20 * cases.Length, i =>
        {
            var item = cases[i % cases.Length];
            Assert.Equal(item.Expected, ShapeRaw(item, fonts[item.Font]));
        });
    }

    [Fact]
    public void DigitsAloneHaveTheWidthThatTheyHaveBesideLetters()
    {
        // A run of only digits has no script of its own. In these fonts the feature exists for Latin.
        foreach (var font in new[] { "Inter-Regular.ttf", "NotoSans-Regular.ttf" })
        {
            var style = new TextStyle(TestFont.Load(font), 1) { Features = [new("tnum")] };

            Assert.Equal(ShapeText(style, "12 A").Take(2), ShapeText(style, "12"));
        }
    }

    // The prototype left out the Hebrew and Devanagari fonts, and the runs with features.
    private static Case[] ReadDefaultCases()
    {
        return [.. ReadCases("shaping-cases.json")
            .Where(item => item.Font is "NotoSans-Regular.ttf" or "DejaVuSans.ttf" or "NotoSansArabic-Regular.ttf")
            .Where(item => item.Features.IsEmpty)];
    }

    private static (string Font, string Text)[] Different(Case[] cases, Func<Case, ShapedGlyph[]> shape)
    {
        return [.. cases.Where(item => !item.Expected.SequenceEqual(shape(item))).Select(item => (item.Font, item.Text))];
    }

    private static ShapedGlyph[] ShapeRaw(Case item)
    {
        return ShapeRaw(item, TestFont.Load(item.Font));
    }

    private static ShapedGlyph[] ShapeRaw(Case item, FontFace face)
    {
        var buffer = BufferOf(item.Text);
        buffer.Direction = item.Direction;
        return [.. RunShaper.Shape(item.StyleFor(face), new(new(0, item.Text.Length), item.Script), buffer)];
    }

    private static ShapedGlyph[] ShapeMapped(Case item)
    {
        var style = item.StyleFor(TestFont.Load(item.Font));
        Assert.True(SourceText.TryCreate(item.Text, out var source, out _));
        var run = MappedRun.Create(source, new(new(0, item.Text.Length), item.Script), style.Face.ShapingFont);
        var buffer = new ShapeBuffer { Direction = item.Direction };
        run.AddTo(buffer);
        return [.. RunShaper.Shape(style, run.Run, buffer)];
    }

    private static ShapedGlyph[] ShapeText(TextStyle style, string text)
    {
        Assert.True(SourceText.TryCreate(text, out var source, out _));
        return [.. RunShaper.Shape(style, Assert.Single(source.SplitRuns()), BufferOf(text))];
    }

    private static ShapeBuffer BufferOf(string text)
    {
        var buffer = new ShapeBuffer();
        buffer.AddText(text);
        return buffer;
    }

    private static IEnumerable<Case> ReadCases(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", file)));
        foreach (var font in document.RootElement.Clone().GetProperty("fonts").EnumerateArray())
        {
            foreach (var group in new[] { "cases", "additionalCases" })
            {
                foreach (var row in font.TryGetProperty(group, out var rows) ? rows.EnumerateArray() : default)
                {
                    yield return Case.Read(font.GetProperty("file").GetString()!, row);
                }
            }
        }
    }

    private sealed record Case(
        string Font, string Text, string Script, ShapeDirection Direction, string? Language, FontFeatures Features, ShapedGlyph[] Expected)
    {
        public TextStyle StyleFor(FontFace face)
        {
            return new(face, 1) { Language = Language, Features = Features };
        }

        public static Case Read(string font, JsonElement row)
        {
            var script = row.GetProperty("script").GetString()!;
            return new(
                font,
                row.GetProperty("text").GetString()!,
                char.ToUpperInvariant(script[0]) + script[1..],
                row.GetProperty("direction").GetString() == "rtl" ? ShapeDirection.RightToLeft : ShapeDirection.LeftToRight,
                row.TryGetProperty("language", out var language) ? language.GetString() : null,
                row.TryGetProperty("features", out var features)
                    ? [.. features.EnumerateArray().Select(feature => feature.GetString()!.Split('=')).Select(parts => new FontFeature(parts[0], int.Parse(parts[1], null)))]
                    : [],
                [.. row.GetProperty("glyphs").EnumerateArray()
                    .Select(glyph => glyph.EnumerateArray().Select(value => value.GetInt32()).ToArray())
                    .Select(glyph => new ShapedGlyph(glyph[0], glyph[1], glyph[2], glyph[3], glyph[4]))]);
        }
    }
}

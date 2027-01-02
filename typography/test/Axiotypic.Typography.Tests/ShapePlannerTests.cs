// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Testing;
using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro;
using static Axiotypic.Typography.Tests.LayoutFont;

namespace Axiotypic.Typography.Tests;

/// <summary>Checks the choice of lookups. The letter A is glyph 1, B is glyph 2, and so on.</summary>
public class ShapePlannerTests
{
    private static readonly LanguageSystem s_latin = new("latn", null, null, 0, 1);

    [Fact]
    public void AStyleCanCheckItsLanguageWithoutAllocating()
    {
        var style = new TextStyle(Create(500).Load(), 1)
        {
            Language = "SR-Latn-RS",
            Features = [FontFeature.TabularFigures, FontFeature.Kerning(false)],
        };
        Assert.Empty(ShapePlanner.FindProblems(style, new(0, 1)));

        // EmbeddedFontTests can unload an assembly at the same time, and that can make one count wrong.
        var allocated = AllocationCounter.Allocated(() =>
        {
            Assert.True(ShapePlanner.FindProblems(style, new(0, 1)).IsEmpty);
            return style;
        });

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void ALookupThatTwoFeaturesShareRunsOnce()
    {
        var file = Create(500, 500);
        file.Tables["GSUB"] = TableOf([s_latin], [new("liga", 0), new("clig", 0)], DoubleOne());
        file.Tables["GPOS"] = TableOf([s_latin], [new("kern", 0), new("mark", 0)], AddToPair(1, 1, -80));

        // Running the first lookup twice would make four glyphs, and the second twice would take 160.
        Assert.Equal([(1, 420), (1, 500)], Shape(file, "A"));
    }

    [Fact]
    public void ALookupStillRunsWhenOnlyOneOfItsFeaturesIsOff()
    {
        var file = Create(500, 500);
        file.Tables["GSUB"] = TableOf([s_latin], [new("liga", 0), new("clig", 0)], DoubleOne());

        Assert.Equal([1, 1], Glyphs(file, "A", new FontFeature("liga", 0)));
        Assert.Equal([1, 1], Glyphs(file, "A", new FontFeature("clig", 0)));
        Assert.Equal([1], Glyphs(file, "A", new("liga", 0), new("clig", 0)));
    }

    [Fact]
    public void LookupsRunInTheOrderOfTheTable()
    {
        // The first feature has the second lookup. In the order of the features, B would stay B.
        var file = Create(500, 500, 500, 500);
        file.Tables["GSUB"] = TableOf([s_latin], [new("liga", 1), new("clig", 0)], Replace(1, 2), Replace(2, 3));

        Assert.Equal([3], Glyphs(file, "A"));
    }

    [Fact]
    public void ACallerCannotTurnOffTheRequiredFeature()
    {
        // The script requires the first feature. The second has the same tag, but a caller can turn it off.
        var file = Create(500, 500, 500, 500);
        Feature[] features = [new("liga", 0), new("liga", 1)];
        file.Tables["GSUB"] = TableOf([new("latn", null, 0, 1)], features, Replace(1, 2), Replace(3, 1));
        file.Tables["GPOS"] = TableOf([new("latn", null, 0)], [new("kern", 0)], AddToPair(2, 2, -80));

        Assert.Equal([2, 1], Glyphs(file, "AC"));
        Assert.Equal([2, 3], Glyphs(file, "AC", new FontFeature("liga", 0)));
        Assert.Equal([(2, 420), (2, 500)], Shape(file, "AA", new("liga", 0), new("kern", 0)));
    }

    [Fact]
    public void TheRequiredFeatureRunsWhateverItsTag()
    {
        // No list of usual features has this tag.
        var file = Create(500, 500, 500);
        file.Tables["GSUB"] = TableOf([new("latn", null, 0)], [new("zzzz", 0)], Replace(1, 2));

        Assert.Equal([2], Glyphs(file, "A"));
    }

    [Theory]
    [InlineData("sr", 2)]
    [InlineData("SR-Latn-RS", 2)]
    [InlineData("ro", 3)] // The language has no system, so the default one applies.
    [InlineData("und", 3)]
    [InlineData(null, 3)]
    public void ALanguageHasItsOwnFeatures(string? language, int expected)
    {
        var file = Create(500, 500, 500, 500);
        file.Tables["GSUB"] = TableOf(
            [new("latn", null, null, 0), new("latn", "SRB ", null, 1)],
            [new("locl", 0), new("locl", 1)],
            Replace(1, 3),
            Replace(1, 2));

        Assert.Equal([expected], Glyphs(new TextStyle(file.Load(), 1) { Language = language }, "A"));
    }

    [Fact]
    public void ATableWithoutTheLanguageUsesItsDefault()
    {
        // The two tables of a font do not need to have the same languages.
        var file = Create(500, 500, 500);
        file.Tables["GSUB"] = TableOf([new("latn", "ESP ", null, 0)], [new("locl", 0)], Replace(1, 2));
        file.Tables["GPOS"] = TableOf([new("latn", null, null, 0)], [new("kern", 0)], AddToPair(2, 2, -80));

        Assert.Equal([(2, 420), (2, 500)], Shape(new TextStyle(file.Load(), 1) { Language = "es" }, "AA"));

        // Without the language the first table has no system at all, not even a default one.
        Assert.Equal([(1, 500), (1, 500)], Shape(new TextStyle(file.Load(), 1), "AA"));
    }

    [Theory]
    [InlineData("grek", 1)]
    [InlineData("latn", 2)]
    public void TheDefaultScriptAppliesOnlyWhenTheScriptIsAbsent(string present, int expected)
    {
        var file = Create(500, 500, 500);
        file.Tables["GSUB"] = TableOf(
            [new("DFLT", null, null, 0), new(present, null, null, 1)],
            [new("ccmp", 0), new("ccmp", 1)],
            Replace(1, expected),
            Replace(1, 2));

        Assert.Equal([expected], Glyphs(file, "A"));
    }

    [Theory]
    [InlineData("latn", "latn", 3)]
    [InlineData("dflt", "latn", 2)]
    [InlineData("dflt", "DFLT", 3)]
    [InlineData("cyrl", "armn", 1)]
    public void AScriptThatTheFontLacksUsesAnotherOne(string first, string second, int expected)
    {
        // Greek text looks for 'grek', 'DFLT', 'dflt' and 'latn', in that order.
        var file = Create(500, 500, 500, 500);
        LanguageSystem[] systems = first == second
            ? [new(first, null, null, 1)]
            : [new(first, null, null, 0), new(second, null, null, 1)];
        file.Tables["GSUB"] = TableOf(systems, [new("liga", 0), new("liga", 1)], Replace(1, 2), Replace(1, 3));

        Assert.Equal([expected], Glyphs(new TextStyle(file.Load(), 1), "A", "Grek"));
    }

    [Theory]
    [InlineData("Latn", "GSUB", "locl ccmp rlig calt rclt liga clig")]
    [InlineData("Latn", "GPOS", "locl curs dist kern mark mkmk abvm blwm")]
    [InlineData("Arab", "GSUB", "locl ccmp rlig calt rclt liga clig mset")]
    [InlineData("Arab", "GPOS", "locl curs dist kern mark mkmk abvm blwm")]
    public void TheUsualFeaturesRunWithoutARequest(string script, string table, string tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        // HarfBuzz 15 runs these by default. The last two are not usual, so they do not run.
        foreach (var tag in (string[])[.. tags.Split(' '), "salt", "zzzz"])
        {
            var file = Create(500, 500, 400);
            file.Tables[table] = TableOf(
                [new("DFLT", null, null, 0)], [new(tag, 0)], table == "GSUB" ? Replace(1, 2) : AddToPair(1, 1, -100));

            var advance = Shape(new TextStyle(file.Load(), 1), "AA", script)[0].Advance;

            Assert.Equal((tag, tag is "salt" or "zzzz" ? 500 : 400), (tag, advance));
        }
    }

    [Theory]
    [InlineData("sr", 1, 420)]
    [InlineData("sr", 0, 500)]
    [InlineData("es", 1, 500)]
    public void ALanguageCanMoveGlyphs(string language, int value, int expected)
    {
        var file = Create(500, 500);
        file.Tables["GPOS"] = TableOf([new("latn", "SRB ", null, 0)], [new("locl", 0)], AddToPair(1, 1, -80));
        var usual = new TextStyle(file.Load(), 1) { Language = language };

        // The usual value of the feature is 1.
        var style = value == 1 ? usual : new TextStyle(file.Load(), 1) { Language = language, Features = [new("locl", value)] };

        Assert.Equal([(1, expected), (1, 500)], Shape(style, "AA"));
    }

    [Fact]
    public void AFeatureThatTheFontLacksIsReportedOnlyWhenItIsTurnedOn()
    {
        var file = Create(500, 500);
        file.Tables["GPOS"] = TableOf([new("latn", null, null, 0)], [new("kern", 0)], AddToPair(1, 1, -80));
        var face = file.Load();

        Assert.Equal([(1, 500)], Shape(new TextStyle(face, 1) { Features = [new("kern"), new("tnum", 0)] }, "A"));

        // Report each missing feature once in request order, even when a request repeats.
        var style = new TextStyle(face, 1) { Features = [new("tnum"), new("kern"), new("zero"), new("tnum")] };
        var exception = Assert.Throws<TypographyException>(() => Shape(style, "A"));
        Assert.All(exception.Diagnostics, diagnostic =>
        {
            Assert.Equal(TextDiagnosticCode.UnsupportedFeature, diagnostic.Code);
            Assert.Equal(UnsupportedFeatureReason.MissingFromFont, diagnostic.FeatureReason);
            Assert.Same(face, diagnostic.Face);
            Assert.Empty(diagnostic.Faces);
            Assert.Equal((0, 1, "Latn"), (diagnostic.Start, diagnostic.Length, diagnostic.Script));
        });
        Assert.Equal([new FontFeature("tnum"), new FontFeature("zero")], exception.Diagnostics.Select(diagnostic => diagnostic.Feature));
    }

    [Fact]
    public void AnArabicLetterGetsOnlyTheLookupsOfItsForm()
    {
        var font = TestFont.Load("NotoSansArabic-Regular.ttf").ShapingFont;
        var style = new TextStyle(TestFont.Load("NotoSansArabic-Regular.ttf"), 1);

        var plan = ShapePlanner.Create(font, style, new(new(0, 1), "Arab"));

        // Each form has a bit of its own, and no form has the bit that every glyph has.
        string[] forms = ["isol", "fina", "medi", "init"];
        var masks = forms.Select(tag => plan.GsubFeatureMask(new(tag))).ToArray();
        Assert.Equal(4, masks.Distinct().Count());
        Assert.All(masks, mask => Assert.True(ushort.IsPow2(mask) && mask > 1));
    }

    private static (int Glyph, int Advance)[] Shape(TrueTypeFile file, string text, params FontFeature[] features)
    {
        return Shape(new TextStyle(file.Load(), 1) { Features = [.. features] }, text);
    }

    private static (int Glyph, int Advance)[] Shape(TextStyle style, string text, string script = "Latn")
    {
        var buffer = new ShapeBuffer();
        buffer.AddText(text);
        return [.. RunShaper.Shape(style, new(new(0, text.Length), script), buffer).Select(glyph => (glyph.GlyphId, glyph.Advance))];
    }

    private static int[] Glyphs(TrueTypeFile file, string text, params FontFeature[] features)
    {
        return [.. Shape(file, text, features).Select(glyph => glyph.Glyph)];
    }

    private static int[] Glyphs(TextStyle style, string text, string script = "Latn")
    {
        return [.. Shape(style, text, script).Select(glyph => glyph.Glyph)];
    }
}

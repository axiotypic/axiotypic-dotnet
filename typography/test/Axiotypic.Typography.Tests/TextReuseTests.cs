// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Testing;
using Axiotypic.Typography.Fonts;
using Axiotypic.Typography.Internal.Layout;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Tests;

/// <summary>
/// Checks that a face and a style can set many texts. Each keeps some of what it finds, which must not change a line, hide an
/// error or grow without limit.
/// </summary>
public class TextReuseTests
{
    private const string Font = "NotoSans-Regular.ttf";
    private const string MathText = "x \u223C \U0001D4A9(\u03BC, \u03C3\u00B2)"; // Only the second font has the script N.
    private static readonly string[] s_texts = ["AV office", "12.5", "\u03B1 AV \u0436\u0431", "office", " ", ""];

    [Fact]
    public void AStyleKeepsItsOwnFeaturesAndLanguageOnASharedFace()
    {
        var shared = TestFont.LoadNew(Font);
        Func<FontFace, TextStyle>[] styles =
        [
            face => new(face, 1000),
            face => new(face, 1000) { Features = [new("kern", 0)] },
            face => new(face, 1000) { Features = [new("liga", 0)] },
            face => new(face, 1000) { Language = "sr" },
        ];
        var reused = styles.Select(style => style(shared)).ToArray();

        // The second pass uses only what the first one kept.
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var text in s_texts)
            {
                for (var i = 0; i < styles.Length; i++)
                {
                    AssertSame(TextLayout.CreateLine(text, styles[i](TestFont.LoadNew(Font)), TestContext.Current.CancellationToken), TextLayout.CreateLine(text, reused[i], TestContext.Current.CancellationToken));
                }
            }
        }

        // Otherwise a mistake could give every style the same line.
        Assert.NotEqual(TextLayout.CreateLine("AV", reused[0], TestContext.Current.CancellationToken).Advance, TextLayout.CreateLine("AV", reused[1], TestContext.Current.CancellationToken).Advance);
        Assert.NotEqual(
            TextLayout.CreateLine("ffi", reused[0], TestContext.Current.CancellationToken).Runs[0].Glyphs.Length,
            TextLayout.CreateLine("ffi", reused[2], TestContext.Current.CancellationToken).Runs[0].Glyphs.Length);
        Assert.NotEqual(
            TextLayout.CreateLine("\u0431", reused[0], TestContext.Current.CancellationToken).Runs[0].Glyphs[0].GlyphId,
            TextLayout.CreateLine("\u0431", reused[3], TestContext.Current.CancellationToken).Runs[0].Glyphs[0].GlyphId);
    }

    [Fact]
    public void ADamagedGlyphIsReportedEveryTime()
    {
        // Glyph 1 is for the letter A, and says that it has contours but ends after its header.
        var file = new TrueTypeFile([], TrueTypeFile.Words(1, 0, 0, 0, 0));
        var style = new TextStyle(file.Load(), 1);

        for (var i = 0; i < 3; i++)
        {
            var error = Assert.Throws<TypographyException>(() => TextLayout.CreateLine("A", style, TestContext.Current.CancellationToken));
            Assert.Equal(TextDiagnosticCode.UnsupportedFont, Assert.Single(error.Diagnostics).Code);
        }
    }

    [Fact]
    public void AMissingFeatureNamesTheRangeOfEachText()
    {
        // The font has no layout tables, so it has no small capitals.
        var style = new TextStyle(LayoutFont.Create(500, 500, 500).Load(), 1) { Features = [new("smcp")] };

        foreach (var text in new[] { "A", "AB", "A" })
        {
            var error = Assert.Throws<TypographyException>(() => TextLayout.CreateLine(text, style, TestContext.Current.CancellationToken));
            var diagnostic = Assert.Single(error.Diagnostics);
            Assert.Equal(TextDiagnosticCode.UnsupportedFeature, diagnostic.Code);
            Assert.Equal((0, text.Length), (diagnostic.Start, diagnostic.Length));
        }
    }

    [Fact]
    public void ManyThreadsCanSetTextsInANewStyleAtOnce()
    {
        var expected = s_texts.Select(text => TextLayout.CreateLine(text, new(TestFont.Load(Font), 1000), TestContext.Current.CancellationToken)).ToArray();
        for (var round = 0; round < 10; round++)
        {
            var style = new TextStyle(TestFont.LoadNew(Font), 1000);
            Parallel.For(0, 20 * s_texts.Length, i =>
                AssertSame(expected[i % s_texts.Length], TextLayout.CreateLine(s_texts[i % s_texts.Length], style, TestContext.Current.CancellationToken)));
        }
    }

    [Fact]
    public void ManyThreadsCanAskForTheEdgesOfEveryGlyphAtOnce()
    {
        // A text has few different glyphs. This has thousands, so that threads often add one at the same time.
        var face = TestFont.LoadNew(Font);
        var expected = Enumerable.Range(0, face.GlyphCount).Select(glyph => Ink.Of(face.GetOutline(glyph))).ToArray();
        for (var round = 0; round < 5; round++)
        {
            var shared = TestFont.LoadNew(Font);
            Parallel.For(0, 8 * expected.Length, i => Assert.Equal(expected[i / 8], shared.GetInk(i / 8)));
        }
    }

    [Fact]
    public void AFaceFindsTheEdgesOfAGlyphOnce()
    {
        var face = TestFont.LoadNew(Font);
        var expected = Enumerable.Range(0, face.GlyphCount).Select(glyph => Ink.Of(face.GetOutline(glyph))).ToArray();
        Assert.Equal(expected, Enumerable.Range(0, face.GlyphCount).Select(face.GetInk));

        var actual = new Ink?[expected.Length];
        var before = AllocationCounter.Start();
        for (var glyph = 0; glyph < actual.Length; glyph++)
        {
            actual[glyph] = face.GetInk(glyph);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(expected, actual);
        Assert.Throws<ArgumentOutOfRangeException>("glyphId", () => face.GetInk(-1));
        Assert.Throws<ArgumentOutOfRangeException>("glyphId", () => face.GetInk(face.GlyphCount));
    }

    [Fact]
    public void AStyleReusesItsFallbackPlansAcrossFaceChanges()
    {
        var face = TestFont.Load(Font);
        var style = new TextStyle(LayoutFont.Create(500, 500).Load(), 1000)
        {
            FallbackFaces = [face],
            Features = [new("liga", 0)],
            Language = "sr",
        };

        var fallback = style.ForFace(face);
        Assert.Same(fallback, style.ForFace(face));
        Assert.Equal(style.Features, fallback.Features);
        Assert.Equal(style.Language, fallback.Language);

        var expected = TextLayout.CreateLine("ffi", fallback, TestContext.Current.CancellationToken);
        Assert.Equal(3, Assert.Single(expected.Runs).Glyphs.Length);
        Parallel.For(0, 32, _ =>
        {
            var line = TextLayout.CreateLine("ffiAffi", style, TestContext.Current.CancellationToken);
            Assert.Equal([face, style.Face, face], line.Runs.Select(run => run.Face));
            Assert.Equal(2 * expected.Advance + 500, line.Advance);
            Assert.Same(fallback, style.ForFace(face));
        });
    }

    [Theory]
    [InlineData(2)]
    [InlineData(0.5)]
    public void AResizedStyleScalesTheTextOfEveryFont(double factor)
    {
        // A power of two scales a double exactly, so these comparisons need no tolerance.
        var style = MathStyle(12);
        var original = TextLayout.CreateLine(MathText, style, TestContext.Current.CancellationToken);

        var resized = TextLayout.CreateLine(MathText, style.WithSize(12 * factor), TestContext.Current.CancellationToken);

        Assert.Single(original.Runs, run => run.Face == NotoSansMath.Regular);
        Assert.Contains(original.Runs, run => run.Face == DejaVuSans.Regular);
        Assert.Equal(original.Runs.Select(run => run.Face), resized.Runs.Select(run => run.Face));
        Assert.All(original.Runs, run => Assert.Equal(12, run.Size));
        Assert.All(resized.Runs, run => Assert.Equal(12 * factor, run.Size));
        Assert.Equal(
            original.Runs.SelectMany(run => run.Glyphs).Select(glyph => (glyph.GlyphId, glyph.OriginX * factor, glyph.OriginY * factor)),
            resized.Runs.SelectMany(run => run.Glyphs).Select(glyph => (glyph.GlyphId, glyph.OriginX, glyph.OriginY)));
        Assert.Equal(
            (original.Advance * factor, original.Ascent * factor, original.Descent * factor),
            (resized.Advance, resized.Ascent, resized.Descent));

        AssertSame(original, TextLayout.CreateLine(MathText, style, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ManyThreadsCanResizeAStyleAndUseIt()
    {
        double[] sizes = [12, 10.2, 24, 7];
        var expected = sizes.Select(size => TextLayout.CreateLine(MathText, MathStyle(size), TestContext.Current.CancellationToken)).ToArray();
        for (var round = 0; round < 10; round++)
        {
            // The original has the first size. Some threads use it while others resize it.
            var style = MathStyle(sizes[0]);
            var shared = style.WithSize(sizes[1]);
            Parallel.For(0, 40 * sizes.Length, i =>
            {
                var size = i % sizes.Length;
                var resized = size == 1 ? shared : style.WithSize(sizes[size]);
                AssertSame(expected[size], TextLayout.CreateLine(MathText, resized, TestContext.Current.CancellationToken));
            });
        }
    }

    [Fact]
    public void AStylePlansEachScriptOnce()
    {
        var style = new TextStyle(TestFont.Load(Font), 1);
        var latin = style.PlanFor(new(new SourceRange(0, 1), "Latn"));

        Assert.NotSame(latin, style.PlanFor(new(new SourceRange(0, 1), "Cyrl")));
        Assert.Same(latin, style.PlanFor(new(new SourceRange(5, 2), "Latn")));
        Assert.NotSame(latin, new TextStyle(style.Face, 1).PlanFor(new(new SourceRange(0, 1), "Latn")));
    }

    private static TextStyle MathStyle(double size) => new(DejaVuSans.Regular, size) { FallbackFaces = [NotoSansMath.Regular] };

    private static void AssertSame(TextLine expected, TextLine actual)
    {
        Assert.Equal(expected.Runs.SelectMany(run => run.Glyphs), actual.Runs.SelectMany(run => run.Glyphs));
        Assert.Equal(expected.Runs.SelectMany(run => run.TextRanges), actual.Runs.SelectMany(run => run.TextRanges));
        Assert.Equal((expected.Advance, expected.InkBounds), (actual.Advance, actual.InkBounds));
    }
}

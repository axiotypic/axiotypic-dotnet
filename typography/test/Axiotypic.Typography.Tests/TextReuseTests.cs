// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Testing;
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
                    AssertSame(TextLayout.SingleLine(text, styles[i](TestFont.LoadNew(Font)), TestContext.Current.CancellationToken), TextLayout.SingleLine(text, reused[i], TestContext.Current.CancellationToken));
                }
            }
        }

        // Otherwise a mistake could give every style the same line.
        Assert.NotEqual(TextLayout.SingleLine("AV", reused[0], TestContext.Current.CancellationToken).Advance, TextLayout.SingleLine("AV", reused[1], TestContext.Current.CancellationToken).Advance);
        Assert.NotEqual(
            TextLayout.SingleLine("ffi", reused[0], TestContext.Current.CancellationToken).Runs[0].Glyphs.Length,
            TextLayout.SingleLine("ffi", reused[2], TestContext.Current.CancellationToken).Runs[0].Glyphs.Length);
        Assert.NotEqual(
            TextLayout.SingleLine("\u0431", reused[0], TestContext.Current.CancellationToken).Runs[0].Glyphs[0].GlyphId,
            TextLayout.SingleLine("\u0431", reused[3], TestContext.Current.CancellationToken).Runs[0].Glyphs[0].GlyphId);
    }

    [Fact]
    public void ADamagedGlyphIsReportedEveryTime()
    {
        // Glyph 1 is for the letter A, and says that it has contours but ends after its header.
        var file = new TrueTypeFile([], TrueTypeFile.Words(1, 0, 0, 0, 0));
        var style = new TextStyle(file.Load(), 1);

        for (var i = 0; i < 3; i++)
        {
            var error = Assert.Throws<TypographyException>(() => TextLayout.SingleLine("A", style, TestContext.Current.CancellationToken));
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
            var error = Assert.Throws<TypographyException>(() => TextLayout.SingleLine(text, style, TestContext.Current.CancellationToken));
            var diagnostic = Assert.Single(error.Diagnostics);
            Assert.Equal(TextDiagnosticCode.UnsupportedFeature, diagnostic.Code);
            Assert.Equal((0, text.Length), (diagnostic.Start, diagnostic.Length));
        }
    }

    [Fact]
    public void ManyThreadsCanSetTextsInANewStyleAtOnce()
    {
        var expected = s_texts.Select(text => TextLayout.SingleLine(text, new(TestFont.Load(Font), 1000), TestContext.Current.CancellationToken)).ToArray();
        for (var round = 0; round < 10; round++)
        {
            var style = new TextStyle(TestFont.LoadNew(Font), 1000);
            Parallel.For(0, 20 * s_texts.Length, i =>
                AssertSame(expected[i % s_texts.Length], TextLayout.SingleLine(s_texts[i % s_texts.Length], style, TestContext.Current.CancellationToken)));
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

        var expected = TextLayout.SingleLine("ffi", fallback, TestContext.Current.CancellationToken);
        Assert.Equal(3, Assert.Single(expected.Runs).Glyphs.Length);
        Parallel.For(0, 32, _ =>
        {
            var line = TextLayout.SingleLine("ffiAffi", style, TestContext.Current.CancellationToken);
            Assert.Equal([face, style.Face, face], line.Runs.Select(run => run.Face));
            Assert.Equal(2 * expected.Advance + 500, line.Advance);
            Assert.Same(fallback, style.ForFace(face));
        });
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

    private static void AssertSame(TextLine expected, TextLine actual)
    {
        Assert.Equal(expected.Runs.SelectMany(run => run.Glyphs), actual.Runs.SelectMany(run => run.Glyphs));
        Assert.Equal(expected.Runs.SelectMany(run => run.TextRanges), actual.Runs.SelectMany(run => run.TextRanges));
        Assert.Equal((expected.Advance, expected.InkBounds), (actual.Advance, actual.InkBounds));
    }
}

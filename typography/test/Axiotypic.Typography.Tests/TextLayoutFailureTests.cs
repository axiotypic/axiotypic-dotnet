// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.ExceptionServices;

namespace Axiotypic.Typography.Tests;

/// <summary>Checks that an ordinary failure reaches the caller as a value, without an exception inside the library.</summary>
public class TextLayoutFailureTests
{
    private static readonly FontFace s_noto = TestFont.Load("NotoSans-Regular.ttf");
    private static readonly FontFace s_dejaVu = TestFont.Load("DejaVuSans.ttf");

    /// <summary>A text, and the code, start and length of each problem in it, in order.</summary>
    public static TheoryData<string, (TextDiagnosticCode Code, int Start, int Length)[]> Failures => new()
    {
        { "a\tb", [(TextDiagnosticCode.MissingGlyph, 1, 1)] },
        { "a\u2200b", [(TextDiagnosticCode.MissingGlyph, 1, 1)] },
        { "a\u05D0b", [(TextDiagnosticCode.UnsupportedScript, 1, 1)] },
        { "a\u05B8b", [(TextDiagnosticCode.UnsupportedScript, 0, 2)] },
        { "a\uD800b\uDC00", [(TextDiagnosticCode.InvalidText, 1, 1), (TextDiagnosticCode.InvalidText, 3, 1)] },
        { "a\r\nb\n\t", [(TextDiagnosticCode.LineBreak, 1, 2), (TextDiagnosticCode.LineBreak, 4, 1)] },
        {
            "a\uFE0Fb\t\u05D0",
            [
                (TextDiagnosticCode.UnsupportedPresentation, 0, 2), (TextDiagnosticCode.MissingGlyph, 3, 1),
                (TextDiagnosticCode.UnsupportedScript, 4, 1),
            ]
        },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public void AnOrdinaryFailureThrowsNothingAndReportsTheSame(
        string text, (TextDiagnosticCode Code, int Start, int Length)[] expected)
    {
        var diagnostics = AssertFailsWithoutThrowing(text, new(s_noto, 12));

        Assert.Equal(expected, diagnostics.Select(problem => (problem.Code, problem.Start, problem.Length)));
    }

    [Fact]
    public void AFailureWithAFallbackThrowsNothingAndNamesBothFaces()
    {
        // DejaVu Sans supplies the first symbol. Neither font has the second one.
        var diagnostics = AssertFailsWithoutThrowing(
            "a\u2200\U0001F9FF", new(s_noto, 12) { FallbackFaces = [s_dejaVu] });

        var problem = Assert.Single(diagnostics);
        Assert.Equal((TextDiagnosticCode.MissingGlyph, 2, 2), (problem.Code, problem.Start, problem.Length));
        Assert.Equal([s_noto, s_dejaVu], problem.Faces);
    }

    [Fact]
    public void ALineBreakThrowsNothingWithReplacement()
    {
        var diagnostics = AssertFailsWithoutThrowing("a\nb\t", new(s_noto, 12) { UnsupportedText = UnsupportedText.Replace });

        Assert.Equal(TextDiagnosticCode.LineBreak, Assert.Single(diagnostics).Code);
    }

    [Fact]
    public void AStyleThatTheLibraryDoesNotSupportThrowsNothing()
    {
        var language = AssertFailsWithoutThrowing("ab", new(s_noto, 12) { Language = "tlh" });
        Assert.Equal(TextDiagnosticCode.UnsupportedLanguage, Assert.Single(language).Code);

        var features = AssertFailsWithoutThrowing("ab", new(s_noto, 12) { Features = [new("salt", 1), new("tnum", 2)] });
        Assert.Equal(
            [
                (new FontFeature("salt", 1), UnsupportedFeatureReason.UnsupportedTag),
                (new FontFeature("tnum", 2), UnsupportedFeatureReason.UnsupportedValue),
            ],
            features.Select(problem => (problem.Feature!, problem.FeatureReason!.Value)));
        Assert.All(features, problem =>
        {
            Assert.Equal(TextDiagnosticCode.UnsupportedFeature, problem.Code);
            Assert.Null(problem.Face);
            Assert.Empty(problem.Faces);
        });
    }

    [Fact]
    public void AReplacementThrowsNothing()
    {
        var style = new TextStyle(s_noto, 12) { UnsupportedText = UnsupportedText.Replace };
        TextLine? line = null;
        ImmutableArray<TextDiagnostic> diagnostics = [];

        Assert.Equal(0, CountExceptions(() => Assert.True(TextLayout.TrySingleLine("a\t\u05D0\uD800", style, out line, out diagnostics))));

        Assert.Equal(line!.Diagnostics, diagnostics);
        Assert.Equal(
            [TextDiagnosticCode.MissingGlyph, TextDiagnosticCode.UnsupportedScript, TextDiagnosticCode.InvalidText],
            diagnostics.Select(problem => problem.Code));
    }

    private static ImmutableArray<TextDiagnostic> AssertFailsWithoutThrowing(string text, TextStyle style)
    {
        var isSet = true;
        TextLine? line = null;
        ImmutableArray<TextDiagnostic> diagnostics = [];
        Assert.Equal(0, CountExceptions(() => isSet = TextLayout.TrySingleLine(text, style, out line, out diagnostics)));
        Assert.False(isSet);
        Assert.Null(line);

        // The other method throws once, which also shows that the count works.
        TypographyException? exception = null;
        Assert.Equal(1, CountExceptions(() => exception = Assert.Throws<TypographyException>(
            () => TextLayout.SingleLine(text, style, TestContext.Current.CancellationToken))));
        Assert.Equal(exception!.Diagnostics.Select(Describe), diagnostics.Select(Describe));
        Assert.Equal(exception.Diagnostics.SelectMany(problem => problem.Faces), diagnostics.SelectMany(problem => problem.Faces));
        return diagnostics;

        static object Describe(TextDiagnostic d) =>
            (d.Code, d.Message, d.Start, d.Length, d.Script, d.Feature, d.FeatureReason, d.Face, d.Faces.Length);
    }

    // The runtime raises the event on the thread that throws, before it looks for a handler. Other tests run on other
    // threads, so their exceptions do not count.
    private static int CountExceptions(Action action)
    {
        var thread = Environment.CurrentManagedThreadId;
        var count = 0;
        AppDomain.CurrentDomain.FirstChanceException += Count;
        try
        {
            action();
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Count;
        }

        return count;

        void Count(object? sender, FirstChanceExceptionEventArgs e)
        {
            if (Environment.CurrentManagedThreadId == thread)
            {
                count++;
            }
        }
    }
}

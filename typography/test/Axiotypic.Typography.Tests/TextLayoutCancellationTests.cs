// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Testing;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Typography.Tests;

public class TextLayoutCancellationTests
{
    private const string Text = "AV office \u0416 fi";

    [Theory]
    [InlineData("AV office", UnsupportedText.Reject, true, 0)]
    [InlineData("", UnsupportedText.Reject, true, 0)]
    [InlineData("A\uE000B", UnsupportedText.Replace, true, 1)]
    [InlineData("A\uE000B", UnsupportedText.Reject, false, 1)]
    [InlineData("a\nb", UnsupportedText.Replace, false, 1)]
    public void ATokenThatIsNotCanceledChangesNothing(string text, UnsupportedText unsupported, bool isSet, int problems)
    {
        var style = new TextStyle(DejaVuSans.Regular, 12) { UnsupportedText = unsupported };
        using var source = new CancellationTokenSource();

        Assert.Equal(isSet, TextLayout.TrySingleLine(text, style, out var expected, out var reasons));
        Assert.Equal(problems, reasons.Length);

        foreach (var token in new[] { CancellationToken.None, source.Token })
        {
            if (TextLayout.TrySingleLine(text, style, token, out var line, out var diagnostics))
            {
                // The compiler knows here that there is a line.
                Assert.Equal(line.Diagnostics, diagnostics);
                AssertSame(expected!, line);
            }
            else
            {
                Assert.Null(line);
                Assert.Null(expected);
            }

            Assert.Equal(reasons.Select(Describe), diagnostics.Select(Describe));
        }

        static object Describe(TextDiagnostic d) => (d.Code, d.Message, d.Start, d.Length, d.Script);
    }

    // The token comes first, even if the text could not be set.
    [Theory]
    [InlineData("AV office")]
    [InlineData("")]
    [InlineData("a\nb")]
    public void ATokenThatIsAlreadyCanceledStopsBothMethods(string text)
    {
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var token = new CancellationToken(canceled: true);

        AssertCanceled(() => TextLayout.TrySingleLine(text, style, token, out _, out _), token);
        AssertCanceled(() => TextLayout.SingleLine(text, style, token), token);
    }

    [Fact]
    public void AMissingArgumentIsReportedBeforeCancellation()
    {
        var token = new CancellationToken(canceled: true);
        var style = new TextStyle(DejaVuSans.Regular, 12);

        Assert.Throws<ArgumentNullException>("text", () => TextLayout.TrySingleLine(null!, style, token, out _, out _));
        Assert.Throws<ArgumentNullException>("style", () => TextLayout.TrySingleLine("A", null!, token, out _, out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStopPartwayLeavesTheStyleUsable(bool tries)
    {
        using var source = new CancellationTokenSource();
        var style = new TextStyle(ObservedFont.Load(source.Cancel), 12);

        AssertCanceled(() => Set(tries, style, source.Token), source.Token);

        AssertUsable(style);
    }

    // The first face lacks the second letter, so layout is at its second cluster when it needs the other face.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStopAtAFallbackLeavesTheStyleUsable(bool tries)
    {
        using var source = new CancellationTokenSource();
        var latin = TestFont.LoadNew("NotoSans-Regular.ttf");
        const string Mixed = "A\u2200B";
        Assert.False(TextLayout.TrySingleLine(Mixed, new(latin, 12), out _, out _));

        var style = new TextStyle(latin, 12) { FallbackFaces = [ObservedFont.Load(source.Cancel)] };
        AssertCanceled(() => Set(tries, style, source.Token, Mixed), source.Token);

        var fresh = new TextStyle(latin, 12) { FallbackFaces = [DejaVuSans.Regular] };
        var line = TextLayout.SingleLine(Mixed, style, TestContext.Current.CancellationToken);
        Assert.Equal(3, line.Runs.Length);
        AssertSame(TextLayout.SingleLine(Mixed, fresh, TestContext.Current.CancellationToken), line);
    }

    private static void Set(bool tries, TextStyle style, CancellationToken token, string text = Text)
    {
        if (tries)
        {
            _ = TextLayout.TrySingleLine(text, style, token, out _, out _);
        }
        else
        {
            _ = TextLayout.SingleLine(text, style, token);
        }
    }

    private static void AssertCanceled(Action action, CancellationToken token)
    {
        Assert.Equal(token, Assert.Throws<OperationCanceledException>(action).CancellationToken);
    }

    private static void AssertUsable(TextStyle style)
    {
        var expected = TextLayout.SingleLine(
            Text, new TextStyle(DejaVuSans.Regular, style.Size), TestContext.Current.CancellationToken);
        Assert.True(TextLayout.TrySingleLine(
            Text, style, TestContext.Current.CancellationToken, out var line, out ImmutableArray<TextDiagnostic> _));
        AssertSame(expected, line);
    }

    private static void AssertSame(TextLine expected, TextLine actual)
    {
        Assert.Equal(expected.Text, actual.Text);
        Assert.Equal(expected.Advance, actual.Advance);
        Assert.Equal(expected.Ascent, actual.Ascent);
        Assert.Equal(expected.Descent, actual.Descent);
        Assert.Equal(expected.InkBounds, actual.InkBounds);
        Assert.Equal(expected.Runs.Length, actual.Runs.Length);
        foreach (var (one, other) in expected.Runs.Zip(actual.Runs))
        {
            Assert.Equal<PositionedGlyph>(one.Glyphs, other.Glyphs);
        }
    }
}

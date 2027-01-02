// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class LabelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(-2, 2)]
    [InlineData(-4, -2)]
    public void ABlankCustomSignCannotHideNegativeTicks(int start, int end)
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "";
        var panel = Plots.Line([start, end], [0, 1]).WithoutMargins();
        var layout = Figure.Single(panel).Layout(new(640, 480), Figure.DefaultTextStyle(), culture);
        var ticks = layout.Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text).ToArray();
        Assert.StartsWith("-", ticks[0], StringComparison.Ordinal);
        Assert.Distinct(ticks);
    }

    [Fact]
    public void CustomNumberFormattingCannotGiveTwoTicksTheSameLabel()
    {
        // With this sign, -2 and 12 would both read as 12.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "1";
        var panel = Plots.Line([-2, 12], [0, 1]).WithoutMargins();
        var layout = Figure.Single(panel).Layout(new(1600, 480), Figure.DefaultTextStyle(), culture);
        var ticks = layout.Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text).ToArray();
        Assert.Contains("-2", ticks);
        Assert.Contains("12", ticks);
        Assert.Distinct(ticks);
    }

    /// <summary>DejaVu Sans lacks the italic x and the script N, so it cannot draw this title by itself.</summary>
    [Fact]
    public void TheDefaultStyleDrawsMathematicalLetters()
    {
        var figure = Figure.Single(Plots.Points([0, 1], [0, 1]).WithX(Axis.Linear().WithTitle("𝑥 ∼ 𝒩(μ, σ²)")));

        Assert.Empty(figure.Layout(TestContext.Current.CancellationToken).Diagnostics);
        Assert.Empty(figure.Layout(new(320, 240), Figure.DefaultTextStyle(9), CultureInfo.InvariantCulture).Diagnostics);
        var error = Assert.Throws<PlotException>(
            () => figure.Layout(new(640, 480), new(DejaVuSans.Regular, 12), CultureInfo.InvariantCulture));
        Assert.All(error.Diagnostics, problem => Assert.Equal(PlotDiagnosticCode.UnsupportedLabel, problem.Code));
    }

    [Fact]
    public void TheDefaultStyleTriesDejaVuSansFirst()
    {
        var style = Figure.DefaultTextStyle();

        Assert.Equal(12, style.Size);
        Assert.Same(DejaVuSans.Regular, style.Face);
        Assert.Equal([NotoSansMath.Regular], style.FallbackFaces);
        Assert.Equal(9.5, Figure.DefaultTextStyle(9.5).Size);
        Assert.Throws<ArgumentOutOfRangeException>("size", () => Figure.DefaultTextStyle(0));
    }

    [Fact]
    public void ADeclinedScriptStopsLayout()
    {
        var panel = Plots.Points([1, 2], [0, 1]).WithX(Axis.Linear().WithTitle("Dose 漢"));
        var prepared = Figure.Single(panel).Prepare(Token);

        Assert.False(prepared.TryLayout(new SizeD(640, 480), new TextStyle(DejaVuSans.Regular, 12), out var layout, out var problems));
        Assert.Null(layout);
        Assert.Equal("x", Assert.Single(problems).Channel);
        using var output = new MemoryStream();
        var error = Assert.Throws<PlotException>(() => Figure.Single(panel).WriteSvg(output));
        Assert.Equal(0, output.Length);
        Assert.Equal(PlotDiagnosticCode.UnsupportedLabel, Assert.Single(error.Diagnostics).Code);
        Assert.Equal("Dose 漢", problems[0].Label);
        Assert.Equal(5, problems[0].Text!.Start);
    }

    [Fact]
    public void ReplacementsAreReportedForEachLabelWithTheOriginalRange()
    {
        var axis = Axis.Linear().WithTitle("a漢");
        var figure = Figure.Single(Plots.Line([0, 1], [1, 2]).WithX(axis).WithY(axis));
        var style = new TextStyle(DejaVuSans.Regular, 12) { UnsupportedText = UnsupportedText.Replace };
        Assert.True(figure.Prepare(Token).TryLayout(new(640, 480), style, out var layout, out var diagnostics));
        Assert.Equal(diagnostics, layout.Diagnostics);
        Assert.Equal(["x", "y"], diagnostics.Select(problem => problem.Channel));
        Assert.All(diagnostics, problem =>
        {
            Assert.Equal("a漢", problem.Label);
            Assert.Equal((1, 1), (problem.Text!.Start, problem.Text.Length));
        });
    }

    [Theory]
    [InlineData(UnsupportedText.Reject, TextDiagnosticSeverity.Error)]
    [InlineData(UnsupportedText.Replace, TextDiagnosticSeverity.Warning)]
    public void ALabelKeepsTheSeverityAndOrderOfItsTextProblems(UnsupportedText unsupported, TextDiagnosticSeverity severity)
    {
        var figure = Figure.Single(Plots.Points([0, 1], [0, 1])).WithTitle("A\uFE0F漢");
        var style = new TextStyle(DejaVuSans.Regular, 12) { UnsupportedText = unsupported };

        Assert.Equal(unsupported == UnsupportedText.Replace, figure.Prepare(Token).TryLayout(new(640, 480), style, out _, out var problems));
        Assert.Equal(
            [
                (TextDiagnosticCode.UnsupportedPresentation, TextDiagnosticSeverity.Warning, 0, 2),
                (TextDiagnosticCode.UnsupportedScript, severity, 2, 1),
            ],
            problems.Select(problem => (problem.Text!.Code, problem.Text.Severity, problem.Text.Start, problem.Text.Length)));
    }

    [Fact]
    public void TheBundledFaceProducesTheSameBytesOnEveryRunner()
    {
        using var stream = new MemoryStream();
        Figure.Single(Plots.Line([0, 1], [1, 0])).WithTitle("Dose & response").WriteSvg(stream);
        var bytes = stream.ToArray();
        stream.Position = 0;
        var root = XDocument.Load(stream).Root!;
        Assert.Equal("Dose & response", root.Element(root.Name.Namespace + "title")!.Value);
        Assert.NotEmpty(root.Element(root.Name.Namespace + "desc")!.Value);
        Assert.Empty(root.Descendants(root.Name.Namespace + "text"));
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        Assert.Equal("979E8A6052E817F2CFAB596FE990B6C4606DCF6EF1448280CEAE0DD01F6253B0", digest);
    }

    [Fact]
    public void RotatedAndNegativeLabelsProduceTheSameBytesOnEveryRunner()
    {
        var panel = Plots.Line([-1.5, 1.5], [-2.5, 2.5])
            .WithX(Axis.Linear().WithTitle("Dose (mg)"))
            .WithY(Axis.Linear().WithTitle("Response"));
        var figure = Figure.Single(panel);
        var labels = figure.Prepare(Token).Layout(new(640, 480), new(DejaVuSans.Regular, 12), CultureInfo.InvariantCulture, Token).Labels;
        Assert.Contains(labels, label => label.Role == LabelRole.YTitle);
        Assert.Contains(labels, label => label.Role == LabelRole.XTick && label.Text == "-1.5");
        Assert.Contains(labels, label => label.Role == LabelRole.YTick && label.Text.Contains('-', StringComparison.Ordinal));

        using var stream = new MemoryStream();
        figure.WriteSvg(stream);
        Assert.Equal("979160006F690F260A9E57B3F369BA1B140FEA8F9A399DE449EC28BB43EC2DF9", Convert.ToHexString(SHA256.HashData(stream.ToArray())));
    }

    [Fact]
    public void AnArabicDecimalSeparatorStopsLayoutOnlyWhenATickHasDecimals()
    {
        // Set the separator here, because the data for a named culture can differ between platforms.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = "\u066B";
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var size = new SizeD(640, 480);

        var decimals = Figure.Single(Plots.Points([0, 1], [0, 1])).Prepare(Token);
        Assert.False(decimals.TryLayout(size, style, culture, out _, out var problems));
        Assert.All(problems, problem => Assert.Equal(TextDiagnosticCode.UnsupportedScript, problem.Text!.Code));

        var integers = Figure.Single(Plots.Points([0, 100], [0, 100])).Prepare(Token);
        Assert.True(integers.TryLayout(size, style, culture, out _, out _));
    }

    [Fact]
    public void ABlankLegendTitleKeepsTheLayerKeyInTheSummary()
    {
        var layer = Mark.RuleX(1).WithKey("reference");
        var panel = Panel.Create(layer);
        var blank = Panel.Create(layer.WithTitle("  "));
        var summary = Figure.Single(panel).Prepare(Token).Summary;
        Assert.Contains("reference", summary, StringComparison.Ordinal);
        Assert.Equal(summary, Figure.Single(blank).Prepare(Token).Summary);
    }

    [Fact]
    public void SvgMetadataReplacesCharactersThatXmlCannotRepresent()
    {
        var layer = Mark.RuleX(1).WithKey("x\u0001<one>\U0001F4C8");
        var figure = Figure.Single(Panel.Create(layer)).WithTitle("A\u0002B");
        var style = new TextStyle(DejaVuSans.Regular, 12) { UnsupportedText = UnsupportedText.Replace };
        using var output = new MemoryStream();
        figure.Layout(new(640, 480), style, CultureInfo.InvariantCulture).WriteSvg(output);
        output.Position = 0;
        var root = XDocument.Load(output).Root!;
        Assert.Equal("A\uFFFDB", root.Element(root.Name.Namespace + "title")!.Value);
        Assert.Contains("x\uFFFD<one>\U0001F4C8", root.Element(root.Name.Namespace + "desc")!.Value, StringComparison.Ordinal);
        Assert.DoesNotContain(root.Descendants(), item => item.Name.LocalName == "one");
    }

    [Fact]
    public void ACustomSignAndDecimalSeparatorAreEachInsertedOnce()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "neg.";
        culture.NumberFormat.NumberDecimalSeparator = "-";
        var text = new LabelMeasurer(new(DejaVuSans.Regular, 12), culture, TestContext.Current.CancellationToken);
        Assert.Equal("neg.1-25eneg.10", text.Format("-1.25e-10"));
    }

    [Fact]
    public void EachDistinctLegendSampleReportsItsReplacedLabel()
    {
        var rule = Mark.RuleY(1).WithTitle("Value 漢");
        var panel = Panel.Create(rule, rule, rule.WithLineWidth(4));
        var style = new TextStyle(DejaVuSans.Regular, 12) { UnsupportedText = UnsupportedText.Replace };
        var layout = Figure.Single(panel).Prepare(Token).Layout(new(640, 480), style, CultureInfo.InvariantCulture, Token);
        Assert.Equal(2, layout.Labels.Count(label => label.Role == LabelRole.Legend));
        Assert.Equal(["legend", "legend"], layout.Diagnostics.Select(problem => problem.Channel));
    }

    [Fact]
    public void ANewTickLabelCanIncreaseTheLineHeightAfterTheFirstAttempt()
    {
        // Only the labels of the second step have a decimal separator. This one needs the taller fallback font.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = "𝒩";
        var style = Figure.DefaultTextStyle();
        var panel = Plots.Points([0, 10], [0, 10]).WithoutMargins();
        var layout = Figure.Single(panel).Prepare(Token).Layout(new(265, 220), style, culture, Token);

        var label = Assert.Single(layout.Labels, item => item.Role == LabelRole.XTick && item.Text == "2𝒩5");
        var line = TextLayout.SingleLine(label.Text, style, Token);
        Assert.True(label.Box.Height >= line.Ascent + line.Descent, $"{label.Box.Height} < {line.Ascent + line.Descent}");
    }

    [Fact]
    public void OnlyTickLabelsUseTheSelectedCulture()
    {
        var figure = Figure.Single(Plots.Points([0, 1], [0, 1]));
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        var size = new SizeD(640.5, 480);
        var layout = figure.Prepare(Token).Layout(size, style, culture, Token);
        Assert.Contains(layout.Labels, label => label.Text == "0,2");
        using var output = new MemoryStream();
        figure.Layout(size, style, culture).WriteSvg(output);
        output.Position = 0;
        Assert.Equal("640.5", XDocument.Load(output).Root!.Attribute("width")!.Value);
    }
}

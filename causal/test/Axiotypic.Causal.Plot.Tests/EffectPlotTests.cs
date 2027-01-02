// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Plot.Tests;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Causal.Plot;

public sealed class EffectPlotTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const string Control = "tutoring = 0";
    private const string Treated = "tutoring = 1";
    private const string Target = "All 200 training rows, equally weighted";
    private static readonly SizeD Size = new(840, 400);
    private static readonly TextStyle Style = new(DejaVuSans.Regular, 14);

    [Fact]
    public void AnEffectPlotUsesItsFiguresContent()
    {
        var plot = CausalPlot.Effects(Estimate(0.45, 0.60, 0.15, EffectInterval.Confidence, 0.0059, 0.2941));
        Assert.Equal(plot.Figure.ToString(), plot.ToString());
        Assert.Equal(TextContentWriter.Render(plot), plot.ToString());
        var image = Assert.IsType<ImageBlock>(Assert.Single(plot.ToContent(ContentOptions.Default).Blocks));
        Assert.Equal(Target, image.Title);
        Assert.Equal(plot.Summary, image.Description);
        const string Interval = "Confidence interval from 0.0059 to 0.2941.";
        Assert.Contains(Interval, plot.ToString(), StringComparison.Ordinal);
        Assert.Contains(Interval, MarkdownContentWriter.Render(plot), StringComparison.Ordinal);
        Assert.Contains(Interval, HtmlContentWriter.Render(plot), StringComparison.Ordinal);
        using var expected = new MemoryStream();
        using var actual = new MemoryStream();
        plot.Figure.WriteSvg(expected);
        image.Source.WriteTo(actual);
        Assert.Equal(expected.ToArray(), actual.ToArray());

        var custom = RichContent.Create(new ParagraphBlock("Alternative"));
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<Figure>((figure, _) => ReferenceEquals(figure, plot.Figure)
                ? custom : throw new InvalidOperationException()),
        };
        Assert.Same(custom, options.GetContent(plot));
    }

    [Fact]
    public void AFormatterForFigureCanAddACaptionAndOneForThePlotComesFirst()
    {
        var plot = CausalPlot.Effects(Estimate(0.45, 0.60, 0.15));
        var captions = ContentFormatters.Empty.With<Figure>((figure, inner) =>
            RichContent.Create([new ParagraphBlock("Caption"), .. inner.GetContent(figure).Blocks]));
        var blocks = plot.ToContent(new() { Formatters = captions }).Blocks;
        Assert.Equal(2, blocks.Length);
        Assert.Equal("Caption\n", blocks[0].ToString());
        Assert.Equal(plot.Summary, Assert.IsType<ImageBlock>(blocks[1]).Description);

        var formatters = ContentFormatters.Empty
            .With<EffectPlot>((effects, _) => effects.ToContent(ContentOptions.Default))
            .With<Figure>((_, _) => throw new InvalidOperationException());
        var content = new ContentOptions { Formatters = formatters }.GetContent(plot);
        Assert.Equal(plot.Summary, Assert.IsType<ImageBlock>(Assert.Single(content.Blocks)).Description);
    }

    [Fact]
    public void EachEstimateKeepsItsPointsBoundsAndIntervalKind()
    {
        var first = Estimate(0.45, 0.60, 0.15, EffectInterval.Confidence, 0.0059, 0.2941);
        var second = Estimate(0.47, 0.59, 0.12, EffectInterval.Credible, -0.02, 0.26);
        var expected = first.Concat(second).ToArray();
        var plot = CausalPlot.Effects(first, second);
        Array.Clear(first);
        Array.Clear(second);

        Assert.Equal(expected, plot.Rows);
        var prepared = plot.Figure.Prepare(Token);
        var methods = Column.Copy(["Frequentist", "Bayesian"]);
        Assert.Equal(Mark.Points(methods, Column.Copy([0.45, 0.47])).WithKey("control").WithTitle(Control).WithMarker(MarkerShape.Disc),
            plot.Figure.Panels[0].Layers[0]);
        Assert.Equal(Mark.Points(methods, Column.Copy([0.60, 0.59])).WithKey("treated").WithTitle(Treated).WithMarker(MarkerShape.Square),
            plot.Figure.Panels[0].Layers[1]);
        var kinds = new Series<string>(["Confidence interval", "Credible interval"])
            .WithCategories(CategorySet.CreateOrdered("Confidence interval", "Credible interval"));
        Assert.Equal(Mark.Points(Column.FromSeries(kinds), Column.Copy([0.15, 0.12]))
            .WithKey("difference").WithColor(new Rgba32(25, 46, 65, 255)), plot.Figure.Panels[1].Layers[^1]);
        var intervals = prepared.GetTable("intervals");
        Assert.Equal(["Confidence interval", "Credible interval"], intervals.Values<string>("position"));
        Assert.Equal([0.0059, -0.02], intervals.Values<double>("lower"));
        Assert.Equal([0.2941, 0.26], intervals.Values<double>("upper"));
        Assert.Contains("vertical error bars", prepared.Summary, StringComparison.Ordinal);
        Assert.Contains(plot.Figure.Panels[1].Layers, layer => layer.Key == "zero");

        var layout = prepared.Layout(Size, Style, CultureInfo.InvariantCulture, TestContext.Current.CancellationToken);
        Assert.Equal(2, layout.Panels.Length);
        Assert.Empty(layout.Diagnostics);
        using var stream = new MemoryStream();
        layout.WriteSvg(stream);
        var svg = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()));
        Assert.Equal(Target, svg.Root!.Element(svg.Root.Name.Namespace + "title")!.Value);
        Assert.DoesNotContain(svg.Descendants(), element => element.Attribute("stroke-dasharray") is not null);
        var description = svg.Root.Element(svg.Root.Name.Namespace + "desc")!.Value;
        Assert.StartsWith(plot.Summary, description, StringComparison.Ordinal);
        // The SVG writer appends each distinct label drawn on the page to the description.
        var labels = description.Split('\n').Skip(1);
        Assert.Contains(Control, labels);
        Assert.Contains(Treated, labels);
        Assert.Contains($"{Treated} minus {Control}", labels);
        Assert.Contains("Confidence interval", labels);
        Assert.Contains("Credible interval", labels);
        Assert.Contains(Target, labels);
        Assert.Contains($"{Treated} minus {Control}", plot.Summary, StringComparison.Ordinal);
        Assert.Contains("confidence interval", plot.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("credible interval", plot.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("probability", plot.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("zero", plot.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Target, plot.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void EachIntervalShowsItsOwnLevelAndAMissingOneIsNotGuessed()
    {
        // A repeated kind of interval takes the number of its estimate.
        var plot = CausalPlot.Effects(
            WithInterval(UncertaintyInterval.Confidence(level: 0.95, lower: 0.01, upper: 0.29)),
            WithInterval(UncertaintyInterval.Credible(level: 0.9, lower: 0.02, upper: 0.28)),
            WithInterval(UncertaintyInterval.WithUnknownLevel(EffectInterval.Credible, lower: 0.03, upper: 0.27)));
        Assert.Contains("is 0.15. 95% confidence interval from 0.01 to 0.29. Bayesian 2", plot.Summary, StringComparison.Ordinal);
        Assert.Contains("is 0.15. 90% credible interval from 0.02 to 0.28. Bayesian 3", plot.Summary, StringComparison.Ordinal);
        Assert.EndsWith("is 0.15. Credible interval from 0.03 to 0.27. Its level is unknown.", plot.Summary, StringComparison.Ordinal);

        var prepared = plot.Figure.Prepare(Token);
        string[] labels = ["95% confidence interval", "90% credible interval 2", "Credible interval 3"];
        Assert.Equal(labels, prepared.GetTable("intervals").Values<string>("position"));
        var layout = prepared.Layout(Size, Style, CultureInfo.InvariantCulture, Token);
        Assert.Empty(layout.Diagnostics);
        using var stream = new MemoryStream();
        layout.WriteSvg(stream);
        var svg = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()));
        // With three estimates the labels break over several lines, and the writer lists each line.
        var drawn = string.Join(' ', svg.Root!.Element(svg.Root.Name.Namespace + "desc")!.Value.Split('\n').Skip(1));
        Assert.All(labels, label => Assert.Contains(label, drawn, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0.07, "7%")]
    [InlineData(0.975, "97.5%")]
    [InlineData(0.999999, "99.9999%")]
    [InlineData(0.99999999999999989, "99.99999999999999%")]
    public void ALevelIsNotRoundedToAnother(double level, string text)
    {
        var plot = CausalPlot.Effects(WithInterval(UncertaintyInterval.Confidence(level, lower: 0.01, upper: 0.29)));
        Assert.Contains($" {text} confidence interval from", plot.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void ACallersPointsWithTheKeyOfAnInterventionNeedItsMarkerInASharedLegend()
    {
        var effects = CausalPlot.Effects(Estimate(0.45, 0.60, 0.15)).Figure.Panels[0];
        var points = Mark.Points(Column.Copy(["Subgroup"]), Column.Copy([0.52])).WithKey("treated").WithTitle(Treated);

        Assert.False(Share(points).TryPrepare(out _, out var faults));
        Assert.Equal(PlotDiagnosticCode.InvalidData, Assert.Single(faults).Code);
        Assert.True(Share(points.WithMarker(MarkerShape.Square)).TryPrepare(out _, out _));

        Figure Share(Layer layer) => Figure.Grid(1, 2, Panel.Create(layer).WithX(Axis.Category()), effects).WithSharedLegend();
    }

    [Fact]
    public void GaussianMeansKeepTheirScaleAndCannotShareAnAxisWithProbabilities()
    {
        EffectRow[] scores = [
            new(EffectMeasure.ControlMean, -20, Treated, Control, Target),
            new(EffectMeasure.TreatedMean, 30, Treated, Control, Target),
            new(EffectMeasure.MeanDifference, 50, Treated, Control, Target, EffectInterval.Confidence, 40, 60)
        ];
        var plot = CausalPlot.Effects(scores);
        var layout = plot.Figure.Layout(TestContext.Current.CancellationToken);
        var panel = layout.Panels[0];
        Assert.InRange(panel.Y!.ToPosition(-20d), panel.PlotArea.Y, panel.PlotArea.Bottom);
        Assert.InRange(panel.Y.ToPosition(30d), panel.PlotArea.Y, panel.PlotArea.Bottom);
        Assert.Equal(scores, plot.Rows);
        using var output = new MemoryStream();
        layout.WriteSvg(output);
        var svg = XDocument.Parse(Encoding.UTF8.GetString(output.ToArray()));
        var description = svg.Root!.Element(svg.Root.Name.Namespace + "desc")!.Value;
        Assert.Contains("Mean (outcome units)", description, StringComparison.Ordinal);
        Assert.Contains("Mean difference", description, StringComparison.Ordinal);
        Assert.DoesNotContain("probab", description, StringComparison.OrdinalIgnoreCase);
        var probabilities = Estimate(0.2, 0.6, 0.4);
        Assert.Throws<ArgumentException>(() => CausalPlot.Effects(scores, probabilities));
        Assert.Throws<ArgumentException>(() => CausalPlot.Effects([scores[0], scores[1], probabilities[2]]));
    }

    [Fact]
    public void APointEstimateHasNoInventedIntervalAndKeepsZeroInView()
    {
        var rows = Estimate(0.55, 0.15, -0.40);
        var plot = CausalPlot.Effects(rows);
        var prepared = plot.Figure.Prepare(Token);
        Assert.False(prepared.TryGetTable("intervals", out _));
        Assert.DoesNotContain("interval", plot.Summary, StringComparison.OrdinalIgnoreCase);
        var panel = prepared.Layout(Size, Style, CultureInfo.InvariantCulture, TestContext.Current.CancellationToken).Panels[1];
        Assert.True(panel.Y!.ToPosition(0d) > panel.PlotArea.Y);
        Assert.True(panel.Y.ToPosition(-0.40) < panel.PlotArea.Bottom);
    }

    [Fact]
    public void TheSmallestNonzeroDifferenceKeepsTheZeroLineAndIntervalInsideThePanel()
    {
        var rows = Estimate(0, double.Epsilon, double.Epsilon, EffectInterval.Confidence, 0, 2 * double.Epsilon);
        var plot = CausalPlot.Effects(rows);
        var panel = plot.Figure.Layout(TestContext.Current.CancellationToken).Panels[1];

        Assert.True(panel.Y!.ToPosition(0d) < panel.PlotArea.Bottom);
        Assert.True(panel.Y.ToPosition(2 * double.Epsilon) > panel.PlotArea.Y);
    }

    [Fact]
    public void AutomaticLimitsHaveTheDefaultMarginOfPlot()
    {
        // The means span 50. The differences span 60, because the limits include zero.
        var plot = CausalPlot.Effects(Means(-20, 30, EffectInterval.Confidence, 40, 60));
        var summary = plot.Figure.Prepare(Token).Summary;
        Assert.Contains("Mean (outcome units) from -22.5 to 32.5.", summary, StringComparison.Ordinal);
        Assert.Contains("Mean difference from -3 to 63.", summary, StringComparison.Ordinal);
        AxisClearance.Check(Svg(plot), (1, 0));
        AxisClearance.Check(Svg(CausalPlot.Effects(Means(30, -20, EffectInterval.Credible, -60, -40))), (1, 0));
    }

    [Theory]
    [InlineData(0.002, "from -0.998 to 1.002.")]
    [InlineData(0, "from -1 to 1.")]
    [InlineData(-320, "from -340 to -300.")]
    public void EqualMeansShowAtLeastOneUnitAtEachSide(double mean, string limits)
    {
        var plot = CausalPlot.Effects(Means(mean, mean));
        var summary = plot.Figure.Prepare(Token).Summary;
        Assert.Contains("Mean (outcome units) " + limits, summary, StringComparison.Ordinal);
        Assert.Contains("Mean difference from -1 to 1.", summary, StringComparison.Ordinal);
        AxisClearance.Check(Svg(plot), (1, 0));
    }

    [Theory]
    [InlineData(-8e307, 8e307)]
    [InlineData(double.MaxValue, 0)]
    [InlineData(double.MinValue, double.MinValue)]
    [InlineData(double.MaxValue, double.MaxValue)]
    [InlineData(double.Epsilon, 0)]
    public void MeansAtTheLimitsOfADoubleAreClearOfTheAxisLines(double control, double treated)
    {
        AxisClearance.Check(Svg(CausalPlot.Effects(Means(control, treated))), (1, 0));
    }

    [Fact]
    public void AdjacentMeansLeaveSpaceForBothMarkers()
    {
        double treated = double.BitIncrement(1);
        EffectRow[] rows = [
            new(EffectMeasure.ControlMean, 1, Treated, Control, Target),
            new(EffectMeasure.TreatedMean, treated, Treated, Control, Target),
            new(EffectMeasure.MeanDifference, treated - 1, Treated, Control, Target)
        ];
        var plot = CausalPlot.Effects(rows);
        var panel = plot.Figure.Layout(TestContext.Current.CancellationToken).Panels[0];

        Assert.True(panel.Y!.ToPosition(1d) < panel.PlotArea.Bottom);
        Assert.True(panel.Y.ToPosition(treated) > panel.PlotArea.Y);
    }

    [Fact]
    public void TwoZeroDifferencesHaveSeparatePositionsAndAVisibleReference()
    {
        var plot = CausalPlot.Effects(Estimate(0.4, 0.4, 0), Estimate(0.6, 0.6, 0));
        var prepared = plot.Figure.Prepare(Token);
        Assert.Contains("Estimate 1, Estimate 2", prepared.Summary, StringComparison.Ordinal);
        Assert.Contains("Point estimate 1, Point estimate 2", prepared.Summary, StringComparison.Ordinal);
        var layout = prepared.Layout(Size, Style, CultureInfo.InvariantCulture, TestContext.Current.CancellationToken);
        var panel = layout.Panels[1];
        double zero = panel.Y!.ToPosition(0d);
        Assert.True(panel.PlotArea.Y < zero && zero < panel.PlotArea.Bottom);
    }

    [Fact]
    public void APointEstimateBeforeAnIntervalKeepsItsPlaceInBothPanels()
    {
        var point = Estimate(0.4, 0.6, 0.2);
        var confidence = Estimate(0.45, 0.6, 0.15, EffectInterval.Confidence, 0.01, 0.29);
        var plot = CausalPlot.Effects(point, confidence);
        var prepared = plot.Figure.Prepare(Token);
        Assert.Contains("Estimate, Frequentist", prepared.Summary, StringComparison.Ordinal);
        Assert.Contains("Point estimate, Confidence interval", prepared.Summary, StringComparison.Ordinal);
        Assert.Equal(["Confidence interval"], prepared.GetTable("intervals").Values<string>("position"));
    }

    [Fact]
    public void TheSvgDistinguishesInterventionLabelsWithCharactersForbiddenInXml()
    {
        const string First = "A\uFFFE";
        const string Second = "A\uFFFF";
        EffectRow[] rows = [
            new(EffectMeasure.ControlProbability, 0.4, Second, First, Target),
            new(EffectMeasure.TreatedProbability, 0.6, Second, First, Target),
            new(EffectMeasure.ProbabilityDifference, 0.2, Second, First, Target)
        ];
        var plot = CausalPlot.Effects(rows);
        using var output = new MemoryStream();
        plot.Figure.Layout(TestContext.Current.CancellationToken).WriteSvg(output);
        output.Position = 0;
        var svg = XElement.Load(output);
        var description = svg.Element(svg.Name.Namespace + "desc")!.Value;

        Assert.Contains(@"A\uFFFF minus A\uFFFE", description, StringComparison.Ordinal);
        Assert.Equal(First, plot.Rows[0].Control);
        Assert.Equal(Second, plot.Rows[0].Treated);
    }

    [Fact]
    public void AReversedContrastOrDifferentTargetCannotShareAnAxis()
    {
        var rows = Estimate(0.4, 0.6, 0.2);
        var other = Estimate(0.4, 0.6, 0.2);
        other[2] = new(EffectMeasure.ProbabilityDifference, -0.2, Control, Treated, Target);
        Assert.Throws<ArgumentException>(() => CausalPlot.Effects(rows, other));
        other[2] = new(EffectMeasure.ProbabilityDifference, 0.2, Treated, Control, "Selected rows");
        Assert.Throws<ArgumentException>(() => CausalPlot.Effects(rows, other));
        Assert.Throws<ArgumentException>(() => CausalPlot.Effects(rows, Estimate(0.5, 0.6, 0.1, target: "Other students")));
    }

    [Fact]
    public void AFailedOrIncompleteEstimateCannotAppearAsZero()
    {
        var rows = Estimate(0.4, 0.6, 0.2);
        Assert.Throws<ArgumentException>(() => CausalPlot.Effects());
        Assert.Throws<ArgumentException>(() => CausalPlot.Effects(rows, []));
        Assert.Throws<ArgumentException>(() => CausalPlot.Effects([rows[0], rows[0], rows[2]]));
        Assert.Throws<ArgumentException>(() => CausalPlot.Effects([rows[0], rows[1], null!]));
    }

    private static string Svg(EffectPlot plot)
    {
        using var stream = new MemoryStream();
        plot.Figure.WriteSvg(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static EffectRow[] WithInterval(UncertaintyInterval interval)
    {
        var labels = new EffectLabels { Treated = Treated, Control = Control, Target = Target };
        return [
            new(EffectMeasure.ControlProbability, 0.45, labels),
            new(EffectMeasure.TreatedProbability, 0.6, labels),
            new(EffectMeasure.ProbabilityDifference, 0.15, labels, interval)
        ];
    }

    private static EffectRow[] Means(double control, double treated,
        EffectInterval interval = EffectInterval.None, double? lower = null, double? upper = null) =>
        [
            new(EffectMeasure.ControlMean, control, Treated, Control, Target),
            new(EffectMeasure.TreatedMean, treated, Treated, Control, Target),
            new(EffectMeasure.MeanDifference, treated - control, Treated, Control, Target, interval, lower, upper)
        ];

    private static EffectRow[] Estimate(double control, double treated, double difference,
        EffectInterval interval = EffectInterval.None, double? lower = null, double? upper = null, string target = Target) =>
        [
            new(EffectMeasure.ControlProbability, control, Treated, Control, target),
            new(EffectMeasure.TreatedProbability, treated, Treated, Control, target),
            new(EffectMeasure.ProbabilityDifference, difference, Treated, Control, target, interval, lower, upper)
        ];
}

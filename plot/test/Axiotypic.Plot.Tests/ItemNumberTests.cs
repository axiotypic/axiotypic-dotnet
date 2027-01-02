// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Plot.Tests;

public class ItemNumberTests
{
    private static readonly FixedTextMeasurer _text = new();

    [Fact]
    public void ABarKeepsTheNumberOfItsRowWhenEarlierRowsShowNothing()
    {
        string[] regions = ["North", "East", "South", "West"];

        // North has no height and South has no value.
        Assert.Equal([("fill", 1), ("fill", 3)], Read(Mark.Bars(regions, [0, 5, double.NaN, 4])));
        Assert.Equal([("fill", 0), ("fill", 1), ("fill", 2), ("fill", 3)], Read(Mark.Bars(regions, [3, 5, 2, 4])));
    }

    [Fact]
    public void AStackedBarKeepsTheNumberOfItsRow()
    {
        string[] regions = ["North", "East", "South"];
        var panel = Panel.Create(Mark.Bars(regions, [1, 2, 3]).WithKey("first"), Mark.Bars(regions, [0, 2, 3]).WithKey("second"))
            .WithBarLayout(BarLayout.Stacked);

        Assert.Equal([("fill", 1), ("fill", 2)], Read(panel, "second").Where(mark => mark.Kind == "fill"));
    }

    [Fact]
    public void APointKeepsTheNumberOfItsRowWhenEarlierRowsAreNotDrawn()
    {
        // The first point is outside the limits and the second has no value.
        var points = Mark.Points(Column.Copy([20.0, 1, 2, 3]), Column.Copy([1, double.NaN, 3, 4]));
        var limits = Axis.Linear(new Range<double>(0, 10));

        Assert.Equal([("symbol", 2), ("symbol", 3)], Read(Panel.Create(points).WithX(limits), "layer-1"));

        // A series with a title has another kind of marker.
        Assert.Equal([("symbol", 2), ("symbol", 3)], Read(Panel.Create(points.WithTitle("Visits")).WithX(limits), "layer-1"));
    }

    [Fact]
    public void AColoredPointKeepsTheNumberOfItsRow()
    {
        // Row 1 has no position. Row 2 has no color value, so it is drawn in another way.
        var points = Mark.Points(Column.Copy([0, double.NaN, 2, 3, 4]), Column.Copy([0, 1, 2, 3, 4]));
        var colored = points.WithColorValues(Column.FromNullable((double?[])[1, 2, null, 4, 4]));

        Assert.Equal([("symbol", 0), ("symbol", 2), ("symbol", 3), ("symbol", 4)], Read(colored));
        Assert.Equal([("symbol", 0), ("symbol", 2), ("symbol", 3), ("symbol", 4)], Read(colored.WithTitle("Visits")));
    }

    [Fact]
    public void APointOfAQqPlotHasTheNumberOfItsObservationAndNotItsRank()
    {
        Assert.Equal([("symbol", 1), ("symbol", 2), ("symbol", 0)], Read(Mark.QqPlot([3.0, 1.0, 2.0], NormalDistribution.Standard)));
    }

    [Fact]
    public void ACountOrABinHasTheNumberOfItsRowInTheTable()
    {
        // No reading falls between 1 and 2, so the second bin has no shape.
        Assert.Equal([("fill", 0), ("fill", 2)], Read(Mark.Histogram([0.5, 2.5, 2.7], Bins.Edges([0.0, 1, 2, 3]), HistogramScale.Count)));

        // The second category is row 1 of the table, although its only observation is row 2.
        Assert.Equal([("fill", 0), ("fill", 1)], Read(Mark.Counts(Column.Copy(["a", "a", "b"]))));
    }

    [Fact]
    public void ThePatternOfABarHasTheNumberOfTheBar()
    {
        var bars = Mark.Bars(["A", "B", "C"], [0, 5, 4]).WithFillPattern(FillPattern.CrossedLines);

        Assert.Equal([("fill", 1), ("fill", 2), ("picture", 1), ("picture", 2)], Read(bars));
    }

    [Fact]
    public void OnlyTheMarksOfALayerHaveNumbers()
    {
        var bars = Mark.Bars(["A", "B"], [1, 2]).WithTitle("Bars").WithFillPattern(FillPattern.CrossedLines);
        var layout = Layout(Panel.Create(bars, bars.WithTitle("More").WithFillPattern(FillPattern.RisingLines)));

        // The legend shows a sample of each pattern, and the axes and labels are outside every layer.
        Assert.DoesNotContain(NumberSink.Read(layout.Picture), mark => mark.Layer is null or "panel-1");
        Assert.Equal(2, layout.Labels.Count(label => label.Text is "Bars" or "More"));
    }

    private static List<(string Kind, int Item)> Read(Layer layer) => Read(Panel.Create(layer), "layer-1");

    private static List<(string Kind, int Item)> Read(Panel panel, string layer)
    {
        return [.. NumberSink.Read(Layout(panel).Picture).Where(mark => mark.Layer == $"panel-1/{layer}").Select(mark => (mark.Kind, mark.Item))];
    }

    private static PlotLayout Layout(Panel panel)
    {
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(), new(400, 300), _text, out var faults);
        Assert.Empty(faults);
        Assert.NotNull(layout);
        return layout;
    }
}

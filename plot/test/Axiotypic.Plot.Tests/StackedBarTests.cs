// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Testing;

namespace Axiotypic.Plot.Tests;

public class StackedBarTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AStackBuildsItsSourceRowsOnlyOnRequest()
    {
        const int count = 1_000;
        var categories = Enumerable.Range(0, count).ToArray();
        var bars = Mark.Bars(categories, categories);
        var figure = Figure.Single(Panel.Create(bars, bars).WithBarLayout(BarLayout.Stacked));

        // The first read builds an array of source indices for each bar. Preparing the stack can use the runs alone.
        var allocated = AllocationCounter.Allocated(() => figure.Prepare().GetTable("layer-2"), table => table.SourceRows);
        Assert.True(allocated >= count * sizeof(int), $"The first read allocated only {allocated} bytes for {count} bars.");
    }

    [Fact]
    public void AStackKeepsTheNumericSourceOfEachTotalForTheSummary()
    {
        // Only A has a floating-point contribution. The negative stack at B keeps every decimal place.
        var keys = Column.FromSeries(new Series<string>(["A", "B"]).WithCategories(CategorySet.CreateOrdered("A", "B")));
        var first = Mark.Bars(keys, Column.Copy([0.1, double.NaN]));
        var second = Mark.Bars(keys, Column.Copy([1m, -1.000000000000000000000000001m]));
        var bars = Panel.Create(first, second).WithBarLayout(BarLayout.Stacked).WithY(Axis.Linear().WithMargin(0));
        var figure = Figure.Single(bars).Prepare(Token);

        Assert.Contains("Y from -1.000000000000000000000000001 to 1.1.", figure.Summary, StringComparison.Ordinal);
        Assert.Equal("1.1000000000000000055511151231257827021181583404541015625", figure.GetTable("layer-2").ExactValues("end")[0]);
    }

    [Fact]
    public void EachCategoryAccumulatesTheTwoSignsIndependently()
    {
        string[] categories = ["A", "B", "C"];
        var stack = Panel.Create(
            Mark.Bars(categories, [4, -3, 2]),
            Mark.RuleY(1),
            Mark.Bars(categories, [1, -5, -4]),
            Mark.Bars(categories, [-2, 3, 0])).WithBarLayout(BarLayout.Stacked);
        var prepared = Figure.Grid(1, 2, stack, Plots.Bars(["D"], [1])).WithSharedY().Prepare(Token);
        var second = prepared.GetTable("panel-1", "layer-3");
        Assert.Equal([1, -5, -4], second.Values<int>("height"));
        Assert.Equal(["4", "-3", "0"], second.ExactValues("start"));
        Assert.Equal(["5", "-8", "-4"], second.ExactValues("end"));
        var third = prepared.GetTable("panel-1", "layer-4");
        Assert.Equal(["0", "0", "2"], third.ExactValues("start"));
        Assert.Equal(["-2", "3", "2"], third.ExactValues("end"));
        // The bars end at -8 and 5. Neither is the baseline, so both sides have a margin of a twentieth of 13.
        var domain = new PreparedDomain(ExactNumber.FromDecimal(-8.65m), ExactNumber.FromDecimal(5.65m));
        Assert.All(prepared.Panels, panel => Assert.Equal(domain, panel.Y.Domain));
        FixedTextLayout.Create(prepared);
    }

    [Fact]
    public void CountsAndBarsMeetAtTheSameKeyAcrossGapsAndDifferentRowOrders()
    {
        var levels = CategorySet.CreateOrdered(40, 10, 70);
        Column<int> Keys(params int[] values) => Column.FromSeries(new Series<int>(values).WithCategories(levels));
        var first = Mark.Bars(Keys(10, 70, 40), Column.Copy([1, 2, 3]));
        var second = Mark.Bars(Keys(70, 40, 10), Column.FromNullable<int>([4, null, 5]));
        var counts = Mark.Counts(Keys(70, 40, 70), MissingObservationHandling.Omit);
        var empty = Mark.Counts(Keys(), MissingObservationHandling.Omit);
        var panel = Panel.Create(first, second, counts, empty).WithBarLayout(BarLayout.Stacked);
        var prepared = Figure.Single(panel).Prepare(Token);
        var bars = prepared.GetTable("layer-2");
        Assert.Equal([70, 10], bars.Values<int>("category"));
        Assert.Equal([4, 5], bars.Values<int>("height"));
        Assert.Equal([1], bars.OmittedRows);
        Assert.Equal([0, 2], bars.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Equal(["2", "1"], bars.ExactValues("start"));
        Assert.Equal(["6", "6"], bars.ExactValues("end"));
        var frequencies = prepared.GetTable("layer-3");
        Assert.Equal([1, 0, 2], frequencies.Values<int>("count"));
        Assert.Equal([0, 2], frequencies.SourceRows[2]);
        Assert.Equal(["3", "6", "6"], frequencies.ExactValues("start"));
        Assert.Equal(["4", "6", "8"], frequencies.ExactValues("end"));
        var unused = prepared.GetTable("layer-4");
        Assert.Equal(["4", "6", "8"], unused.ExactValues("start"));
        Assert.Equal(["4", "6", "8"], unused.ExactValues("end"));
        Assert.Contains("2 segments, 1 omitted", prepared.Summary, StringComparison.Ordinal);
        FixedTextLayout.Create(prepared);
    }

    [Fact]
    public void SegmentsMeetAfterClippingAndReversal()
    {
        var panel = Stack(2, 3).WithY(Axis.Linear(new Range<int>(1, 4)).Reverse());
        var layout = FixedTextLayout.Create(Figure.Single(panel).Prepare(Token));
        BarGeometry.Check(layout, "#0000ff", 0.1, 0, 0.9, 1.0 / 3);
        BarGeometry.Check(layout, "#ff0000", 0.1, 1.0 / 3, 0.9, 1);
    }

    [Fact]
    public void AdditionPrecedesTheDisplayTransform()
    {
        var panel = Stack(1, 3).WithY(Axis.SquareRoot().WithMargin(0));
        var layout = FixedTextLayout.Create(Figure.Single(panel).Prepare(Token));
        BarGeometry.Check(layout, "#0000ff", 0.1, 0.5, 0.9, 1);
        BarGeometry.Check(layout, "#ff0000", 0.1, 0, 0.9, 0.5);
        Assert.False(Figure.Single(panel.WithY(Axis.Log10())).TryPrepare(out _, out _));
        Assert.False(Figure.Single(Stack(-1, 2).WithY(Axis.SquareRoot())).TryPrepare(out _, out _));
    }

    [Fact]
    public void ExactEndsCanExceedTheLargestInputAndTinySegmentsReportLostPrecision()
    {
        var large = Mark.Bars(["A"], [long.MaxValue]);
        var panel = Panel.Create(large, large).WithBarLayout(BarLayout.Stacked);
        var prepared = Figure.Single(panel).Prepare(Token);
        Assert.Equal(["18446744073709551614"], prepared.GetTable("layer-2").ExactValues("end"));
        FixedTextLayout.Create(prepared);

        var small = Figure.Single(panel.ReplaceLayer("layer-2", Mark.Bars(["A"], [1]))).Prepare(Token);
        Assert.Equal(["9223372036854775808"], small.GetTable("layer-2").ExactValues("end"));
        FigureLayout.Create(small, new(1200, 800), new FixedTextMeasurer(), out var diagnostics, TestContext.Current.CancellationToken);
        var warning = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        Assert.Equal("y", warning.Channel);
        Assert.Equal(0, warning.Row);
    }

    private static Panel Stack(int first, int second) => Panel.Create(
        Mark.Bars(["A"], [first]).WithColor(Colors.Blue),
        Mark.Bars(["A"], [second]).WithColor(Colors.Red)).WithBarLayout(BarLayout.Stacked);
}

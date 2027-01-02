// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Statistics;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks that a reader can find the tables of a figure, and read each one without knowing its types.</summary>
public class PreparedTableTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AHistogramWithoutObservationsInItsBinsHasNoColumnsAndNoRows()
    {
        var table = Read(Mark.Histogram([8, 9], Bins.Edges([0, 1, 4]), HistogramScale.Density));
        Assert.Equal(0, table.RowCount);
        Assert.Empty(table.Names);
        Assert.Equal([0, 1], table.OverflowRows);
        Assert.Throws<ArgumentException>(() => table.GetColumnType("density"));
        Assert.False(table.TryGetValues<double>("density", out var values));
        Assert.False(values.IsDefault);
        Assert.Empty(values);
    }

    [Fact]
    public void AColumnWithoutRowsKeepsItsTypeAndCanBeRead()
    {
        var table = Read(Mark.RangeY([0, 1], [double.NaN, 4], [2, double.NaN], caps: true));
        Assert.Equal(0, table.RowCount);
        Assert.Equal(typeof(int), table.GetColumnType("position"));
        Assert.True(table.TryGetValues<int>("position", out var values));
        Assert.False(values.IsDefault);
        Assert.Empty(values);
    }

    [Fact]
    public void AFractionHasTheTypeDoubleAndExactValues()
    {
        // Five observations in two bins, of widths 1 and 3.
        var table = Read(Mark.Histogram([0, 1, 1, 2, 4], Bins.Edges([0, 1, 4]), HistogramScale.Density));
        Assert.Equal(2, table.RowCount);
        Assert.Equal(["lower", "upper", "count", "density"], table.Names);
        Assert.Equal([typeof(int), typeof(int), typeof(int), typeof(double)], table.Names.Select(table.GetColumnType));
        Assert.True(table.HasExactValues("density"));
        Assert.True(table.TryGetValues<double>("density", out var density));
        Assert.Equal([1 / 5d, 4 / 15d], density);
        Assert.Equal(["0.2", "4/15"], table.ExactValues("density"));
    }

    [Fact]
    public void ACategoryHasTheTypeOfItsKeyAndExactValuesOnlyForNumbers()
    {
        var words = Read(Mark.Counts(["b", "a", "b"]));
        Assert.Equal(2, words.RowCount);
        Assert.Equal(typeof(string), words.GetColumnType("category"));
        Assert.Equal(typeof(int), words.GetColumnType("count"));
        Assert.False(words.HasExactValues("category"));
        Assert.Throws<ArgumentException>(() => words.ExactValues("category"));
        Assert.True(words.TryGetValues<string>("category", out var keys));
        Assert.Equal(words.Values<string>("category"), keys);

        var numbers = Read(Mark.Counts([3L, 5L, 3L]));
        Assert.Equal(typeof(long), numbers.GetColumnType("category"));
        Assert.True(numbers.HasExactValues("category"));
        Assert.Equal(["3", "5"], numbers.ExactValues("category"));
    }

    [Fact]
    public void AViolinAndAHistogramHaveDifferentTypesForTheColumnDensity()
    {
        // A small sample has points and no curve, so this one has ten values.
        double[] sample = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
        var violin = Read(Mark.Violin(sample));
        Assert.Equal(1, violin.RowCount);
        Assert.Equal(typeof(DensityCurve), violin.GetColumnType("density"));
        Assert.False(violin.HasExactValues("density"));
        Assert.False(violin.TryGetValues<double>("density", out _));
        Assert.True(violin.TryGetValues<DensityCurve>("density", out var curves));
        Assert.False(Assert.Single(curves).Points.IsEmpty);

        var histogram = Read(Mark.Histogram(sample, Bins.Edges([0d, 10]), HistogramScale.Density));
        Assert.Equal(typeof(double), histogram.GetColumnType("density"));
        Assert.False(histogram.TryGetValues<DensityCurve>("density", out _));
    }

    [Fact]
    public void AViolinHasACurveForEachCategoryAndAnEmptyOneForPoints()
    {
        // A bandwidth that the caller sets does not reach a category drawn as points.
        string[] routes = [.. Enumerable.Repeat("North", 10), .. Enumerable.Repeat("South", 3)];
        double[] waits = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 4, 5, 7];
        var table = Read(Mark.Violin(routes, waits, new() { Density = new() { Bandwidth = 2 } }));
        Assert.Equal(["density", "points"], table.Values<string>("shape"));
        Assert.Equal([2, double.NaN], table.Values<double>("bandwidth"));
        Assert.Equal([0.8, double.NaN], table.Values<double>("width"));
        Assert.Equal(["5.5", "5"], table.ExactValues("median"));

        var curves = table.Values<DensityCurve>("density");
        Assert.Equal(2, curves.Length);
        Assert.Equal(2, curves[0].Bandwidth);
        Assert.Equal(5.5, curves[0].Mode, 1e-6);
        Assert.Equal(curves[0].Points.Length, curves[0].Heights.Length);
        Assert.True(curves[1].Points.IsEmpty);
        Assert.True(curves[1].Heights.IsEmpty);
        Assert.Equal(double.NaN, curves[1].Bandwidth);
        Assert.Equal(double.NaN, curves[1].Mode);

        Assert.Throws<ArgumentException>("name", () => table.Values<double>("density"));
        Assert.Throws<ArgumentException>("name", () => table.ExactValues("density"));
    }

    [Fact]
    public void ABoxPlotHasAnArrayOfOutliersForEachBox()
    {
        var table = Read(Mark.BoxPlot([90, 10, 10, -20, 10, 10, 90, 10, 10, 10, 10, 10, 10]));
        Assert.Equal(1, table.RowCount);
        Assert.Equal(typeof(ImmutableArray<int>), table.GetColumnType("outliers"));
        Assert.False(table.HasExactValues("outliers"));
        Assert.False(table.TryGetValues<int>("outliers", out _));
        Assert.True(table.TryGetValues<ImmutableArray<int>>("outliers", out var outliers));
        Assert.Equal([90, -20, 90], Assert.Single(outliers));
        Assert.Equal(typeof(double), table.GetColumnType("median"));
    }

    [Fact]
    public void TheRowCountDoesNotComeFromTheSourceRows()
    {
        var table = Read(Mark.FittedLine(LinearRegression.Fit([0, 1, 2], [1d, 3, 5]), new Range<int>(0, 2)));
        Assert.Equal(1, table.RowCount);
        Assert.Empty(table.SourceRows);
    }

    [Fact]
    public void AnUnknownNameOrAnotherTypeGivesFalseAndAnEmptyArray()
    {
        var table = Read(Mark.Counts(["b", "a", "b"]));
        Check(table.TryGetValues<int>("absent", out var absent), absent);
        Check(table.TryGetValues<int>("Count", out var capital), capital);
        Check(table.TryGetValues<long>("count", out var wide), wide);
        Check(table.TryGetValues<object>("category", out var objects), objects);
        Assert.Throws<ArgumentException>(() => table.Values<int>("absent"));
        Assert.Throws<ArgumentException>(() => table.Values<long>("count"));
        Assert.Throws<ArgumentException>(() => table.HasExactValues("absent"));
        Assert.Throws<ArgumentException>(() => table.GetColumnType("absent"));

        Assert.Throws<ArgumentNullException>("name", () => table.TryGetValues<int>(null!, out _));
        Assert.Throws<ArgumentNullException>("name", () => table.GetColumnType(null!));
        Assert.Throws<ArgumentNullException>("name", () => table.HasExactValues(null!));

        static void Check<T>(bool found, ImmutableArray<T> values)
        {
            Assert.False(found);
            Assert.False(values.IsDefault);
            Assert.Empty(values);
        }
    }

    [Fact]
    public void EveryReadOfTheNamesReturnsTheSameArray()
    {
        var table = Read(Mark.Histogram([0, 1, 2], Bins.Edges([0, 1, 2]), HistogramScale.Count));
        Assert.NotEmpty(table.Names);
        Assert.Same(ImmutableCollectionsMarshal.AsArray(table.Names), ImmutableCollectionsMarshal.AsArray(table.Names));

        // The bounds of a stack come from a second table.
        var panel = Panel.Create(Mark.Counts(["b", "a", "b"])).WithBarLayout(BarLayout.Stacked);
        var stacked = Assert.Single(Figure.Single(panel).Prepare(Token).Tables).Table;
        Assert.Equal(["category", "count", "start", "end"], stacked.Names);
        Assert.Same(ImmutableCollectionsMarshal.AsArray(stacked.Names), ImmutableCollectionsMarshal.AsArray(stacked.Names));
    }

    [Fact]
    public void ReadingTheTypesAndTheValuesDoesNotMakeTheSourceRows()
    {
        var made = 0;
        var table = new PreparedTable([new PreparedColumn<int>("x", Column.Copy([1, 2, 3]))], MakeRows, []);
        Assert.Equal(3, table.RowCount);
        Assert.Equal(["x"], table.Names);
        Assert.Equal(typeof(int), table.GetColumnType("x"));
        Assert.True(table.HasExactValues("x"));
        Assert.True(table.TryGetValues<int>("x", out _));
        Assert.Equal(0, made);
        Assert.Equal(3, table.SourceRows.Length);
        Assert.Equal(1, made);

        ImmutableArray<ImmutableArray<int>> MakeRows()
        {
            made++;
            return [[0], [1], [2]];
        }
    }

    [Fact]
    public void AGridListsEachTableUnderARepeatedKey()
    {
        var first = Panel.Create(
            Mark.Points([1, 2], [1, 2]).WithKey("raw"),
            Mark.RangeY([1, 2], [10, 20], [15, 25], caps: false).WithKey("limits"),
            Mark.Step([1, 2], [3, 4], StepPosition.End).WithKey("step"));
        var second = Panel.Create(Mark.RangeY([1, 2, 3], [3d, 4, 5], [5d, 6, 7], caps: false).WithKey("limits"));
        var prepared = Figure.Grid(2, 2, first, null, Plots.Line([1, 2], [3, 4]), second).Prepare(Token);

        Assert.Equal([("panel-1", "limits"), ("panel-1", "step"), ("panel-4", "limits")], prepared.Tables.Select(entry => (entry.PanelKey, entry.Key)));
        Assert.Equal([2, 2, 3], prepared.Tables.Select(entry => entry.Table.RowCount));
        Assert.Equal([typeof(int), typeof(double)],
            prepared.Tables.Where(entry => entry.Key == "limits").Select(entry => entry.Table.GetColumnType("lower")));
        Assert.All(prepared.Tables, entry => Assert.Same(prepared.GetTable(entry.PanelKey!, entry.Key), entry.Table));
        Assert.Same(ImmutableCollectionsMarshal.AsArray(prepared.Tables), ImmutableCollectionsMarshal.AsArray(prepared.Tables));

        // The list does not change what a lookup by key alone does.
        Assert.False(prepared.TryGetTable("limits", out _));
        Assert.Throws<ArgumentException>(() => prepared.GetTable("limits"));
    }

    [Fact]
    public void AFigureWithoutTablesHasAnEmptyList()
    {
        var tables = Figure.Single(Plots.Line([1, 2], [3, 4])).Prepare(Token).Tables;
        Assert.False(tables.IsDefault);
        Assert.Empty(tables);
    }

    [Fact]
    public void ASurfaceListsItsTableWithoutAPanelKey()
    {
        var values = new ReadOnlyTensorSpan<double>([1d, 2, 3, 4, 5, 6], [2, 3]);
        var prepared = Figure.Single(Plots.Surface([0, 1, 2], [0, 1], values)).Prepare(Token);
        var entry = Assert.Single(prepared.Tables);
        Assert.Null(entry.PanelKey);
        Assert.Equal("surface", entry.Key);
        Assert.Equal(6, entry.Table.RowCount);
        Assert.Same(prepared.GetTable("surface"), entry.Table);
    }

    [Fact]
    public void AViewListsTheTablesOfTheWholeFigure()
    {
        var prepared = Figure.Single(Plots.Histogram([0, 1, 2], Bins.Edges([0, 1, 2]), HistogramScale.Count)).Prepare(Token);
        var visible = ViewState.Create(prepared).Apply(ViewAction.ZoomIn).VisibleFigure;
        Assert.NotSame(prepared, visible);
        Assert.Same(Assert.Single(prepared.Tables).Table, Assert.Single(visible.Tables).Table);
    }

    private static PreparedTable Read(Layer layer) => Assert.Single(Figure.Single(Panel.Create(layer)).Prepare(Token).Tables).Table;
}

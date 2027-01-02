// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics;

namespace Axiotypic.Plot.Tests;

public class FactoryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ChangingTheArraysAfterwardsHasNoEffect()
    {
        int[] x = [1, 2];
        double[] y = [3, 4];
        DataPoint<double>[] points = [new(1, 2)];
        var bins = Bins.Edges([0, 5]);
        Panel[] panels =
        [
            Plots.Points(x, y), Plots.Line(x, y), Plots.Points(points), Panel.Create(Mark.Points(x, y), Mark.Line(x, y), Mark.Counts(x)),
            Plots.Counts(x), Plots.Bars(x, y), Plots.Histogram(y, bins, HistogramScale.Count),
        ];
        Panel[] same =
        [
            Plots.Points([1, 2], [3.0, 4]), Plots.Line([1, 2], [3.0, 4]), Plots.Points<double>([new(1, 2)]),
            Panel.Create(Mark.Points([1, 2], [3.0, 4]), Mark.Line([1, 2], [3.0, 4]), Mark.Counts([1, 2])),
            Plots.Counts([1, 2]), Plots.Bars([1, 2], [3.0, 4]), Plots.Histogram([3.0, 4], bins, HistogramScale.Count),
        ];

        x.AsSpan().Clear();
        y.AsSpan().Clear();
        points.AsSpan().Clear();

        Assert.Equal(same, panels);
    }

    [Fact]
    public void TheSameArraysMakeAPanelAndALayer()
    {
        int[] x = [1, 2, 3];
        double[] y = [2, 4, 3];

        var panel = Plots.Line(x, y).Add(Mark.Points(x, y));

        var (columnX, columnY) = (Column.Copy(x), Column.Copy(y));
        Assert.Equal(Panel.Create(Mark.Line(columnX, columnY), Mark.Points(columnX, columnY)), panel);
    }

    [Fact]
    public void EachArrayOrColumnCallEqualsItsLayer()
    {
        string[] groups = ["b", "a", "c"];
        int[] x = [1, 2, 4];
        double[] y = [3, 5, 8];
        var bins = Bins.Edges([1, 2, 4]);
        var (g, cx, cy) = (Column.Copy(groups), Column.Copy(x), Column.Copy(y));
        const HistogramScale Scale = HistogramScale.Density;
        const MissingObservationHandling Reject = MissingObservationHandling.Reject;
        const MissingObservationHandling Omit = MissingObservationHandling.Omit;

        // Each row has the layer over columns, then every other call that must draw the same.
        (Layer Layer, Layer[] Layers, Panel[] Panels)[] calls =
        [
            (Mark.Points(cx, cy),
                [Mark.Points(x, y), FSharp.Mark.points(x, y), FSharp.Mark.pointsColumns(cx, cy)],
                [Plots.Points(x, y), Plots.Points(cx, cy), FSharp.Plots.points(x, y), FSharp.Plots.pointsColumns(cx, cy)]),
            (Mark.Line(cx, cy),
                [Mark.Line(x, y), FSharp.Mark.line(x, y), FSharp.Mark.lineColumns(cx, cy)],
                [Plots.Line(x, y), Plots.Line(cx, cy), FSharp.Plots.line(x, y), FSharp.Plots.lineColumns(cx, cy)]),
            (Mark.Counts(g),
                [Mark.Counts(groups), FSharp.Mark.countsArray(groups), FSharp.Mark.countsColumn(Reject, g), FSharp.Mark.counts(Reject, g)],
                [Plots.Counts(groups), Plots.Counts(g), FSharp.Plots.countsArray(groups), FSharp.Plots.countsColumn(Reject, g)]),
            (Mark.Counts(g, Omit),
                [FSharp.Mark.countsColumn(Omit, g), FSharp.Mark.counts(Omit, g)],
                [Plots.Counts(g, Omit), FSharp.Plots.countsColumn(Omit, g)]),
            (Mark.Bars(g, cy),
                [Mark.Bars(groups, y), FSharp.Mark.bars(groups, y), FSharp.Mark.barsColumns(g, cy)],
                [Plots.Bars(groups, y), Plots.Bars(g, cy), FSharp.Plots.bars(groups, y), FSharp.Plots.barsColumns(g, cy)]),
            (Mark.Histogram(cx, bins, Scale),
                [Mark.Histogram(x, bins, Scale), FSharp.Mark.histogram(bins, Scale, x), FSharp.Mark.histogramColumn(bins, Scale, Reject, cx)],
                [Plots.Histogram(x, bins, Scale), Plots.Histogram(cx, bins, Scale), FSharp.Plots.histogram(bins, Scale, x),
                    FSharp.Plots.histogramColumn(bins, Scale, Reject, cx)]),
            (Mark.Histogram(cx, bins, Scale, Omit),
                [FSharp.Mark.histogramColumn(bins, Scale, Omit, cx)],
                [Plots.Histogram(cx, bins, Scale, Omit), FSharp.Plots.histogramColumn(bins, Scale, Omit, cx)]),
        ];

        foreach (var (expected, layers, panels) in calls)
        {
            Assert.All(layers, layer => Assert.Equal(expected, layer));
            Assert.All(panels, panel => Assert.Equal(Panel.Create(expected), panel));
        }

        Assert.Equal(calls.Length, calls.Select(call => call.Layer).Distinct().Count());
    }

    [Fact]
    public void CountsAndHistogramsKeepTheRowsOfAnArrayOrColumn()
    {
        string[] groups = ["b", "a", "b"];
        double[] values = [3, 0, 1, 4];
        var bins = Bins.Edges([0.0, 1, 4]);

        foreach (var panel in new[] { Plots.Counts(groups), Plots.Counts(Column.Copy(groups)), Panel.Create(Mark.Counts(groups)) })
        {
            var table = Figure.Single(panel).Prepare(Token).GetTable("layer-1");
            Assert.Equal(["b", "a"], table.Values<string>("category"));
            Assert.Equal([2, 1], table.Values<int>("count"));
            Assert.Equal([0, 2], table.SourceRows[0]);
            Assert.Equal([1], table.SourceRows[1]);
        }

        foreach (var panel in new[]
        {
            Plots.Histogram(values, bins, HistogramScale.Count), Plots.Histogram(Column.Copy(values), bins, HistogramScale.Count),
        })
        {
            var table = Figure.Single(panel).Prepare(Token).GetTable("layer-1");
            Assert.Equal([1, 3], table.Values<int>("count"));
            Assert.Equal([1], table.SourceRows[0]);
            Assert.Equal([0, 2, 3], table.SourceRows[1]);
        }
    }

    [Fact]
    public void AMissingValueIsReportedUnlessAColumnOmitsIt()
    {
        double[] values = [1, double.NaN, 1];
        var column = Column.Copy(values);
        var bins = Bins.Edges([0, 2]);
        Panel[] rejected =
        [
            Plots.Counts(values), Plots.Counts(column), Panel.Create(Mark.Counts(values)),
            Plots.Histogram(values, bins, HistogramScale.Count), Plots.Histogram(column, bins, HistogramScale.Count),
        ];
        Panel[] omitted =
        [
            Plots.Counts(column, MissingObservationHandling.Omit), Plots.Histogram(column, bins, HistogramScale.Count, MissingObservationHandling.Omit),
        ];

        Assert.All(rejected, panel =>
        {
            Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
            var fault = Assert.Single(faults);
            Assert.Equal((PlotDiagnosticCode.InvalidData, "layer-1", "x", 1), (fault.Code, fault.Layer, fault.Channel, fault.Row));
        });
        Assert.All(omitted, panel =>
        {
            var table = Figure.Single(panel).Prepare(Token).GetTable("layer-1");
            Assert.Equal([2], table.Values<int>("count"));
            Assert.Equal([1], table.OmittedRows);
        });
    }

    [Fact]
    public void AColumnOfASeriesKeepsItsUnusedCategories()
    {
        var series = new Series<int>([70, 40, 70]).WithName("stage").WithCategories(CategorySet.CreateOrdered(40, 10, 70));
        var column = Column.FromSeries(series);

        Assert.Equal(Plots.Counts(series), Plots.Counts(column));
        foreach (var panel in new[] { Plots.Counts(column), Plots.Counts(column, MissingObservationHandling.Omit) })
        {
            var table = Figure.Single(panel).Prepare(Token).GetTable("layer-1");
            Assert.Equal([40, 10, 70], table.Values<int>("category"));
            Assert.Equal([1, 0, 2], table.Values<int>("count"));
        }

        // The last height is missing, because a category can have only one.
        var bars = Plots.Bars(column, Column.FromNullable<int>([1, 2, null]));
        var layout = Figure.Single(bars).Layout(TestContext.Current.CancellationToken);
        Assert.Equal(["40", "10", "70"], layout.Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text));
        Assert.Equal("stage", Assert.IsType<PairData<int, int>>(bars.Layers[0].Data).X.Name);
    }

    [Fact]
    public void AMethodGroupConvertsToADelegateForEachInput()
    {
        int[] x = [1, 2];
        double[] y = [3, 4];
        var (cx, cy, series) = (Column.Copy(x), Column.Copy(y), new Series<int>(x));
        Func<int[], double[], Layer> arrays = Mark.Points;
        Func<Column<int>, Column<double>, Layer> columns = Mark.Points;
        Func<int[], Panel> countArray = Plots.Counts;
        Func<IReadOnlySeries<int>, Panel> countSeries = Plots.Counts;
        Func<Column<int>, Column<double>, Panel> bars = Plots.Bars;

        Assert.Equal(columns(cx, cy), arrays(x, y));
        Assert.Equal(countSeries(series), countArray(x));
        Assert.Equal(Plots.Bars(x, y), bars(cx, cy));
        Assert.Equal([Plots.Counts(series)], new[] { series }.Select(Plots.Counts));
    }

    [Fact]
    public void CollectionExpressionsAndNamedArgumentsNeedNoTypeArguments()
    {
        int[] x = [1, 2];
        double[] y = [3, 4];
        var (cx, cy, bins) = (Column.Copy(x), Column.Copy(y), Bins.Edges([0, 5]));

        Assert.Equal(Mark.Points(x, y), Mark.Points([1, 2], [3.0, 4]));
        Assert.Equal(Mark.Line(x, y), Mark.Line(y: [3.0, 4], x: [1, 2]));
        Assert.Equal(Mark.Counts(x), Mark.Counts([1, 2]));
        Assert.Equal(Plots.Counts(x), Plots.Counts(values: [1, 2]));
        Assert.Equal(Plots.Counts(cx, MissingObservationHandling.Omit), Plots.Counts(missing: MissingObservationHandling.Omit, values: cx));
        Assert.Equal(Plots.Bars(x, y), Plots.Bars(heights: cy, categories: cx));
        Assert.Equal(
            Plots.Histogram(y, bins, HistogramScale.Count),
            Plots.Histogram(scale: HistogramScale.Count, bins: bins, values: [3.0, 4]));
    }

    [Fact]
    public void AColumnIsSharedAndNotCopied()
    {
        var (x, y) = (Column.Copy([1, 2]), Column.Copy(["a", "b"]));

        var data = Assert.IsType<PairData<int, string>>(Plots.Points(x, y).Layers[0].WithTitle("a").WithKey("b").Data);

        Assert.Same(x, data.X);
        Assert.Same(y, data.Y);

        var bars = Assert.IsType<PairData<string, int>>(Plots.Bars(y, x).Layers[0].Data);
        Assert.Same(y, bars.X);
        Assert.Same(x, bars.Y);
        Assert.Same(y, Assert.IsType<CountData<string>>(Plots.Counts(y).Layers[0].Data).Values);
        var histogram = Plots.Histogram(x, Bins.Edges([0, 5]), HistogramScale.Count);
        Assert.Same(x, Assert.IsType<HistogramData<int>>(histogram.Layers[0].Data).Values);
    }

    [Fact]
    public void EveryKindOfInputNeedsNoTypeArguments()
    {
        int[] x = [1, 2, 4];
        decimal[] y = [3, 5, 8];
        var (columnX, columnY) = (Column.Copy(x), Column.Copy(y));
        var (seriesX, seriesY) = (new Series<int>(x), new Series<decimal>(y));
        IReadOnlySeries<int> readOnlyX = seriesX;
        var points = Panel.Create(Mark.Points(columnX, columnY));
        var line = Panel.Create(Mark.Line(columnX, columnY));

        Panel[] everyPoints =
        [
            Plots.Points(x, y), Plots.Points([1, 2, 4], [3m, 5m, 8m]), Plots.Points(columnX, columnY),
            Plots.Points(Column.Copy(x.AsSpan()), Column.FromSeries(seriesY)), Plots.Points(seriesX, seriesY), Plots.Points(readOnlyX, seriesY),
        ];
        Panel[] everyLine =
        [
            Plots.Line(x, y), Plots.Line([1, 2, 4], [3m, 5m, 8m]), Plots.Line(columnX, columnY),
            Plots.Line(Column.Copy(x.AsSpan()), Column.FromSeries(seriesY)), Plots.Line(seriesX, seriesY), Plots.Line(readOnlyX, seriesY),
        ];

        Assert.All(everyPoints, panel => Assert.Equal(points, panel));
        Assert.All(everyLine, panel => Assert.Equal(line, panel));
        Assert.NotEqual(points, line);
    }

    [Fact]
    public void ASeriesKeepsItsNameAndItsCategories()
    {
        var x = new Series<int>([10, 40]).WithName("dose").WithCategories(CategorySet.CreateOrdered(40, 10));
        var y = new Series<double>([1, 2]).WithName("response");

        foreach (var panel in new[] { Plots.Points(x, y), Plots.Line(x, y) })
        {
            var data = Assert.IsType<PairData<int, double>>(panel.Layers[0].Data);
            Assert.Equal((Column.FromSeries(x), Column.FromSeries(y)), (data.X, data.Y));
            Assert.Equal(("dose", "response"), (data.X.Name, data.Y.Name));
            Assert.NotNull(data.X.Categories);
        }
    }

    [Fact]
    public void RecordsAreReadOnce()
    {
        var reads = 0;

        var panel = Plots.Points(Read(), row => row, row => $"{row}");

        Assert.Equal(3, reads);
        Assert.Equal(Plots.Points([1, 2, 3], ["1", "2", "3"]), panel);

        IEnumerable<int> Read()
        {
            while (reads < 3)
            {
                yield return ++reads;
            }
        }
    }

    [Fact]
    public void DifferentLengthsAreRejectedByTheFactory()
    {
        const string Message = "The columns need the same length, but x has 2 values and y has 1.";
        int[] x = [1, 2];
        int[] y = [1];
        Func<object>[] calls =
        [
            () => Plots.Points(x, y),
            () => Plots.Points(Column.Copy(x), Column.Copy(y)),
            () => Plots.Points(new Series<int>(x), new Series<int>(y)),
            () => Plots.Line(x, y),
            () => Plots.Line(Column.Copy(x), Column.Copy(y)),
            () => Plots.Line(new Series<int>(x), new Series<int>(y)),
            () => Mark.Points(Column.Copy(x), Column.Copy(y)),
            () => Mark.Line(Column.Copy(x), Column.Copy(y)),
            () => Mark.Points(x, y),
            () => Mark.Line(x, y),
            () => FSharp.Mark.points(x, y),
            () => FSharp.Mark.line(x, y),
        ];

        Assert.All(calls, call =>
            Assert.StartsWith(Message, Assert.Throws<ArgumentException>("y", call).Message, StringComparison.Ordinal));
    }

    [Fact]
    public void BarFactoriesNameTheMissingArgument()
    {
        string[] categories = ["low"];
        int[] heights = [1];
        Assert.Throws<ArgumentNullException>("categories", () => Mark.Bars((string[])null!, heights));
        Assert.Throws<ArgumentNullException>("heights", () => Mark.Bars(categories, (int[])null!));
        Assert.Throws<ArgumentNullException>("categories", () => Mark.Bars((Column<string>)null!, Column.Copy(heights)));
        Assert.Throws<ArgumentNullException>("heights", () => Mark.Bars(Column.Copy(categories), (Column<int>)null!));
        Assert.Throws<ArgumentNullException>("categories", () => Plots.Bars((string[])null!, heights));
        Assert.Throws<ArgumentNullException>("heights", () => Plots.Bars(categories, (int[])null!));
        Assert.Throws<ArgumentNullException>("categories", () => Plots.Bars((Column<string>)null!, Column.Copy(heights)));
        Assert.Throws<ArgumentNullException>("heights", () => Plots.Bars(Column.Copy(categories), (Column<int>)null!));
    }

    [Fact]
    public void BarFactoriesReportBothLengthsAndNameTheHeights()
    {
        string[] categories = ["low", "high"];
        int[] heights = [1];
        Func<object>[] calls =
        [
            () => Mark.Bars(categories, heights),
            () => Mark.Bars(Column.Copy(categories), Column.Copy(heights)),
            () => Plots.Bars(categories, heights),
            () => Plots.Bars(Column.Copy(categories), Column.Copy(heights)),
            () => FSharp.Mark.bars(categories, heights),
            () => FSharp.Plots.bars(categories, heights),
            () => FSharp.Plots.barsColumns(Column.Copy(categories), Column.Copy(heights)),
        ];

        Assert.All(calls, call =>
        {
            var error = Assert.Throws<ArgumentException>("heights", call);
            Assert.Contains("categories", error.Message, StringComparison.Ordinal);
            Assert.Contains("2", error.Message, StringComparison.Ordinal);
            Assert.Contains("1", error.Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void EmptyDataIsAccepted()
    {
        // Preparing the figure decides what to show for it.
        Assert.Single(Plots.Points(Array.Empty<int>(), Array.Empty<string>()).Layers);
        Assert.Single(Plots.Points(Array.Empty<DataPoint<double>>()).Layers);
        Assert.Single(Plots.Points(Array.Empty<int>(), row => row, row => row).Layers);
        Assert.Single(Plots.Points(new Series<int>([]), new Series<int>([])).Layers);
        Assert.Single(Plots.Line(new Series<int>([]), new Series<int>([])).Layers);
        Assert.Single(Plots.Counts(Array.Empty<string>()).Layers);
        Assert.Single(Plots.Counts<int>([]).Layers);
        Assert.Single(Plots.Histogram(Array.Empty<double>(), Bins.Edges([0, 1]), HistogramScale.Count).Layers);
        Assert.Equal(Mark.Points<int, double>([], []), Mark.Points(Array.Empty<int>(), Array.Empty<double>()));
    }

    [Fact]
    public void ADomainNeedsFiniteLimits()
    {
        var fit = LinearRegression.Fit<int, double>([0, 1, 10], [10, -7, 22]);
        Range<double>[] bad = [default, new(0, double.PositiveInfinity), new(double.NegativeInfinity, 0)];

        Assert.All(bad, limits =>
        {
            Assert.Throws<ArgumentException>("domain", () => Axis.Linear(limits));
            Assert.Throws<ArgumentException>("domain", () => Mark.FittedLine(fit, limits));
        });
        Assert.Equal(new Domain<decimal>(new(1.5m, 2)), Axis.Linear(new Range<decimal>(1.5m, 2)).Domain);
    }

    [Fact]
    public void AMissingArgumentIsRejected()
    {
        int[] x = [1];
        var (column, series) = (Column.Copy(x), new Series<int>(x));
        var layer = Mark.Points(column, column);

        Assert.Throws<ArgumentNullException>("x", () => Plots.Points((int[])null!, x));
        Assert.Throws<ArgumentNullException>("y", () => Plots.Points(x, (int[])null!));
        Assert.Throws<ArgumentNullException>("x", () => Plots.Points((Column<int>)null!, column));
        Assert.Throws<ArgumentNullException>("y", () => Plots.Points(column, (Column<int>)null!));
        Assert.Throws<ArgumentNullException>("x", () => Plots.Points((IReadOnlySeries<int>)null!, series));
        Assert.Throws<ArgumentNullException>("y", () => Plots.Points(series, (IReadOnlySeries<int>)null!));
        Assert.Throws<ArgumentNullException>("points", () => Plots.Points((DataPoint<int>[])null!));
        Assert.Throws<ArgumentNullException>("rows", () => Plots.Points((int[])null!, row => row, row => row));
        Assert.Throws<ArgumentNullException>("x", () => Plots.Points(x, (Func<int, int>)null!, row => row));
        Assert.Throws<ArgumentNullException>("y", () => Plots.Points(x, row => row, (Func<int, int>)null!));
        Assert.Throws<ArgumentNullException>("x", () => Plots.Line((int[])null!, x));
        Assert.Throws<ArgumentNullException>("y", () => Plots.Line(x, (int[])null!));
        Assert.Throws<ArgumentNullException>("x", () => Plots.Line((Column<int>)null!, column));
        Assert.Throws<ArgumentNullException>("y", () => Plots.Line(column, (Column<int>)null!));
        Assert.Throws<ArgumentNullException>("x", () => Plots.Line((IReadOnlySeries<int>)null!, series));
        Assert.Throws<ArgumentNullException>("y", () => Plots.Line(series, (IReadOnlySeries<int>)null!));
        Assert.Throws<ArgumentNullException>("x", () => Mark.Line((Column<int>)null!, column));
        Assert.Throws<ArgumentNullException>("y", () => Mark.Line(column, (Column<int>)null!));
        Assert.Throws<ArgumentNullException>("x", () => Mark.Points((int[])null!, x));
        Assert.Throws<ArgumentNullException>("y", () => Mark.Points(x, (int[])null!));
        Assert.Throws<ArgumentNullException>("x", () => Mark.Line((int[])null!, x));
        Assert.Throws<ArgumentNullException>("y", () => Mark.Line(x, (int[])null!));
        Assert.Throws<ArgumentNullException>("title", () => layer.WithTitle(null!));
        Assert.Throws<ArgumentNullException>("key", () => layer.WithKey(null!));
        Assert.Throws<ArgumentException>("key", () => layer.WithKey(""));
        Assert.Throws<ArgumentException>("key", () => layer.WithKey(" "));
        Assert.Throws<ArgumentNullException>("title", () => Axis.Linear().WithTitle(null!));

        var bins = Bins.Edges([0, 1]);
        const HistogramScale Scale = HistogramScale.Count;
        Assert.Throws<ArgumentNullException>("values", () => Mark.Counts((int[])null!));
        Assert.Throws<ArgumentNullException>("values", () => Plots.Counts((int[])null!));
        Assert.Throws<ArgumentNullException>("values", () => Plots.Counts((Column<int>)null!));
        Assert.Throws<ArgumentNullException>("values", () => Plots.Counts((IReadOnlySeries<int>)null!));
        Assert.Throws<ArgumentNullException>("values", () => Plots.Histogram((int[])null!, bins, Scale));
        Assert.Throws<ArgumentNullException>("values", () => Plots.Histogram((Column<int>)null!, bins, Scale));
        Assert.Throws<ArgumentNullException>("bins", () => Plots.Histogram(x, null!, Scale));
        Assert.Throws<ArgumentNullException>("bins", () => Plots.Histogram(column, null!, Scale));
    }

    [Fact]
    public void AnUnknownChoiceIsRejected()
    {
        var column = Column.Copy([1]);
        var bins = Bins.Edges([0, 1]);

        Assert.Throws<ArgumentOutOfRangeException>("missing", () => Plots.Counts(column, (MissingObservationHandling)2));
        Assert.Throws<ArgumentOutOfRangeException>("missing", () => Plots.Histogram(column, bins, HistogramScale.Count, (MissingObservationHandling)2));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => Plots.Histogram(column, bins, (HistogramScale)2));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => Plots.Histogram([1], bins, (HistogramScale)2));
    }
}

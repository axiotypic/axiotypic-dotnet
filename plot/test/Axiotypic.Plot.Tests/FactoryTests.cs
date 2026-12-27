// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Plot.Tests;

public class FactoryTests
{
    [Fact]
    public void ChangingTheArraysAfterwardsHasNoEffect()
    {
        int[] x = [1, 2];
        double[] y = [3, 4];
        DataPoint<double>[] points = [new(1, 2)];
        Panel[] panels = [Plots.Points(x, y), Plots.Line(x, y), Plots.Points(points)];
        Panel[] same = [Plots.Points([1, 2], [3.0, 4]), Plots.Line([1, 2], [3.0, 4]), Plots.Points<double>([new(1, 2)])];

        x.AsSpan().Clear();
        y.AsSpan().Clear();
        points.AsSpan().Clear();

        Assert.Equal(same, panels);
    }

    [Fact]
    public void AColumnIsSharedAndNotCopied()
    {
        var (x, y) = (Column.Copy([1, 2]), Column.Copy(["a", "b"]));

        var data = Assert.IsType<PairData<int, string>>(Plots.Points(x, y).Layers[0].WithTitle("a").WithKey("b").Data);

        Assert.Same(x, data.X);
        Assert.Same(y, data.Y);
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
            () => FSharp.Mark.bars(categories, heights),
            () => FSharp.Plots.bars(categories, heights),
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
        Assert.Throws<ArgumentNullException>("title", () => layer.WithTitle(null!));
        Assert.Throws<ArgumentNullException>("key", () => layer.WithKey(null!));
        Assert.Throws<ArgumentException>("key", () => layer.WithKey(""));
        Assert.Throws<ArgumentException>("key", () => layer.WithKey(" "));
        Assert.Throws<ArgumentNullException>("title", () => Axis.Linear().WithTitle(null!));
    }
}

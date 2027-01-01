// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.ObjectModel;
using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.Plot.Tests;

public class EqualityTests
{
    private static readonly int[] _x = [0, 1, 10];
    private static readonly double[] _y = [10, -7, double.NaN];
    private static readonly LinearRegressionResult _fit = LinearRegression.Fit<int, double>([0, 1, 10], [10, -7, 22]);

    [Fact]
    public void TheShortCallEqualsTheExplicitComposition()
    {
        var domain = new Range<int>(0, 10);
        var brief = Figure
            .Single(Plots.Points(_x, _y).Add(Mark.FittedLine(_fit, domain)).WithX(Axis.Linear(domain).WithTitle("Dose")))
            .WithTitle("Response");

        var points = Mark.Points(Column.Copy(_x), Column.Copy(_y));
        var line = Mark.FittedLine(_fit, new Range<int>(0, 10));
        var panel = Panel.Create(points, line).WithX(Axis.Linear(new Range<int>(0, 10)).WithTitle("Dose"));

        AssertEqual(Figure.Single(panel).WithTitle("Response"), brief);
    }

    [Fact]
    public void EveryShortCallEqualsItsExplicitComposition()
    {
        double[] x = [1, 2, 4];
        double[] y = [3, 5, 8];
        var points = Panel.Create(Mark.Points(Column.Copy(x), Column.Copy(y)));
        var line = Panel.Create(Mark.Line(Column.Copy(x), Column.Copy(y)));

        AssertEqual(points, Plots.Points(x, y));
        AssertEqual(points, Plots.Points(Column.Copy(x), Column.Copy(y)));
        AssertEqual(points, Plots.Points<double>([new(1, 3), new(2, 5), new(4, 8)]));
        AssertEqual(points, Plots.Points(x.Zip(y), pair => pair.First, pair => pair.Second));
        AssertEqual(line, Plots.Line(x, y));
        AssertEqual(line, Plots.Line(new Series<double>(x), new Series<double>(y)));

        var (dose, response) = (new Series<double>(x).WithName("dose"), new Series<double>(y).WithName("response"));
        AssertEqual(
            Panel.Create(Mark.Line(Column.FromSeries(dose), Column.FromSeries(response))), Plots.Line(dose, response));
        Assert.NotEqual(line, Plots.Line(dose, response));
    }

    [Fact]
    public void AnyDifferenceMakesFiguresUnequal()
    {
        var panel = Plots.Points(_x, _y);
        var line = Mark.FittedLine(_fit, new Range<int>(0, 10));
        var figure = Figure.Single(panel);
        Figure[] others =
        [
            figure.WithTitle("Response"),
            figure.WithTheme(PlotTheme.Dark),
            figure.WithBackground(Colors.White),
            figure.WithBackground(Colors.Transparent),
            figure.WithLegend(false),
            Figure.Single(Plots.Line(_x, _y)),
            Figure.Single(Plots.Points([0, 1, 11], _y)),
            Figure.Single(Plots.Points([0.0, 1, 10], _y)),
            Figure.Single(Plots.Points(_x, [10, double.NaN, -7])),
            Figure.Single(Plots.Points([0, 1], [10.0, -7])),
            Figure.Single(Panel.Create()),
            Figure.Single(panel.Add(line)),
            Figure.Single(panel.Add(line.WithTitle("Least squares"))),
            Figure.Single(panel.Add(line.WithKey("fit"))),
            Figure.Single(panel.Add(line.WithKey("layer-2"))),
            Figure.Single(panel.Add(Mark.FittedLine(_fit, new Range<int>(0, 11)))),
            Figure.Single(panel.Add(Mark.FittedLine(_fit, new Range<double>(0, 10)))),
            Figure.Single(panel.Add(Mark.FittedLine(_fit with { Slope = 3 }, new Range<int>(0, 10)))),
            Figure.Single(Panel.Create(line, Mark.Points(Column.Copy(_x), Column.Copy(_y)))),
            Figure.Single(panel.WithX(Axis.Linear())),
            Figure.Single(panel.WithY(Axis.Linear())),
            Figure.Single(panel.WithY(Axis.Linear().WithTitle("Response"))),
            Figure.Single(panel.WithY(Axis.Linear(new Range<int>(0, 10)))),
            Figure.Single(panel.WithY(Axis.Linear(new Range<double>(0, 10)))),
        ];

        Assert.All(others, other => Assert.False(figure.Equals(other)));
        Assert.Equal(others.Length, others.Distinct().Count());
        Assert.False(figure.Equals(null));
        Assert.False(figure.Equals(panel));
    }

    [Fact]
    public void ColumnsCompareTheirValuesAndDescription()
    {
        var series = new Series<int>([10, 40]).WithName("stage").WithCategories(CategorySet.CreateOrdered(40, 10));
        series = series.WithValueLabels([new(40, "Draft")]);
        var column = Column.FromSeries(series);
        Column<int>[] others =
        [
            Column.Copy([10, 40]),
            Column.FromSeries(series.WithName("step")),
            Column.FromSeries(series.WithCategories(CategorySet.CreateOrdered(10, 40))),
            Column.FromSeries(series.WithCategories(CategorySet.Create([40, 10]))),
            Column.FromSeries(series.WithValueLabels([new(40, "Review")])),
        ];

        AssertEqual(column, Column.FromSeries(series));
        Assert.All(others, other => Assert.False(column.Equals(other)));
        Assert.Equal(others.Length, others.Distinct().Count());
    }

    [Fact]
    public void ColumnsCompareTheCategoryOfEachRow()
    {
        // The two zeros are equal numbers, but this comparer puts them in categories of their own.
        var comparer = new TotalOrderIeee754Comparer<double>();
        Column<double>[] columns =
        [
            WithCategories([0.0], 0.0, -0.0),
            WithCategories([-0.0], 0.0, -0.0),
            WithCategories([0.0], -0.0, 0.0),
            WithCategories([double.NaN], 0.0, -0.0),
            WithCategories([double.NaN], -0.0, 0.0),
        ];

        Assert.Equal(columns.Length, columns.Distinct().Count());
        Assert.NotEqual(Plots.Points(columns[0], columns[0]), Plots.Points(columns[0], columns[1]));
        AssertEqual(columns[1], WithCategories([-0.0], 0.0, -0.0));
        AssertEqual(columns[3], WithCategories([double.NaN], 0.0, -0.0));

        // The first comparer accepts both spellings of the only category, and the second accepts one.
        var loose = WithText(["low"], new HashSet<string>(["low", "high"], StringComparer.OrdinalIgnoreCase));
        AssertEqual(loose, WithText(["low"], new HashSet<string>(["low", "high"])));
        Assert.NotEqual(loose, WithText(["LOW"], new HashSet<string>(["low", "high"], StringComparer.OrdinalIgnoreCase)));

        // An unordered set can list a missing category, and a set can hide its comparer.
        AssertEqual(WithText(["low", null!], new HashSet<string>([null!, "low"])), WithText(["low", null!], new HashSet<string>([null!, "low"])));
        AssertEqual(WithText(["low"], new ReadOnlySet<string>(new HashSet<string>(["low", "high"]))), loose);
        AssertEqual(WithText(["low"], new SortedSet<string>(["low", "high"])), WithText(["low"], new SortedSet<string>(["low", "high"])));

        Column<double> WithCategories(double[] values, params double[] categories)
        {
            var set = ReadOnlyCategorySet.Create(new HashSet<double>(categories, comparer), comparer);
            return Column.FromSeries(new ReadOnlySeries<double>(values, categories: set));
        }

        static Column<string> WithText(string[] values, IReadOnlySet<string> categories)
        {
            return Column.FromSeries(new ReadOnlySeries<string>(values, categories: ReadOnlyCategorySet.Create(categories)));
        }
    }

    [Fact]
    public void ColumnsEqualToTheSameColumnAreEqual()
    {
        // The only category is a zero. The first and last sets tell the two zeros apart, and the others do not.
        var exact = new TotalOrderIeee754Comparer<double>();
        Column<double>[] columns =
        [
            WithZero(0.0, exact), WithZero(0.0, null), WithZero(-0.0, null), WithZero(-0.0, exact),
        ];

        AssertEqual(columns[0], columns[1]);
        AssertEqual(columns[2], columns[3]);
        Assert.All(columns[..2], column => Assert.All(columns[2..], other => Assert.False(column.Equals(other))));
        Assert.Equal(2, columns.Distinct().Count());
        Assert.Equal(2, columns.Reverse().Distinct().Count());

        static Column<double> WithZero(double zero, IEqualityComparer<double>? comparer)
        {
            var set = ReadOnlyCategorySet.Create(new HashSet<double>([zero], comparer), comparer ?? EqualityComparer<double>.Default);
            return Column.FromSeries(new ReadOnlySeries<double>([], categories: set));
        }
    }

    [Fact]
    public void AChangeToTheEndOfAColumnChangesItsHash()
    {
        var x = Enumerable.Range(0, 10_000).ToArray();
        var y = Array.ConvertAll(x, value => value / 2.0);
        var hashes = Enumerable.Range(0, 200).Select(value =>
        {
            y[^1] = value;
            return Figure.Single(Plots.Points(x, y)).GetHashCode();
        });

        Assert.InRange(hashes.Distinct().Count(), 199, 200);
        AssertEqual(Column.Copy([0.0, double.NaN]), Column.Copy([-0.0, BitConverter.Int64BitsToDouble(0x7FF8_0000_0000_0001)]));
        AssertEqual(Column.Copy<int>([]), Column.Copy(ReadOnlySpan<int>.Empty));
    }

    [Fact]
    public void MissingValuesAreEqualOnlyToMissingValues()
    {
        AssertEqual(Column.Copy([1, double.NaN]), Column.Copy([1, double.NaN]));
        AssertEqual(Column.Copy(["a", null!]), Column.Copy(["a", null!]));
        AssertEqual(Column.Copy([(NaInt<int>)7, NaInt<int>.Na]), Column.Copy([(NaInt<int>)7, NaInt<int>.Na]));

        Assert.NotEqual(Column.Copy([1, double.NaN]), Column.Copy([1.0, 0]));
        Assert.NotEqual(Column.Copy(["a", ""]), Column.Copy(["a", null!]));
    }

    private static void AssertEqual<T>(T expected, T actual)
        where T : class
    {
        Assert.NotSame(expected, actual);
        Assert.True(expected.Equals(actual));
        Assert.True(actual.Equals(expected));
        Assert.Equal(expected.GetHashCode(), actual.GetHashCode());
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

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
            .Single(Plot.Points(_x, _y).Add(Mark.FittedLine(_fit, domain)).WithX(Axis.Linear(domain).WithTitle("Dose")))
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

        AssertEqual(points, Plot.Points(x, y));
        AssertEqual(points, Plot.Points(Column.Copy(x), Column.Copy(y)));
        AssertEqual(points, Plot.Points<double>([new(1, 3), new(2, 5), new(4, 8)]));
        AssertEqual(points, Plot.Points(x.Zip(y), pair => pair.First, pair => pair.Second));
        AssertEqual(line, Plot.Line(x, y));
        AssertEqual(line, Plot.Line(new Series<double>(x), new Series<double>(y)));

        var (dose, response) = (new Series<double>(x).WithName("dose"), new Series<double>(y).WithName("response"));
        AssertEqual(
            Panel.Create(Mark.Line(Column.FromSeries(dose), Column.FromSeries(response))), Plot.Line(dose, response));
        Assert.NotEqual(line, Plot.Line(dose, response));
    }

    [Fact]
    public void AnyDifferenceMakesFiguresUnequal()
    {
        var panel = Plot.Points(_x, _y);
        var line = Mark.FittedLine(_fit, new Range<int>(0, 10));
        var figure = Figure.Single(panel);
        Figure[] others =
        [
            figure.WithTitle("Response"),
            Figure.Single(Plot.Line(_x, _y)),
            Figure.Single(Plot.Points([0, 1, 11], _y)),
            Figure.Single(Plot.Points([0.0, 1, 10], _y)),
            Figure.Single(Plot.Points(_x, [10, double.NaN, -7])),
            Figure.Single(Plot.Points([0, 1], [10.0, -7])),
            Figure.Single(Panel.Create()),
            Figure.Single(panel.Add(line)),
            Figure.Single(panel.Add(line.WithTitle("Least squares"))),
            Figure.Single(panel.Add(line.WithKey("fit"))),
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

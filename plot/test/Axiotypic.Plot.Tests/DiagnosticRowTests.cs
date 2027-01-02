// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics;

namespace Axiotypic.Plot.Tests;

/// <summary>A warning about positions on the page names a row of the caller's data, or none.</summary>
public class DiagnosticRowTests
{
    // Next to this, small numbers all round to one end of the axis.
    private const double Huge = 1e30;

    [Fact]
    public void ARuleHasNoSourceRowDuringPreparation()
    {
        var panel = Panel.Create(Mark.RuleX(0), Mark.RuleX(double.PositiveInfinity), Mark.RuleY(DateTime.MinValue))
            .WithX(Axis.Log10()).WithY(Axis.Utc());
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var problems));
        Assert.Equal(["x", "x", "y"], problems.Select(problem => problem.Channel));
        Assert.All(problems, problem =>
        {
            Assert.Equal(PlotDiagnosticCode.InvalidData, problem.Code);
            Assert.Null(problem.Row);
            Assert.DoesNotContain("row 0", problem.Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void RulesThatShareAPositionHaveNoSourceRow()
    {
        var panel = Panel.Create(Mark.RuleY(1), Mark.RuleY(2)).WithY(Axis.Linear(new Range<double>(0, Huge)));
        Assert.Null(Warn(panel).Row);
    }

    [Fact]
    public void AGridPositionIsNotASourceRowDuringPreparation()
    {
        var curve = Plots.Function(x => -x, new(0, 1), 2).WithX(Axis.Log10()).WithY(Axis.SquareRoot());
        Assert.False(Figure.Single(curve).TryPrepare(out _, out var problems));
        Assert.Equal(["x", "y"], problems.Select(problem => problem.Channel));
        Assert.All(problems, problem =>
        {
            Assert.Equal(PlotDiagnosticCode.InvalidData, problem.Code);
            Assert.Null(problem.Row);
        });
    }

    [Fact]
    public void AnUnusedCategoryHasNoSourceRowForItsZeroCount()
    {
        var sample = new Series<int>([10]).WithCategories(CategorySet.CreateOrdered(10, 20));
        var counts = Plots.Counts(sample).WithY(Axis.Log10());
        Assert.False(Figure.Single(counts).TryPrepare(out _, out var problems));
        Assert.NotEmpty(problems);
        Assert.All(problems, problem => Assert.Null(problem.Row));
    }

    [Fact]
    public void AnEcdfNamesTheFirstRowWithTheValue()
    {
        // In order the values are 0, 1, 5 and the huge one. The first that shares a position with the one before it is 1.
        Assert.Equal(3, Warn(Plots.Ecdf([5, 0, Huge, 1, 1])).Row);
    }

    [Fact]
    public void AnEcdfNamesTheRowOfAProbabilityThatRoundsToZero()
    {
        var tall = Axis.Linear(new Range<double>(0, Huge));
        Assert.Equal(1, Warn(Plots.Ecdf([7, 3, 3]).WithY(tall)).Row);
    }

    [Fact]
    public void ABoxPlotNamesTheRowOfAnOutlierButNoneForAQuartile()
    {
        // The quartiles are 1.5 and 4 units, so the fence is at 7.75 units and the last three sizes are outliers.
        const long unit = 100_000_000_000_000_000;
        long[] values = [0, 1, 10, 1, 1, 10, 2, 2, 2, 3, 3, 3, 4, 4, 20];
        values = Array.ConvertAll(values, value => value * unit);
        values[5]++;
        Assert.Contains(Warn(Plots.BoxPlot(values)).Row, new int?[] { 2, 5 });

        Assert.Null(Warn(Plots.BoxPlot([0, 1, 2, 3, 4]).WithY(Axis.Linear(new Range<double>(0, Huge)))).Row);
    }

    [Fact]
    public void AViolinPlotNamesTheRowOfAPointButNoneForAQuartile()
    {
        // The first row has no value, so a row number is not a place among the points.
        var tall = Axis.Linear(new Range<double>(0, Huge));
        var points = Plots.Violin(Column.Copy(["a", "b", "b"]), Column.Copy([double.NaN, 3, 7]), MissingObservationHandling.Omit);
        Assert.Contains(Warn(points.WithY(tall)).Row, new int?[] { 1, 2 });
        Assert.Null(Warn(Plots.Violin([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]).WithY(tall)).Row);
    }

    [Fact]
    public void AViolinThatCollapsesGivesAWarningWithoutARow()
    {
        // The three quartiles are equal, so only the ends of the curve show that the shape has no height.
        int[] sample = [1, 1, 1, 1, 1, 1, 1, 1, 1, 2];
        var warning = Warn(Plots.Violin(sample).WithY(Axis.Linear(new Range<double>(0, Huge))));
        Assert.Equal(("y", null), (warning.Channel, warning.Row));
        Assert.Contains("violin", warning.Message, StringComparison.Ordinal);

        // A curve that the axis leaves out has nothing to lose.
        FixedTextLayout.Create(Figure.Single(Plots.Violin(sample).WithY(Axis.Linear(new Range<double>(Huge, 2 * Huge)))).Prepare(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AResidualNamesItsObservationEvenAfterAnOmittedPair()
    {
        // The second pair has no residual. The last two share a position, and the last is the third row of the table.
        var residuals = Panel.Create(Mark.Residuals([1, 2, 3, 4], [Huge, double.NaN, 1, 2]));
        Assert.Equal(3, Warn(residuals).Row);
    }

    [Fact]
    public void ACalculatedValueHasNoRow()
    {
        var tall = Axis.Linear(new Range<double>(0, Huge));

        // Two edges of a histogram, a count, and the two ends of a fitted line.
        Assert.Null(Warn(Panel.Create(Mark.Histogram([0.5], Bins.Edges([0, 1, Huge]), HistogramScale.Count))).Row);
        Assert.Null(Warn(Panel.Create(Mark.Counts(Column.Copy(["a", "a"]))).WithY(tall)).Row);

        var fit = LinearRegression.Fit<int, double>([0, 1, 2], [1, 2, 3]);
        Assert.Null(Warn(Panel.Create(Mark.FittedLine(fit, new Range<int>(0, 2))).WithY(tall)).Row);

        // A sample of a function has a place in its grid but no row of data.
        Assert.Null(Warn(Plots.Function(x => x, new Range<double>(0, 2), 3).WithY(tall)).Row);
    }

    private static PlotDiagnostic Warn(Panel panel)
    {
        var layout = FigureLayout.Create(
            Figure.Single(panel).Prepare(), new(1200, 800), new FixedTextMeasurer(), out var diagnostics, TestContext.Current.CancellationToken);
        Assert.NotNull(layout);
        var warning = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        return warning;
    }
}

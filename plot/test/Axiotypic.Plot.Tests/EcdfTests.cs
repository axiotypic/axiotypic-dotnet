// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace Axiotypic.Plot.Tests;

public class EcdfTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TiesKeepSourceOrderAndOmissionsDoNotCountTowardTheDenominator()
    {
        double[] sample = [5, double.NaN, 1, 5, 2, 2, 5];
        var panel = Plots.Ecdf(Column.Copy(sample), MissingObservationHandling.Omit);
        var prepared = Figure.Single(panel).Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal(["value", "count", "probability"], table.Names);
        Assert.Equal([1.0, 2, 5], table.Values<double>("value"));
        Assert.Equal([1, 2, 3], table.Values<int>("count"));
        Assert.Equal(["1/6", "0.5", "1"], table.ExactValues("probability"));
        Assert.Equal([2], table.SourceRows[0]);
        Assert.Equal([4, 5], table.SourceRows[1]);
        Assert.Equal([0, 3, 6], table.SourceRows[2]);
        Assert.Equal([1], table.OmittedRows);

        var reference = EmpiricalDistribution.Create<double>([5, 1, 5, 2, 2, 5]);
        Assert.Equal(reference.Points.ToArray(), table.Values<double>("value"));
        Assert.Equal(reference.Probabilities.ToArray(), table.Values<double>("probability"));
    }

    [Fact]
    public void SnapshotKeepsNeighborsThatRoundToTheSameDouble()
    {
        const long first = 1L << 53;
        long[] sample = [first + 1, first, first + 1];
        var panel = Plots.Ecdf(sample);
        Assert.Equal(first + 1, sample[0]);
        sample[1] = 0;
        var prepared = Figure.Single(panel).Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal([first, first + 1], table.Values<long>("value"));
        Assert.Equal(["1/3", "1"], table.ExactValues("probability"));
        Assert.Equal([0, 2], table.SourceRows[1]);
        var scale = FixedTextLayout.Create(prepared).Panels[0].X!;
        Assert.True(scale.ToPosition(first) < scale.ToPosition(first + 1));
    }

    [Fact]
    public void EmptyAndAllOmittedSamplesHaveNoLimitsOrSteps()
    {
        foreach (var panel in new[] { Plots.Ecdf(Array.Empty<int>()), Plots.Ecdf(Column.Copy([double.NaN]), MissingObservationHandling.Omit) })
        {
            var prepared = Figure.Single(panel).Prepare(Token);
            Assert.Contains("No usable rows.", prepared.Summary, StringComparison.Ordinal);
            Assert.Null(prepared.Panels[0].X.Domain);
            Assert.Null(prepared.Panels[0].Y.Domain);
            var table = prepared.GetTable("layer-1");
            Assert.Empty(table.SourceRows);
            Assert.Empty(table.Values<double>("probability"));
            var fixedPanel = panel.WithX(Axis.Linear(new Range<int>(0, 5))).WithY(Axis.Linear(new Range<int>(0, 1)));
            Assert.Empty(SvgFile.Read(FixedTextLayout.Create(Figure.Single(fixedPanel).Prepare(Token)).Picture).Lines);
        }
    }

    [Fact]
    public void InvalidObservationsIdentifyTheSourceRow()
    {
        Check(Plots.Ecdf([1.0, double.NaN]));
        Check(Plots.Ecdf(Column.Copy([1.0, double.NegativeInfinity]), MissingObservationHandling.Omit));
        Check(Plots.Ecdf([1, 0]).WithX(Axis.Log10()));

        static void Check(Panel panel)
        {
            Assert.False(Figure.Single(panel).TryPrepare(out _, out var diagnostics));
            var fault = Assert.Single(diagnostics);
            Assert.Equal(PlotDiagnosticCode.InvalidData, fault.Code);
            Assert.Equal("x", fault.Channel);
            Assert.Equal(1, fault.Row);
        }
    }

    [Fact]
    public void ObservationsMustBeNumericAndTheProbabilityAxisMustAllowZero()
    {
        Assert.False(Figure.Single(Plots.Ecdf(["a", "b"])).TryPrepare(out _, out var faults));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(faults).Code);
        Assert.False(Figure.Single(Plots.Ecdf([2]).WithY(Axis.Log10())).TryPrepare(out _, out faults));
        Assert.Equal(PlotDiagnosticCode.InvalidData, Assert.Single(faults).Code);
        Assert.Throws<ArgumentNullException>("values", () => Mark.Ecdf((int[])null!));
        Assert.Throws<ArgumentNullException>("values", () => Mark.Ecdf((Column<int>)null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mark.Ecdf(Column.Copy([1]), (MissingObservationHandling)99));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TiesJumpOnceWithBothTailsOnOrdinaryOrReversedAxes(bool reverse)
    {
        var x = Axis.Log10(new Range<int>(1, 1000));
        var y = Axis.SquareRoot();
        var panel = Plots.Ecdf([100, 10, 100, 100])
            .WithX(reverse ? x.Reverse() : x)
            .WithY(reverse ? y.Reverse() : y);
        CheckPath(panel, (1, 0), (10, 0), (10, 0.25), (100, 0.25), (100, 1), (1000, 1));
    }

    [Fact]
    public void AWindowCanStartOnAStepAndCutTheNextJump()
    {
        var panel = Plots.Ecdf([1, 3, 3, 6])
            .WithX(Axis.Linear(new Range<int>(2, 5)))
            .WithY(Axis.Linear(new Range<double>(0, 0.5)));
        CheckPath(panel, (2, 0.25), (3, 0.25), (3, 0.5));
        CheckPath(panel.WithY(Axis.Linear(new Range<double>(0.5, 1))), (3, 0.5), (3, 0.75), (5, 0.75));
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(2, 3, 0.5)]
    [InlineData(5, 6, 1)]
    public void AWindowWithoutJumpsStillShowsTheCorrectHeight(int start, int end, double height)
    {
        var panel = Plots.Ecdf([1, 4]).WithX(Axis.Linear(new Range<int>(start, end)));
        CheckPath(panel, (start, height), (end, height));
    }

    [Fact]
    public void AConstantSampleHasOneJumpAndReportsLossOfItsHeight()
    {
        var panel = Plots.Ecdf([3, 3]).WithX(Axis.Linear(new Range<int>(1, 5)));
        CheckPath(panel, (1, 0), (3, 0), (3, 1), (5, 1));
        var wide = panel.WithY(Axis.Linear(new Range<double>(0, 1e30)));
        var layout = FigureLayout.Create(Figure.Single(wide).Prepare(Token), new(1200, 800), new FixedTextMeasurer(),
            out var diagnostics, TestContext.Current.CancellationToken);
        Assert.NotNull(layout);
        var warning = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        Assert.Equal("y", warning.Channel);
    }

    private static void CheckPath(Panel panel, params (double X, double Y)[] expected)
    {
        var layout = FixedTextLayout.Create(Figure.Single(panel).Prepare());
        var axes = Assert.Single(layout.Panels);
        var line = Assert.Single(SvgFile.Read(layout.Picture).Lines);
        Assert.Equal(expected.Length, line.Length);
        for (var i = 0; i < line.Length; i++)
        {
            Assert.Equal(axes.X!.ToPosition(expected[i].X), line[i].X, 0.001);
            Assert.Equal(axes.Y!.ToPosition(expected[i].Y), line[i].Y, 0.001);
        }
    }
}

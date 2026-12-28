// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Distributions;

namespace Axiotypic.Plot.Tests;

public class QqPlotTests
{
    [Fact]
    public void TiesKeepSeparateMidpointsAndOriginalRows()
    {
        var values = Column.FromNullable<int>([4, null, 2, 2, 1]);
        var distribution = new TriangularDistribution(0, 2, 4);
        var prepared = Figure.Single(Plots.QqPlot(values, distribution, MissingValues.Omit)).Prepare();
        var table = prepared.GetTable("layer-1");
        Assert.Equal(["probability", "theoretical", "observed"], table.Names);
        Assert.Equal(["0.125", "0.375", "0.625", "0.875"], table.ExactValues("probability"));
        Assert.Equal([1, 2, 2, 4], table.Values<int>("observed"));
        Assert.Equal([4, 2, 3, 0], table.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Equal([1], table.OmittedRows);
        Assert.Contains("4 observations, 1 omitted", prepared.Summary, StringComparison.Ordinal);

        // The lower half of this distribution has CDF x²/8. Allow for rounding in the square roots.
        double[] expected = [1, Math.Sqrt(3), 4 - Math.Sqrt(3), 3];
        var quantiles = table.Values<double>("theoretical");
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], quantiles[i], 2e-15);
        }
    }

    [Fact]
    public void UpperTailUsesTheSmallProbabilityDirectly()
    {
        var distribution = new ExponentialDistribution(1);
        var panel = Plots.QqPlot([1, 2, 3], distribution);
        var table = Figure.Single(panel).Prepare().GetTable("layer-1");
        Assert.Equal(["1/6", "0.5", "5/6"], table.ExactValues("probability"));
        var quantiles = table.Values<double>("theoretical");
        Assert.Equal(distribution.Quantile(1.0 / 6), quantiles[0]);
        Assert.Equal(distribution.Quantile(0.5), quantiles[1]);
        Assert.Equal(distribution.UpperQuantile(1.0 / 6), quantiles[2]);
    }

    [Fact]
    public void CopyingAndRankingPreserveAdjacentLargeIntegers()
    {
        const long first = 1L << 53;
        long[] values = [first + 1, first];
        var panel = Plots.QqPlot(values, NormalDistribution.Standard);
        Assert.Equal(first + 1, values[0]);
        values[1] = 0;
        var prepared = Figure.Single(panel).Prepare();
        var table = prepared.GetTable("layer-1");
        Assert.Equal([first, first + 1], table.Values<long>("observed"));
        Assert.Equal([1], table.SourceRows[0]);
        var y = Layout(prepared).Panels[0].Y!;
        Assert.True(y.ToPosition(first) > y.ToPosition(first + 1));
    }

    [Fact]
    public void EmptyAndOmittedSamplesHaveNoLimitsOrRanks()
    {
        var normal = NormalDistribution.Standard;
        var empty = Plots.QqPlot(Array.Empty<int>(), normal);
        var omitted = Plots.QqPlot(Column.Copy([double.NaN]), normal, MissingValues.Omit);
        foreach (var panel in new[] { empty, omitted })
        {
            var prepared = Figure.Single(panel).Prepare();
            Assert.True(prepared.IsEmpty);
            Assert.Null(prepared.Panels[0].X.Domain);
            Assert.Null(prepared.Panels[0].Y.Domain);
            var table = prepared.GetTable("layer-1");
            Assert.Empty(table.Values<double>("theoretical"));
            Assert.Empty(table.SourceRows);
        }
    }

    [Fact]
    public void SingletonUsesTheMedianAndAConstantSampleStillHasDistinctRanks()
    {
        var normal = new NormalDistribution(3, 2);
        var singleton = Figure.Single(Plots.QqPlot([9], normal)).Prepare();
        Assert.Equal([3.0], singleton.GetTable("layer-1").Values<double>("theoretical"));
        Assert.Single(SvgFile.Read(Layout(singleton).Picture).Points);
        var repeated = Figure.Single(Plots.QqPlot([9, 9, 9], normal)).Prepare();
        var points = SvgFile.Read(Layout(repeated).Picture).Points;
        Assert.Equal(3, points.Length);
        Assert.All(points, point => Assert.Equal(points[0].Y, point.Y));
        Assert.True(points[0].X < points[1].X && points[1].X < points[2].X);
    }

    [Fact]
    public void FixedAndReversedAxesClipPointsWithoutChangingTheTable()
    {
        var panel = Plots.QqPlot([8, 2, 6, 4], new TriangularDistribution(0, 2, 4))
            .WithX(Axis.Linear(new Range<double>(1.5, 2.5)).Reverse())
            .WithY(Axis.Linear(new Range<int>(0, 10)).Reverse());
        var prepared = Figure.Single(panel).Prepare();
        Assert.Equal(4, prepared.GetTable("layer-1").SourceRows.Length);
        var layout = Layout(prepared);
        var axes = layout.Panels[0];
        var points = SvgFile.Read(layout.Picture).Points;
        Assert.Equal(2, points.Length);
        Assert.Equal(axes.X!.ToPosition(Math.Sqrt(3)), points[0].X, 0.001);
        Assert.Equal(axes.Y!.ToPosition(4), points[0].Y, 0.001);
        Assert.True(points[1].X < points[0].X && points[1].Y > points[0].Y);
    }

    [Fact]
    public void PrecisionLossRefersToTheObservationBeforeSorting()
    {
        var panel = Plots.QqPlot([2, 1], NormalDistribution.Standard)
            .WithY(Axis.Linear(new Range<double>(0, 1e30)));
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(), new(1200, 800), new FixedTextMeasurer(),
            out var diagnostics, TestContext.Current.CancellationToken);
        Assert.NotNull(layout);
        var warning = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        Assert.Equal("y", warning.Channel);
        Assert.Equal(0, warning.Row);
    }

    [Fact]
    public void ValidationNamesTheChannelAndSourceRow()
    {
        var normal = NormalDistribution.Standard;
        Assert.Throws<ArgumentNullException>("distribution", () => Mark.QqPlot([1], null!));
        Assert.Throws<ArgumentNullException>("values", () => Mark.QqPlot((int[])null!, normal));
        Assert.Throws<ArgumentNullException>("values", () => Mark.QqPlot((Column<int>)null!, normal));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mark.QqPlot(Column.Copy([1]), normal, (MissingValues)99));
        Check(Plots.QqPlot([3.0, double.NaN], normal), "y", 1);
        Check(Plots.QqPlot(Column.Copy([3.0, double.PositiveInfinity]), normal, MissingValues.Omit), "y", 1);
        Check(Plots.QqPlot([4, 0, 2], normal).WithY(Axis.Log10()), "y", 1);
        Check(Plots.QqPlot([4, 2], normal).WithX(Axis.Log10()), "x", 1);
        Check(Plots.QqPlot([8, 2], new NormalDistribution(double.MaxValue, double.MaxValue)), "x", 0);
        Assert.False(Figure.Single(Plots.QqPlot(["a"], normal)).TryPrepare(out _, out var problems));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(problems).Code);

        static void Check(Panel panel, string channel, int row)
        {
            Assert.False(Figure.Single(panel).TryPrepare(out _, out var problems));
            var fault = Assert.Single(problems);
            Assert.Equal(channel, fault.Channel);
            Assert.Equal(row, fault.Row);
            Assert.Equal(PlotDiagnosticCode.InvalidData, fault.Code);
        }
    }

    private static PlotLayout Layout(PreparedFigure prepared)
    {
        var layout = FigureLayout.Create(prepared, new(1200, 800), new FixedTextMeasurer(), out var faults,
            TestContext.Current.CancellationToken);
        Assert.Empty(faults);
        Assert.NotNull(layout);
        return layout;
    }
}

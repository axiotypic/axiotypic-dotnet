// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using Axiotypic.Numerics.Statistics;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class NonlinearAxisTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Compare fractions of the page and relative errors in ordinary values. Across 632 decades allow
    // for amplification when exponentiating a rounded page coordinate.
    private const double FractionTolerance = 1e-12;
    private const double RelativeTolerance = 1e-12;
    private const double ExtremeRelativeTolerance = 1e-11;
    private static readonly TextStyle _style = new(DejaVuSans.Regular, 12);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EqualGapsAndRoundTripsInBothDirections(bool reverse)
    {
        var x = Axis.Log10(new Range<int>(1, 100));
        var y = Axis.SquareRoot();
        var panel = Plots.Points([1, 10, 100, 10], [0, 1, 4, 9])
            .WithX(reverse ? x.Reverse() : x)
            .WithY(reverse ? y.Reverse() : y);
        var layout = Draw(panel);
        var placed = Assert.Single(layout.Panels);
        var area = placed.PlotArea;
        Check(placed.X!, [1, 10, 100], area.X, area.Right);
        Check(placed.Y!, [0, 1, 4, 9], area.Bottom, area.Y);
        Assert.Equal(["1", "10", "100"], layout.Labels.Where(l => l.Role == LabelRole.XTick).Select(l => l.Text));

        void Check(PlotScale scale, double[] values, double start, double end)
        {
            if (reverse)
            {
                (start, end) = (end, start);
            }

            Assert.Equal(start, scale.ToPosition(values[0]));
            Assert.Equal(end, scale.ToPosition(values[^1]));
            for (var i = 0; i < values.Length; i++)
            {
                Assert.Equal((double)i / (values.Length - 1), (scale.ToPosition(values[i]) - start) / (end - start), FractionTolerance);
            }

            for (var i = 1; i < 100; i++)
            {
                var fraction = i / 100.0;
                var value = values[0] + (fraction * (values[^1] - values[0]));
                Assert.Equal(1, scale.FromPosition<double>(scale.ToPosition(value)) / value, RelativeTolerance);
                var position = start + (fraction * (end - start));
                var mapped = scale.ToPosition(scale.FromPosition<double>(position));
                Assert.Equal(fraction, (mapped - start) / (end - start), FractionTolerance);
            }
        }
    }

    [Fact]
    public void SharedNonlinearAxesCombineValuesBeforePaddingAndProjectInPageCoordinates()
    {
        var first = Plots.Points([1], [0]).WithX(Axis.Log10().Reverse()).WithY(Axis.SquareRoot());
        var second = Plots.Points([100m], [9]).WithX(Axis.Log10().Reverse()).WithY(Axis.SquareRoot());
        var grid = Figure.Grid(2, 2, first, null, Panel.Create(), second).WithSharedX().WithSharedY();
        var layout = grid.Prepare().Layout(new(960, 640), _style, CultureInfo.InvariantCulture, Token);
        foreach (var panel in layout.Panels)
        {
            var area = panel.PlotArea;
            Assert.Equal(area.Right, panel.X!.ToPosition(1));
            Assert.Equal(area.X, panel.X.ToPosition(100));
            Assert.Equal(0.5, (panel.X.ToPosition(10) - area.X) / area.Width, FractionTolerance);
            Assert.Equal(1.0 / 3, (area.Bottom - panel.Y!.ToPosition(1)) / area.Height, FractionTolerance);
            Assert.Equal(4, panel.Y.FromPosition<int>(panel.Y.ToPosition(4)));
        }

        var mixed = Figure.Grid(1, 2, first, second.WithX(Axis.Linear().Reverse())).WithSharedX();
        Assert.False(mixed.TryPrepare(out _, out var diagnostics));
        var fault = Assert.Single(diagnostics);
        Assert.Equal((PlotDiagnosticCode.AxisTypeMismatch, "panel-2", "x"), (fault.Code, fault.Panel, fault.Channel));
    }

    [Fact]
    public void TheKindSurvivesCopiesAndParticipatesInEquality()
    {
        var domain = new Range<int>(1, 9);
        var log = Axis.Log10(domain).WithTitle("Dose");
        Assert.Equal(log, Axis.Log10(domain).Reverse().WithTitle("Dose").Reverse());
        Assert.NotEqual(log, Axis.Linear(domain).WithTitle("Dose"));
        Assert.NotEqual(log, Axis.SquareRoot(domain).WithTitle("Dose"));
        Assert.NotEqual(Axis.SquareRoot(), Axis.Linear());
    }

    [Fact]
    public void CompleteInvalidRowsFailEvenOutsideFixedLimits()
    {
        var points = Plots.Line([1.0, 0, -1, -2], [0.0, 1, -3, double.NaN])
            .WithX(Axis.Log10(new Range<int>(1, 10)))
            .WithY(Axis.SquareRoot());
        Assert.False(Figure.Single(points).TryPrepare(out _, out var faults));
        Assert.Equal([("x", 1), ("x", 2), ("y", 2)], faults.Select(f => (f.Channel!, f.Row!.Value)));
        Assert.All(faults, f => Assert.Equal((PlotDiagnosticCode.InvalidData, "panel-1", "layer-1"), (f.Code, f.Panel, f.Layer)));
    }

    [Fact]
    public void MissingRowsSplitRunsAndDoNotContributeToTheLimits()
    {
        var panel = Plots.Line([1, -1, 10], [1.0, double.NaN, 4]).WithX(Axis.Log10()).WithY(Axis.SquareRoot());
        var prepared = Assert.Single(Figure.Single(panel).Prepare().Panels);
        Assert.Equal([new RowRun(0, 1), new RowRun(2, 1)], Assert.Single(prepared.Layers).Runs);
        Assert.Equal(ExactNumber.FromInteger(1), prepared.X.Domain!.Start);
        var empty = Draw(Plots.Line([0], [double.NaN]).WithX(Axis.Log10()).WithY(Axis.SquareRoot()));
        Assert.Null(empty.Panels[0].X);
        Assert.Null(empty.Panels[0].Y);
    }

    [Fact]
    public void InvalidFixedLimitsAndExtrapolationAreExplicit()
    {
        Assert.Throws<ArgumentException>("domain", () => Axis.Log10(new Range<double>(1, double.PositiveInfinity)));
        Assert.Throws<ArgumentException>("domain", () => Axis.SquareRoot(new Range<double>(double.NegativeInfinity, 9)));
        foreach (var axis in new[] { Axis.Log10(new Range<int>(0, 4)), Axis.SquareRoot(new Range<int>(-1, 2)) })
        {
            var fault = Fault(Panel.Create().WithX(axis));
            Assert.Equal((PlotDiagnosticCode.InvalidData, "x"), (fault.Code, fault.Channel));
            Assert.Null(fault.Layer);
        }

        var panel = Draw(Plots.Points([1, 10], [0, 1]).WithX(Axis.Log10()).WithY(Axis.SquareRoot())).Panels[0];
        Assert.Throws<ArgumentOutOfRangeException>(() => panel.X!.ToPosition(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => panel.Y!.ToPosition(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => panel.Y!.FromPosition<double>(panel.PlotArea.Bottom + 1));
        Assert.Throws<OverflowException>(() => panel.X!.FromPosition<double>(double.MaxValue));
    }

    [Fact]
    public void SingleValuesExpandWithinTheScaleAndZeroRemainsAtTheBaseline()
    {
        var points = Plots.Points([10], [4]).WithX(Axis.Log10()).WithY(Axis.SquareRoot());
        var prepared = Figure.Single(points).Prepare();
        Assert.Contains("X (log10) from 1 to 100. Y (square root) from 0 to 16.", prepared.Summary, StringComparison.Ordinal);
        var zero = Draw(Plots.Points([1], [0]).WithY(Axis.SquareRoot())).Panels[0];
        Assert.Equal(zero.PlotArea.Bottom, zero.Y!.ToPosition(0));
        Assert.Equal(zero.PlotArea.Y, zero.Y.ToPosition(1));
    }

    [Fact]
    public void CountsKeepTheOriginalValuesAndRequireAValidBaseline()
    {
        var counts = Panel.Create(Mark.Counts(Column.Copy<string>(["A", "A", "B"])));
        var histogram = Panel.Create(Mark.Histogram<int>([1, 2], Bins.Edges<int>([0, 2]), HistogramScale.Count));
        foreach (var panel in new[] { counts, histogram, Plots.Bars(["A"], [1]) })
        {
            var fault = Fault(panel.WithY(Axis.Log10(new Range<int>(1, 10))));
            Assert.Equal((PlotDiagnosticCode.InvalidData, "layer-1", "y"), (fault.Code, fault.Layer, fault.Channel));
            Assert.Contains("baseline", fault.Message, StringComparison.Ordinal);
        }

        Assert.Equal("x", Fault(histogram.WithX(Axis.Log10())).Channel);
        var prepared = Figure.Single(counts.WithY(Axis.SquareRoot())).Prepare();
        Assert.Equal([2, 1], prepared.GetTable("layer-1").Values<int>("count"));
        var placed = prepared.Layout(new(640, 480), _style, CultureInfo.InvariantCulture, Token).Panels[0];
        Assert.Equal(placed.PlotArea.Bottom, placed.Y!.ToPosition(0));
    }

    [Fact]
    public void TwoEndpointsCannotRepresentACurvedFit()
    {
        int[] x = [1, 2, 3];
        double[] y = [2, 4, 6];
        var fit = Mark.FittedLine(LinearRegression.Fit(x, y), new Range<int>(1, 3));
        var fault = Fault(Panel.Create(fit).WithY(Axis.SquareRoot()));
        Assert.Equal((PlotDiagnosticCode.AxisTypeMismatch, "y"), (fault.Code, fault.Channel));
    }

    [Fact]
    public void ExtremeLogarithmsKeepFiniteCoordinatesAndSeparateLabels()
    {
        double[] values = [double.Epsilon, 1e-300, 1, 1e300, double.MaxValue];
        var layout = Draw(Plots.Line(values, [0, 1, 2, 3, 4]).WithX(Axis.Log10().Reverse()));
        var scale = layout.Panels[0].X!;
        foreach (var value in values)
        {
            var position = scale.ToPosition(value);
            Assert.True(double.IsFinite(position));
            Assert.Equal(1, scale.FromPosition<double>(position) / value, ExtremeRelativeTolerance);
        }

        var labels = layout.Labels.Where(l => l.Role == LabelRole.XTick).OrderBy(l => l.Box.X).ToArray();
        Assert.InRange(labels.Length, 2, 11);
        for (var i = 1; i < labels.Length; i++)
        {
            Assert.True(labels[i - 1].Box.Right < labels[i].Box.X);
        }
    }

    [Fact]
    public void NarrowDomainsRetainInteriorValuesEvenBeyondDoubleRange()
    {
        foreach (var first in new[] { BigInteger.One << 53, BigInteger.Pow(10, 400) })
        {
            var domain = new PreparedDomain(ExactNumber.FromInteger(first), ExactNumber.FromInteger(first + 2));
            foreach (var kind in new[] { ScaleKind.Log10, ScaleKind.SquareRoot })
            {
                var scale = new PlotScale(domain, 0, 1, kind);
                Assert.Equal(0.5, scale.ToPosition(first + 1), FractionTolerance);
                Assert.Equal(first + 1, scale.FromPosition<BigInteger>(0.5));
                var ticks = Ticks.Choose(domain, 4, kind);
                Assert.InRange(ticks.Length, 2, 5);
                Assert.Equal(ticks.Length, ticks.Select(t => t.Label).Distinct().Count());
            }
        }
    }

    [Fact]
    public void ExtrapolationStillUsesTheLogarithmWhenTheLimitsRoundToTheSameDouble()
    {
        var first = BigInteger.Pow(10, 25);
        var domain = new PreparedDomain(ExactNumber.FromInteger(first), ExactNumber.FromInteger(first + 1));
        var scale = new PlotScale(domain, 0, 1, ScaleKind.Log10);
        var position = scale.ToPosition(first * 10);
        Assert.Equal(Math.Log(10), position / 1e25, RelativeTolerance);
        Assert.Equal(1, scale.FromPosition<double>(position) / 1e26, RelativeTolerance);
    }

    [Fact]
    public void InvertingAPositionJustInsideTheLargestFiniteLimitStaysInRange()
    {
        var domain = new PreparedDomain(ExactNumber.FromInteger(1), ExactNumber.FromDouble(double.MaxValue));
        foreach (var kind in new[] { ScaleKind.Log10, ScaleKind.SquareRoot })
        {
            var scale = new PlotScale(domain, 100, 0, kind);
            Assert.Equal(double.MaxValue, scale.FromPosition<double>(1e-20));
            Assert.Throws<OverflowException>(() => scale.FromPosition<double>(-1));
        }
    }

    [Fact]
    public void SquareRootInversePreservesHalfwayTiesBeforeConvertingToAnInteger()
    {
        // The midpoint of both scales is exactly 4.5, even though the endpoint roots are irrational.
        foreach (var (low, high) in new[] { (0, 18), (2, 8) })
        {
            var domain = new PreparedDomain(ExactNumber.FromInteger(low), ExactNumber.FromInteger(high));
            var scale = new PlotScale(domain, 100, 0, ScaleKind.SquareRoot);
            Assert.Equal(4, scale.FromPosition<int>(50));
            Assert.Equal(4.5m, scale.FromPosition<decimal>(50));
            Assert.Equal(50, scale.ToPosition(4.5m));
        }
    }

    [Theory]
    [InlineData(3, 12)]
    [InlineData(3, 5)]
    public void SquareRootInverseAcceptsTheProjectedZeroAndRejectsPositionsBelowIt(int low, int high)
    {
        var domain = new PreparedDomain(ExactNumber.FromInteger(low), ExactNumber.FromInteger(high));
        foreach (var (start, end) in new[] { (0, 1), (100, 20) })
        {
            var scale = new PlotScale(domain, start, end, ScaleKind.SquareRoot);
            var zero = scale.ToPosition(0);
            Assert.Equal(0, scale.FromPosition<double>(zero));
            var outside = start < end ? Math.BitDecrement(zero) : Math.BitIncrement(zero);
            Assert.Throws<ArgumentOutOfRangeException>("position", () => scale.FromPosition<double>(outside));
        }
    }

    [Fact]
    public void ASmallSquareRootAxisCanUseWholeNumberLabelsAtItsEnds()
    {
        var panel = Panel.Create().WithX(Axis.SquareRoot(new Range<int>(0, 1)));
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(), new(60, 100), new FixedTextMeasurer(), out var faults, Token);
        Assert.Empty(faults);
        Assert.NotNull(layout);
        Assert.Equal(["0", "1"], layout.Labels.Select(label => label.Text));
    }

    [Fact]
    public void SquareRootTicksUseOriginalUnitsAndLostPositionsRaiseWarnings()
    {
        var domain = new PreparedDomain(ExactNumber.FromInteger(0), ExactNumber.FromInteger(9));
        Assert.Equal(["0", "1", "4", "9"], Ticks.Choose(domain, 3, ScaleKind.SquareRoot).Select(t => t.Label));
        var layout = Draw(Plots.Line([0.0, 1, double.MaxValue], [1, 2, 3]).WithX(Axis.SquareRoot()));
        var warning = Assert.Single(layout.Diagnostics);
        Assert.Equal((PlotDiagnosticCode.PrecisionLoss, "x"), (warning.Code, warning.Channel));
        Assert.Equal(double.MaxValue, layout.Panels[0].X!.FromPosition<double>(layout.Panels[0].PlotArea.Right));
    }

    private static PlotLayout Draw(Panel panel) =>
        Figure.Single(panel).Prepare().Layout(new(640, 480), _style, CultureInfo.InvariantCulture);

    private static PlotDiagnostic Fault(Panel panel)
    {
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
        return Assert.Single(faults);
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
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
        var y = Axis.SquareRoot().WithMargin(0);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALimitCutsALineWithoutMovingTheRestOfIt(bool reverse)
    {
        // Equal ratios are equally far apart on a logarithmic axis, so the straight line from 1 to 1000 passes 10 after a third of
        // its length. Equal roots are equally far apart on a square-root axis, so the line from 0 to 9 passes 1 after a third.
        CheckHeight(Axis.Log10(new Range<int>(10, 1000)), 1, 1000);
        CheckHeight(Axis.SquareRoot(new Range<int>(1, 9)), 0, 9);

        // The same line on its side.
        var x = Axis.Log10(new Range<int>(1, 100));
        var flat = FixedTextLayout.Create(Figure.Single(Plots.Line([1, 1000], [0, 3]).WithX(reverse ? x.Reverse() : x).WithY(Axis.Linear(new Range<int>(0, 3)))).Prepare(Token));
        var place = Assert.Single(flat.Panels);
        CheckEnds(flat, new(place.X!.ToPosition(1), place.Y!.ToPosition(0)), new(place.X.ToPosition(100), place.Y.ToPosition(2)));

        void CheckHeight(Axis axis, int start, int end)
        {
            var panel = Plots.Line([0, 3], [start, end])
                .WithX(Axis.Linear(new Range<int>(0, 3)))
                .WithY(reverse ? axis.Reverse() : axis);
            var layout = FixedTextLayout.Create(Figure.Single(panel).Prepare());
            var scales = Assert.Single(layout.Panels);
            var limit = axis.Kind == ScaleKind.Log10 ? 10 : 1;
            CheckEnds(layout, new(scales.X!.ToPosition(1), scales.Y!.ToPosition(limit)), new(scales.X.ToPosition(3), scales.Y.ToPosition(end)));
        }

        static void CheckEnds(PlotLayout layout, PointD start, PointD end)
        {
            FixedTextLayout.CheckSegment(Assert.Single(SvgFile.Read(layout.Picture).Lines), start, end);
        }
    }

    [Fact]
    public void AnAxisWithinOneDecadeHasTicksAtItsOwnDigits()
    {
        var ticks = Ticks.Choose(new(ExactNumber.FromInteger(2), ExactNumber.FromInteger(9)), 5, ScaleKind.Log10);

        // The logarithms of 2, 3 and 4, each divided by the logarithm of 9 / 2.
        Assert.Equal(["2", "4", "6", "8"], ticks.Select(tick => tick.Label));
        Assert.All(ticks.Zip([0, 0.46085, 0.73042, 0.92169]), pair => Assert.Equal(pair.Second, pair.First.Fraction, 0.00001));
    }

    [Fact]
    public void ALimitCutsABandWithoutMovingTheRestOfIt()
    {
        // Both edges rise by a factor of 100. The lower one passes 10 in the middle.
        var band = Mark.Band([0, 2], [1, 100], [10, 1000]).WithColor(Colors.Blue);
        var layout = FixedTextLayout.Create(Figure.Single(Panel.Create(band).WithX(Axis.Linear(new Range<int>(0, 2))).WithY(Axis.Log10(new Range<int>(10, 1000)))).Prepare(Token));
        var place = Assert.Single(layout.Panels);
        var fill = XDocument.Parse(SvgFile.Write(layout.Picture)).Descendants().Single(element => element.Attribute("fill")?.Value == "#0000ff");
        var corners = SvgFile.ReadPart(fill.Attribute("d")!.Value.Trim('M', 'Z'));
        (int X, int Y)[] expected = [(1, 10), (2, 100), (2, 1000), (0, 10)];
        Assert.Equal(expected.Length, corners.Length);
        Assert.All(expected.Zip(corners), pair =>
            FixedTextLayout.CheckPoint(new(place.X!.ToPosition(pair.First.X), place.Y!.ToPosition(pair.First.Y)), pair.Second));
    }

    [Fact]
    public void ADoubleHasTheSameShareWithAndWithoutFractions()
    {
        var random = new Philox(20261230);
        var (fast, total) = (0, 0);
        for (var i = 0; i < 500; i++)
        {
            var (first, second) = (Next(), Next());
            var (start, end) = (Math.Min(first, second), Math.Max(first, second));
            Check(new(ExactNumber.FromDouble(start), ExactNumber.FromDouble(end)), ScaleKind.Log10);
            Check(new(ExactNumber.FromInteger(0), ExactNumber.FromDouble(end)), ScaleKind.SquareRoot);

            void Check(PreparedDomain domain, ScaleKind kind)
            {
                var scale = new NonlinearScale(domain, kind);
                double[] values =
                [
                    Next(), start, end, Math.BitIncrement(start), Math.BitDecrement(end), start * 2, start / 2,
                    start * (1 + random.NextDouble()), start * (1 + (1e-8 * random.NextDouble())), start + ((end - start) * random.NextDouble()),
                ];
                foreach (var value in values)
                {
                    total++;
                    if (scale.TryShare(value, out var share))
                    {
                        fast++;
                        Assert.Equal(
                            BitConverter.DoubleToInt64Bits(scale.Share(ExactNumber.FromDouble(value))), BitConverter.DoubleToInt64Bits(share));
                    }
                }
            }
        }

        Assert.True(fast > 0.7 * total, $"{fast} of {total} values were fast.");

        double Next()
        {
            return random.NextInt32(3) switch
            {
                0 => random.NextInt32(1, 1000),
                1 => Math.ScaleB(1 + random.NextDouble(), random.NextInt32(-1040, 1020)),
                _ => 1 + (100 * random.NextDouble()),
            };
        }
    }

    [Fact]
    public void SharedNonlinearAxesCombineValuesBeforePaddingAndProjectInPageCoordinates()
    {
        var first = Plots.Points([1], [0]).WithX(Axis.Log10().Reverse()).WithY(Axis.SquareRoot()).WithoutMargins();
        var second = Plots.Points([100m], [9]).WithX(Axis.Log10().Reverse()).WithY(Axis.SquareRoot()).WithoutMargins();
        var grid = Figure.Grid(2, 2, first, null, Panel.Create(), second).WithSharedX().WithSharedY();
        var layout = grid.Prepare(Token).Layout(new(960, 640), _style, CultureInfo.InvariantCulture, Token);
        foreach (var panel in layout.Panels)
        {
            var area = panel.PlotArea;
            Assert.Equal(area.Right, panel.X!.ToPosition(1));
            Assert.Equal(area.X, panel.X.ToPosition(100));
            Assert.Equal(0.5, (panel.X.ToPosition(10) - area.X) / area.Width, FractionTolerance);
            Assert.Equal(1.0 / 3, (area.Bottom - panel.Y!.ToPosition(1)) / area.Height, FractionTolerance);
            Assert.Equal(4, panel.Y.FromPosition<int>(panel.Y.ToPosition(4)));
        }

        var mixed = Figure.Grid(1, 2, first, second.WithX(Axis.Linear().Reverse().WithMargin(0))).WithSharedX();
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
        var panel = Plots.Line([1, -1, 10], [1.0, double.NaN, 4]).WithX(Axis.Log10().WithMargin(0)).WithY(Axis.SquareRoot());
        var prepared = Assert.Single(Figure.Single(panel).Prepare(Token).Panels);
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
    public void AnErrorAboutAPositionReportsTheArgumentOfTheCaller()
    {
        var panel = Assert.Single(Figure.Single(Plots.Points([1.0, 100], [0.0, 100])
            .WithX(Axis.Log10(new Range<double>(1, 100)))
            .WithY(Axis.SquareRoot(new Range<double>(0, 100)))).Layout(TestContext.Current.CancellationToken).Panels);
        var (log, root) = (panel.X!, panel.Y!);
        var offset = Assert.Single(Figure.Single(Plots.Points([4.0, 100], [4.0, 100])
            .WithX(Axis.SquareRoot(new Range<double>(4, 100)))).Layout(TestContext.Current.CancellationToken).Panels).X!;

        Check("value", -4.0, () => root.ToPosition(-4.0), "square-root");
        Check("value", -4.5m, () => root.ToPosition(-4.5m), "square-root");
        Check("value", -4, () => offset.ToPosition(-4), "square-root");
        Check("value", -4.0, () => log.ToPosition(-4.0), "logarithmic");
        Check("value", 0, () => log.ToPosition(0), "logarithmic");

        var outside = panel.PlotArea.Bottom + 1;
        Check("position", outside, () => root.FromPosition<double>(outside), "square root");
        Check("position", double.PositiveInfinity, () => log.FromPosition<double>(double.PositiveInfinity), "finite");
        Check("position", double.NaN, () => log.FromPosition<double>(double.NaN), "finite");
        Check("position", double.NaN, () => root.FromPosition<double>(double.NaN), "finite");

        static void Check(string parameter, object value, Action call, string reason)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(parameter, call);
            Assert.Equal(value, error.ActualValue);
            Assert.Contains(reason, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SingleValuesExpandWithinTheScaleAndZeroRemainsAtTheBaseline()
    {
        var points = Plots.Points([10], [4]).WithX(Axis.Log10()).WithY(Axis.SquareRoot());
        var prepared = Figure.Single(points).Prepare(Token);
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
        var prepared = Figure.Single(counts.WithY(Axis.SquareRoot())).Prepare(Token);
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
    public void ALineCrossingTheLimitIsClippedEvenWhenBothEndsRoundToIt()
    {
        const decimal gap = 0.00000000000000000001m;
        var positive = new Range<int>(1, 4);
        Axis[] axes = [Axis.SquareRoot(new Range<int>(0, 4)), Axis.SquareRoot(positive), Axis.Log10(positive)];
        foreach (var axis in axes)
        {
            var panel = Plots.Line([0, 2], [4 - gap, 4 + gap])
                .WithX(Axis.Linear(new Range<int>(0, 2)))
                .WithY(axis);
            var layout = FixedTextLayout.Create(Figure.Single(panel).Prepare(Token));
            var place = Assert.Single(layout.Panels);
            var y = place.Y!.ToPosition(4);
            FixedTextLayout.CheckSegment(Assert.Single(SvgFile.Read(layout.Picture).Lines),
                new(place.X!.ToPosition(0), y), new(place.X.ToPosition(1), y));
        }
    }

    [Fact]
    public void RoundingTheRootCannotMoveAPointAcrossTheUpperLimit()
    {
        // Converting each value to double before taking its root gives different roots.
        // The actual gap on this axis is less than half a step beside 1.
        const decimal low = 4.0000000000000013m;
        const decimal high = 4.0000000000000014m;
        Check(high, low, -1);
        Check(low, high, 1);

        var x = Axis.SquareRoot(new Range<decimal>(1, high)).WithTicks([low]);
        var axis = Figure.Single(Panel.Create().WithX(x)).Prepare(Token).Panels[0].X;
        Assert.Equal(1, Assert.Single(axis.RequestedTicks!.Value).Fraction);

        static void Check(decimal limit, decimal value, int side)
        {
            var domain = new PreparedDomain(ExactNumber.FromInteger(1), ExactNumber.FromDecimal(limit));
            var scale = new PlotScale(domain, 0, 1, ScaleKind.SquareRoot);
            Assert.Equal(1, scale.ToPosition(value));
            Assert.Equal(limit, scale.FromPosition<decimal>(scale.ToPosition(value)));

            // Cutting a line must distinguish the two sides even when the page positions coincide.
            var cut = scale.ToCut(ExactNumber.FromDecimal(value));
            Assert.Equal(side, Math.Sign(cut.CompareTo(scale.CutLimits.End)));
        }
    }

    [Fact]
    public void NearbySquareRootsNeverReverseTheOrderOfPointsOrTicks()
    {
        // The first pair straddles a rounding boundary in the root. The second straddles
        // the point where the projection used to switch to measuring from the upper limit.
        Check(9, 3.9999999999991000m, 3.9999999999991001m);
        Check(5, 3m, 3.00000000000000000001m);

        static void Check(int end, decimal low, decimal high)
        {
            var x = Axis.SquareRoot(new Range<int>(1, end)).WithTicks([low, high]);
            var axis = Figure.Single(Panel.Create().WithX(x)).Prepare().Panels[0].X;
            var ticks = axis.RequestedTicks!.Value;
            Assert.Equal(2, ticks.Length);
            Assert.True(ticks[0].Fraction <= ticks[1].Fraction);

            var scale = new PlotScale(axis.Domain!, 0, 1, ScaleKind.SquareRoot);
            Assert.Equal(ticks[0].Fraction, scale.ToPosition(low));
            Assert.Equal(ticks[1].Fraction, scale.ToPosition(high));
            var reverse = new PlotScale(axis.Domain!, 1, 0, ScaleKind.SquareRoot);
            Assert.True(reverse.ToPosition(low) >= reverse.ToPosition(high));
            Assert.True(scale.ToCut(ExactNumber.FromDecimal(low)).CompareTo(scale.ToCut(ExactNumber.FromDecimal(high))) < 0);
        }
    }

    [Fact]
    public void SquareRootCutsKeepDistinctValuesEvenWhenTheirPositionsCoincide()
    {
        foreach (var start in new[] { 0, 1 })
        {
            var domain = new PreparedDomain(ExactNumber.FromInteger(start), ExactNumber.FromInteger(9));
            var scale = new PlotScale(domain, 0, 1, ScaleKind.SquareRoot);
            var left = ExactNumber.FromInteger(4);
            var right = left + ExactNumber.PowerOfTen(-400);
            Assert.Equal(scale.ToPosition(left), scale.ToPosition(right));
            Assert.True(scale.ToCut(left).CompareTo(scale.ToCut(right)) < 0);
        }
    }

    [Fact]
    public void RootsStayOrderedAcrossChangesOfExponent()
    {
        var one = ExactNumber.FromInteger(1);
        var scale = new PlotScale(new(ExactNumber.FromInteger(0), one), 0, 1, ScaleKind.SquareRoot);
        var step = ExactNumber.PowerOfTen(-20);
        foreach (var exponent in new[] { -423, -319, -309, 0, 310, 400 })
        {
            var value = ExactNumber.PowerOfTen(exponent);
            var low = value * (one - step);
            var high = value * (one + step);
            Assert.True(scale.ToPosition(low) <= scale.ToPosition(value));
            Assert.True(scale.ToPosition(value) <= scale.ToPosition(high));
            Assert.True(scale.ToCut(low).CompareTo(scale.ToCut(value)) < 0);
            Assert.True(scale.ToCut(value).CompareTo(scale.ToCut(high)) < 0);
        }
    }

    [Fact]
    public void LogarithmicPositionsStayOrderedForAdjacentInputs()
    {
        var domain = new PreparedDomain(ExactNumber.FromInteger(1), ExactNumber.FromInteger(11));
        var scale = new PlotScale(domain, 0, 1, ScaleKind.Log10);
        foreach (var value in new[] { 0.5, 0.9375, 1, 1.0625, 1.9994844468308075, 2 })
        {
            var below = Math.BitDecrement(value);
            var above = Math.BitIncrement(value);
            Assert.True(scale.ToPosition(below) <= scale.ToPosition(value));
            Assert.True(scale.ToPosition(value) <= scale.ToPosition(above));
            Assert.Equal(scale.ToPosition(value), scale.ToPosition(ExactNumber.FromDouble(value)));
        }
    }

    [Fact]
    public void LogarithmicCutsAgreeAtTheChangeOfReferenceLimit()
    {
        var one = ExactNumber.FromInteger(1);
        var gap = ExactNumber.PowerOfTen(-30);
        for (var end = 2; end <= 100; end++)
        {
            var scale = new PlotScale(new(one, ExactNumber.FromInteger(end)), 0, 1, ScaleKind.Log10);
            var middle = ExactNumber.FromInteger(end + 1) / ExactNumber.FromInteger(2);
            var at = scale.ToCut(middle);
            Assert.True(scale.ToCut(middle - gap).CompareTo(at) <= 0);
            Assert.True(at.CompareTo(scale.ToCut(middle + gap)) <= 0);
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

        // The ratio of the roots is 5/3. Rounding it before inversion moves the tie up.
        var limits = new PreparedDomain(ExactNumber.FromInteger(18), ExactNumber.FromInteger(50));
        var nonbinary = new PlotScale(limits, 0, 1, ScaleKind.SquareRoot);
        Assert.Equal(0.75, nonbinary.ToPosition(40.5m));
        Assert.Equal(40, nonbinary.FromPosition<int>(0.75));
        Assert.Equal(41, nonbinary.FromPosition<int>(Math.BitIncrement(0.75)));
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
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(Token), new(60, 100), new FixedTextMeasurer(), out var faults, Token);
        Assert.Empty(faults);
        Assert.NotNull(layout);
        Assert.Equal(["0", "1"], layout.Labels.Select(label => label.Text));
    }

    [Fact]
    public void SquareRootTicksUseOriginalUnitsAndLostPositionsRaiseWarnings()
    {
        var domain = new PreparedDomain(ExactNumber.FromInteger(0), ExactNumber.FromInteger(9));
        Assert.Equal(["0", "1", "4", "9"], Ticks.Choose(domain, 3, ScaleKind.SquareRoot).Select(t => t.Label));
        var layout = Draw(Plots.Line([0.0, 1, double.MaxValue], [1, 2, 3]).WithX(Axis.SquareRoot().WithMargin(0)));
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

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Plot.Raster;

namespace Axiotypic.Plot.Tests;

public class NumericTickTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly SizeD _size = new(640, 480);

    [Fact]
    public void OnlyVisibleTicksFollowTheReversedAxisAndTheResidualTableStaysTheSame()
    {
        var axis = Axis.Linear(new Range<int>(-12, 12)).WithTitle("Residual");
        var panel = Plots.Residuals([1, 3, 21], [9, -10, 1]);
        var original = Figure.Single(panel.WithY(axis)).Prepare(Token);
        var chosen = axis.WithTicks([-20, -10, 0, 10, 20]);
        var prepared = Figure.Single(panel.WithY(chosen)).Prepare(Token);
        Assert.Equal(original.Summary, prepared.Summary);
        Assert.Equal<double>(original.GetTable("residuals").Values<double>("residual"), prepared.GetTable("residuals").Values<double>("residual"));
        Assert.Equal(original.Panels[0].Y.Domain, prepared.Panels[0].Y.Domain);

        foreach (var direction in new[] { chosen, chosen.Reverse() })
        {
            var layout = Figure.Single(panel.WithY(direction)).Layout(_size, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture);
            var labels = layout.Labels.Where(label => label.Role == LabelRole.YTick).ToArray();
            Assert.Equal(["-10", "0", "10"], labels.Select(label => label.Text));
            foreach (var label in labels)
            {
                var expected = layout.Panels[0].Y!.ToPosition(int.Parse(label.Text, CultureInfo.InvariantCulture));
                Assert.Equal(expected, label.Box.Y + (label.Box.Height / 2), 9);
            }
        }
    }

    [Fact]
    public void CopiesValuesAndLiteralLabelsAndRestoresAutomaticTicks()
    {
        int[] values = [0, 1];
        string[] names = ["first", "last"];
        var axis = Axis.Linear().WithTicks(values, names);
        var equal = Axis.Linear().WithTicks([0, 1], ["first", "last"]);
        var hash = axis.GetHashCode();
        values[0] = 5;
        names[1] = "changed";
        Assert.Equal(equal, axis);
        Assert.Equal(hash, equal.GetHashCode());
        Assert.Equal(hash, axis.GetHashCode());
        Assert.NotEqual(axis, Axis.Linear().WithTicks([0, 1]));
        Assert.NotEqual(axis, Axis.Linear().WithTicks([0, 1], ["a", "b"]));
        Assert.Equal(Axis.Linear(), axis.WithAutomaticTicks());
        Assert.Equal(["first", "last"], Labels(axis.WithMargin(0).WithTitle("Time").Reverse()));
    }

    [Fact]
    public void EmptyAndFilteredRequestsNeverSupplyLimits()
    {
        var axis = Axis.Linear(new Range<int>(0, 2));
        Assert.Empty(Labels(axis.WithTicks<int>([])));
        Assert.Empty(Labels(axis.WithTicks([-1, 3])));
        Assert.Equal(["one"], Labels(axis.WithTicks([-1, 1, 3], ["below", "one", "above"])));
        Assert.Equal(Labels(axis), Labels(axis.WithTicks<int>([]).WithAutomaticTicks()));

        var empty = Figure.Single(Plots.Points(Array.Empty<int>(), Array.Empty<int>()).WithX(Axis.Linear().WithTicks([1, 2])));
        Assert.Null(empty.Prepare(Token).Panels[0].X.Domain);
        Assert.DoesNotContain(empty.Layout(TestContext.Current.CancellationToken).Labels, label => label.Role == LabelRole.XTick);
    }

    [Fact]
    public void EmptyRequestsWithAndWithoutLabelsShareAnAxis()
    {
        var axis = Axis.Linear();
        var empty = axis.WithTicks<int>([]);
        var labeled = axis.WithTicks<int>([], []);
        Assert.Equal(empty, labeled);
        Assert.Equal(empty.GetHashCode(), labeled.GetHashCode());
        Assert.NotEqual(axis, empty);

        var points = Plots.Points([0, 1], [0, 1]);
        var grid = Figure.Grid(1, 2, points.WithX(empty), points.WithX(labeled)).WithSharedX();
        Assert.DoesNotContain(grid.Layout(TestContext.Current.CancellationToken).Labels, label => label.Role == LabelRole.XTick);
    }

    [Fact]
    public void ReplacingTheDataFiltersTheOriginalRequestAgain()
    {
        var x = Axis.Linear().WithMargin(0).WithTicks([0, 1, 2], ["start", "middle", "end"]);
        var y = Column.Copy([2, 3]);
        var first = Figure.Single(Panel.Create(Mark.Line(Column.Copy([0, 1]), y).WithKey("fit")).WithX(x));
        var second = first.ReplaceLayer("fit", Mark.Line(Column.Copy([1, 2]), y));
        Assert.Equal(["middle", "end"], Visible(second));
        Assert.Equal(["start", "middle"], Visible(first));

        static string[] Visible(Figure figure) =>
            [.. figure.Layout(TestContext.Current.CancellationToken).Labels
                .Where(label => label.Role == LabelRole.XTick).Select(label => label.Text)];
    }

    [Fact]
    public void NumericLabelsUseTheLayoutCultureAndLiteralLabelsDoNot()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NegativeSign = "−";
        var axis = Axis.Linear(new Range<int>(-1, 1));
        Assert.Equal(["−0,2", "0,1"], Write(axis.WithTicks([-0.2, 0.1])));
        Assert.Equal(["-0.2", "0.1"], Write(axis.WithTicks([-0.2, 0.1], ["-0.2", "0.1"])));

        string[] Write(Axis x) =>
            [.. Figure.Single(Plots.Line([0, 1], [0, 1]).WithX(x)).Layout(_size, Figure.CreateDefaultTextStyle(12), culture)
                .Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text)];
    }

    [Fact]
    public void OnlyGeneratedLabelsLocalizeBothExponentSigns()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.PositiveSign = "POS";
        double[] values = [1.23e-20, 1.23e20];
        var axis = Axis.Log10(new Range<double>(values[0], values[1]));
        Assert.Equal(["1.23E-20", "1.23EPOS20"], Write(axis.WithTicks(values)));

        culture.NumberFormat.NegativeSign = "POS";
        Assert.Equal(["1.23E-20", "1.23E+20"], Write(axis.WithTicks(values)));

        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NegativeSign = "NEG";
        Assert.Equal(["1,23ENEG20", "1,23EPOS20"], Write(axis.WithTicks(values)));
        Assert.Equal(["1.23E-20", "1.23E+20"], Write(axis.WithTicks(values, ["1.23E-20", "1.23E+20"])));

        culture.NumberFormat.NumberDecimalSeparator = "+-";
        culture.NumberFormat.NegativeSign = "+.";
        culture.NumberFormat.PositiveSign = "-.";
        Assert.Equal(["1+-23E+.20", "1+-23E-.20"], Write(axis.WithTicks(values)));

        string[] Write(Axis x) =>
            [.. Figure.Single(Panel.Create().WithX(x)).Layout(_size, Figure.CreateDefaultTextStyle(12), culture)
                .Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text)];
    }

    [Fact]
    public void TheProjectionUsesTheOriginalUnitsAndPreservesNeighboringIntegers()
    {
        const long first = 1L << 53;
        var large = Axis.Linear(new Range<long>(first, first + 1)).WithTicks([first, first + 1]);
        Assert.Equal(["9007199254740992", "9007199254740993"], Labels(large));
        Assert.Equal(["1", "1.0000000000000001"],
            Labels(Axis.Linear(new Range<decimal>(1m, 1.0000000000000001m)).WithTicks([1m, 1.0000000000000001m])));

        Check(Axis.Log10().WithMargin(0), [1, 10, 100]);
        Check(Axis.SquareRoot().WithMargin(0), [0, 1, 4]);

        static void Check(Axis axis, int[] positions)
        {
            var panel = Plots.Line(positions, [1, 2, 3]).WithX(axis.WithTicks(positions));
            var layout = Figure.Single(panel).Layout(TestContext.Current.CancellationToken);
            var plot = layout.Panels[0];
            var middle = layout.Labels.Where(label => label.Role == LabelRole.XTick).ElementAt(1);
            var center = middle.Box.X + (middle.Box.Width / 2);
            Assert.Equal(plot.X!.ToPosition(positions[1]), center, 10);
            Assert.Equal(plot.PlotArea.X + (plot.PlotArea.Width / 2), center, 10);
        }
    }

    [Fact]
    public void InvalidListsFailAtTheCall()
    {
        var axis = Axis.Linear();
        Assert.Throws<ArgumentNullException>("values", () => axis.WithTicks<int>(null!));
        Assert.Throws<ArgumentNullException>("labels", () => axis.WithTicks([0], null!));
        Assert.Throws<ArgumentException>("values", () => axis.WithTicks([1, 1]));
        Assert.Throws<ArgumentException>("values", () => axis.Reverse().WithTicks([2, 1]));
        Assert.Throws<ArgumentException>("values", () => axis.WithTicks([double.NaN]));
        Assert.Throws<ArgumentException>("values", () => axis.WithTicks([double.PositiveInfinity]));
        Assert.Throws<ArgumentException>("values", () => axis.WithTicks([NaInt<int>.Na]));
        Assert.Throws<ArgumentException>("labels", () => axis.WithTicks([1], []));
        Assert.Throws<ArgumentException>("labels", () => axis.WithTicks([1], [null!]));
        Assert.Throws<ArgumentException>("labels", () => axis.WithTicks([1], [" "]));
        Assert.Throws<ArgumentException>("labels", () => axis.WithTicks([1, 2], ["same", "same"]));
    }

    [Fact]
    public void PreparationChecksTheKindAndEvenValuesOutsideTheLimits()
    {
        Check(Axis.Log10(new Range<int>(1, 10)).WithTicks([0, 2]), PlotDiagnosticCode.InvalidData);
        Check(Axis.SquareRoot().WithTicks([-1]), PlotDiagnosticCode.InvalidData);
        Check(Axis.Utc().WithTicks([1]), PlotDiagnosticCode.AxisTypeMismatch);
        Check(Axis.Category().WithTicks([1]), PlotDiagnosticCode.AxisTypeMismatch);

        static void Check(Axis axis, PlotDiagnosticCode code)
        {
            Assert.False(Figure.Single(Panel.Create().WithX(axis)).TryPrepare(out _, out var faults));
            var problem = Assert.Single(faults);
            Assert.Equal(code, problem.Code);
            Assert.Equal("x", problem.Channel);
            Assert.Equal("panel-1", problem.Panel);
        }
    }

    [Fact]
    public void SharingResolvesTheRequestBeforeFilteringAndRejectsConflicts()
    {
        var left = Plots.Points([0, 1], [0, 1]);
        var right = Plots.Points([2, 3], [2, 3]);
        var x = Axis.Linear().WithTicks([0, 3], ["low", "high"]);
        var grid = Figure.Grid(1, 2, left, right.WithX(x)).WithSharedX();
        var layout = grid.Layout(_size, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture);
        Assert.Equal(["low", "high", "low", "high"], layout.Labels.Where(l => l.Role == LabelRole.XTick).Select(l => l.Text));
        Assert.True(Figure.Grid(1, 2, left.WithX(x), right.WithX(Axis.Linear().WithTicks([0m, 3m], ["low", "high"])))
            .WithSharedX().TryPrepare(out _, out _));
        foreach (var other in new[] { Axis.Linear().WithTicks([0, 3], ["a", "b"]), Axis.Linear().WithTicks([0, 4], ["low", "high"]) })
        {
            var conflict = Figure.Grid(1, 2, left.WithX(x), right.WithX(other)).WithSharedX();
            Assert.False(conflict.TryPrepare(out _, out var faults));
            var problem = Assert.Single(faults);
            Assert.Equal(PlotDiagnosticCode.InvalidData, problem.Code);
            Assert.Equal("x", problem.Channel);
            Assert.Contains("panel-1", problem.Message, StringComparison.Ordinal);
            Assert.Contains("panel-2", problem.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void PanelsReuseTheTicksProjectedForTheirOwnRow()
    {
        var request = Panel.Create().WithX(Axis.Log10().WithMargin(0).WithTicks([1, 10, 100], ["a", "b", "c"]));
        var first = Plots.Line([1, 10], [0, 1]).WithX(Axis.Log10());
        var second = Plots.Line([10, 100], [0, 1]).WithX(Axis.Log10());
        var panels = Figure.Grid(2, 2, request, first, request, second).WithSharedX(AxisSharing.Row).Prepare(Token).Panels;

        CheckRow(0, ["a", "b"]);
        CheckRow(2, ["b", "c"]);

        void CheckRow(int start, string[] expected)
        {
            var ticks = panels[start].X.RequestedTicks!.Value;
            Assert.Equal(expected, ticks.Select(tick => tick.Label));
            Assert.True(ticks.AsSpan().Overlaps(panels[start + 1].X.RequestedTicks!.Value.AsSpan()));
            Assert.True(panels[start + 1].X.LiteralTickLabels);
        }
    }

    [Fact]
    public void ConflictingLimitsAreRejectedBeforeProjectingSharedTicks()
    {
        var log = Panel.Create().WithX(Axis.Log10().WithTicks([1]));
        var linear = Panel.Create().WithX(Axis.Linear(new Range<int>(0, 1)));
        var grid = Figure.Grid(1, 2, log, linear).WithSharedX();

        Assert.False(grid.TryPrepare(out _, out var faults));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(faults).Code);
    }

    [Fact]
    public void LayoutRetriesNeverSubstituteAutomaticTicks()
    {
        var points = Plots.Points([0, 1], [0, 1]);
        var wide = Axis.Linear().WithTicks([0], [new string('W', 100)]);
        foreach (var (panel, channel) in new[] { (points.WithX(wide), "x"), (points.WithY(wide), "y") })
        {
            var grid = Figure.Grid(1, 2, points, panel).WithSharedX().WithSharedY();
            foreach (var figure in new[] { Figure.Single(panel), grid })
            {
                Assert.False(figure.Prepare(Token).TryLayout(_size, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture,
                    TestContext.Current.CancellationToken, out _, out var faults));
                Assert.Contains(faults, fault => fault.Code == PlotDiagnosticCode.NotEnoughSpace
                    && fault.Panel == "panel-1" && fault.Channel == channel);
            }
        }
    }

    [Fact]
    public void ALeftEndpointLabelMustFitBesideTheVerticalLabels()
    {
        var axis = Axis.Linear(new Range<int>(0, 1));
        var y = axis.WithTicks([0], [new string('W', 12)]);
        var label = new string('W', 10);
        foreach (var x in new[] { axis.WithTicks([0], [label]), axis.Reverse().WithTicks([1], [label]) })
        {
            var panel = Panel.Create().WithX(x).WithY(y);
            var single = LayoutFaults(Figure.Single(panel));
            Assert.Equal("x", Assert.Single(single).Channel);
            Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, single[0].Code);

            var grid = Figure.Grid(2, 1, panel, panel).WithSharedX().WithSharedY();
            var faults = LayoutFaults(grid, new(180, 408));
            Assert.Equal(["panel-1", "panel-2"], faults.Select(fault => fault.Panel));
            Assert.All(faults, fault => Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "x"), (fault.Code, fault.Channel)));

            var wider = Figure.Single(panel).Layout(_size, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture);
            var tick = Assert.Single(wider.Labels, item => item.Role == LabelRole.XTick);
            Assert.True(tick.Box.Right <= _size.Width);
        }
    }

    [Fact]
    public void AdjacentSquareRootTicksStayInOrderEvenWhenTheirLabelsOverlap()
    {
        var x = Axis.SquareRoot(new Range<int>(1, 9))
            .WithTicks([4.0000000000000013m, 4.0000000000000014m], ["A", "B"]);
        var figure = Figure.Single(Panel.Create().WithX(x));
        var ticks = figure.Prepare(Token).Panels[0].X.RequestedTicks!.Value;
        Assert.Equal(Math.BitIncrement(0.5), ticks[0].Fraction);
        Assert.Equal(Math.BitIncrement(ticks[0].Fraction), ticks[1].Fraction);
        var fault = Assert.Single(LayoutFaults(figure, _size));
        Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, fault.Code);
        Assert.Equal("x", fault.Channel);

        var closer = x.WithTicks([4m, 4.00000000000000000001m], ["A", "B"]);
        var collision = Assert.Single(LayoutFaults(Figure.Single(Panel.Create().WithX(closer)), _size));
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, collision.Code);
    }

    [Fact]
    public void OversizedVerticalLabelsLeaveIndependentHorizontalFaultsVisible()
    {
        var axis = Axis.Linear(new Range<int>(0, 1));
        var panel = Panel.Create().WithY(axis.WithTicks([0], [new string('W', 40)]));
        var tooWide = axis.WithTicks([0, 1], [new string('W', 30), "b"]);
        var collapsed = Axis.Linear(new Range<double>(0, double.MaxValue)).WithTicks([0, double.Epsilon]);
        foreach (var (x, code) in new[] { (tooWide, PlotDiagnosticCode.NotEnoughSpace), (collapsed, PlotDiagnosticCode.PrecisionLoss) })
        {
            var faults = LayoutFaults(Figure.Single(panel.WithX(x)));
            Assert.Contains(faults, fault => fault.Channel == "y" && fault.Code == PlotDiagnosticCode.NotEnoughSpace);
            Assert.Contains(faults, fault => fault.Channel == "x" && fault.Code == code);
        }

        var narrow = axis.WithTicks([0, 1], ["a", "b"]);
        Assert.Equal("y", Assert.Single(LayoutFaults(Figure.Single(panel.WithX(narrow)))).Channel);
    }

    [Fact]
    public void APositionCollisionIsDifferentFromLabelsThatNeedMoreRoom()
    {
        var x = Axis.Linear(new Range<double>(0, double.MaxValue)).WithTicks([0, double.Epsilon]);
        var panel = Plots.Points([0, 1], [0, 1]).WithX(x);
        Assert.False(Figure.Single(panel).Prepare(Token).TryLayout(_size, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture,
            TestContext.Current.CancellationToken, out _, out var faults));
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, Assert.Single(faults).Code);
    }

    [Fact]
    public void TheLayoutAndTheFigureGiveTheSamePng()
    {
        var panel = Plots.Points([0, 1], [0, 1]).WithX(Axis.Linear().WithTicks([0, 1], ["start", "end"]));
        var figure = Figure.Single(panel);
        var token = TestContext.Current.CancellationToken;
        using var direct = new MemoryStream();
        using var reused = new MemoryStream();
        figure.WritePng(direct, 0.5, token);
        figure.Layout(token).WritePng(reused, 0.5, token);
        Assert.Equal(direct.ToArray(), reused.ToArray());
    }

    private static ImmutableArray<PlotDiagnostic> LayoutFaults(Figure figure, SizeD? size = null)
    {
        Assert.False(figure.Prepare().TryLayout(size ?? new(180, 200), Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture,
            TestContext.Current.CancellationToken, out _, out var faults));
        return faults;
    }

    private static string[] Labels(Axis axis) =>
        [.. Figure.Single(Plots.Points([0, 1], [1, 2]).WithX(axis)).Layout(TestContext.Current.CancellationToken).Labels
            .Where(label => label.Role == LabelRole.XTick).Select(label => label.Text)];
}

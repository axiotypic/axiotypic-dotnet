// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class SharedGridTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly SizeD _size = new(960, 680);
    private static readonly TextStyle _style = new(DejaVuSans.Regular, 12);

    [Fact]
    public void TheTextOfSharedFixedLimitsDoesNotDependOnPanelOrder()
    {
        const long end = 1L << 60;
        var counts = Panel.Create(Mark.Counts(Column.Copy(["A"])));
        var integers = counts.WithY(Axis.Linear(new Range<long>(0, end)));
        var doubles = counts.WithY(Axis.Linear(new Range<double>(0, end)));
        var first = Figure.Grid(1, 2, integers, doubles).WithSharedY().Prepare(Token);
        var second = Figure.Grid(1, 2, doubles, integers).WithSharedY().Prepare(Token);

        Assert.Equal(first.Summary, second.Summary);
        Assert.Contains("Y from 0 to 1.152921504606847E+18.", first.Summary, StringComparison.Ordinal);
        Assert.All(first.Panels.Concat(second.Panels), panel => Assert.True(panel.Y.WholeNumbers));
    }

    [Fact]
    public void SharedXUsesTheUnionAndReservesTheWidestVerticalLabels()
    {
        var left = Plots.Line([0, 2], [2, 3]).WithoutMargins();
        var right = Plots.Points([1m, 4m], ["Previous reporting period", "Current reporting period"])
            .WithY(Axis.Category().WithTitle("Period"));
        var grid = Figure.Grid(1, 2, left, right).WithSharedX();
        var layout = Layout(grid);
        var a = layout.Panels[0];
        var b = layout.Panels[1];
        Assert.Equal(a.PlotArea.Width, b.PlotArea.Width, 10);
        Assert.Equal(a.PlotArea.X, b.PlotArea.X - b.Bounds.X, 10);
        Assert.Equal(a.PlotArea.Y, a.Y!.ToPosition(3));
        Assert.Contains(layout.Labels, label => label.Role == LabelRole.YTick && label.Text == "Current reporting period");
        Assert.Equal(Ticks(a), Ticks(b));
        Assert.Contains("0", Ticks(a));
        Assert.Contains("4", Ticks(a));
        foreach (var panel in layout.Panels)
        {
            foreach (var value in new[] { 0, 1, 2, 4 })
            {
                Assert.Equal(value / 4.0, (panel.X!.ToPosition(value) - panel.PlotArea.X) / panel.PlotArea.Width, 12);
            }
        }

        IEnumerable<string> Ticks(PanelLayout panel) => layout.Labels
            .Where(label => label.Role == LabelRole.XTick && label.Box.X >= panel.Bounds.X && label.Box.X < panel.Bounds.Right)
            .Select(label => label.Text);
    }

    [Fact]
    public void SharedXReservesTheLargestCombinedMarginOfAnyOnePanel()
    {
        var left = Plots.Points(["A", "B"], ["x", "y"]).WithX(Axis.Category()).WithY(Axis.Category().WithTitle("Group"));
        var right = Plots.Points(["A", "B"], ["First item", "Last item"]).WithX(Axis.Category()).WithY(Axis.Category());
        var grid = Figure.Grid(1, 2, left, right).WithSharedX().Prepare(Token);

        // The ten-character label is wider than the other panel's title and short ticks together.
        var layout = FigureLayout.Create(grid, new(232, 160), new FixedTextMeasurer(), out var faults, TestContext.Current.CancellationToken);
        Assert.Empty(faults);
        Assert.NotNull(layout);
        Assert.All(layout.Panels, panel => Assert.Equal(8 + 60 + 9, panel.PlotArea.X - panel.Bounds.X));
    }

    [Fact]
    public void SharedYReservesRoomForAnAxisTitleAndTicksInDifferentCells()
    {
        var limits = Axis.Linear(new Range<int>(0, 1));
        var left = Panel.Create().WithX(Axis.Linear().WithTitle("Day")).WithY(limits);
        var right = Plots.Points([0, 1], [0, 1]);
        var grid = Figure.Grid(1, 2, left, right).WithSharedY().Prepare(Token);

        var layout = FigureLayout.Create(grid, new(328, 52), new FixedTextMeasurer(), out var faults, TestContext.Current.CancellationToken);
        Assert.Empty(faults);
        Assert.NotNull(layout);
        Assert.Equal(layout.Panels[0].PlotArea.Bottom, layout.Panels[1].PlotArea.Bottom);
        Assert.All(layout.Labels, label => Assert.InRange(label.Box.Bottom, 8, 44));
    }

    [Fact]
    public void GroupsFollowCellCoordinatesAndCombineSingletonsBeforePadding()
    {
        var first = Plots.Points([1], [4]).WithoutMargins();
        var second = Plots.Points([2], [5]).WithoutMargins();
        var third = Plots.Points([8], [6]).WithoutMargins();
        var grid = Figure.Grid(2, 3, first, null, second, null, null, third);
        var shared = grid.WithSharedX(AxisSharing.Row).WithSharedY(AxisSharing.Column);
        var panels = shared.Prepare(Token).Panels;
        Assert.Equal(new PreparedDomain(ExactNumber.FromInteger(1), ExactNumber.FromInteger(2)), panels[0].X.Domain);
        Assert.Equal(panels[0].X.Domain, panels[1].X.Domain);
        Assert.NotEqual(panels[1].X.Domain, panels[2].X.Domain);
        Assert.Equal(new PreparedDomain(ExactNumber.FromInteger(5), ExactNumber.FromInteger(6)), panels[1].Y.Domain);
        Assert.Equal(panels[1].Y.Domain, panels[2].Y.Domain);
        Assert.NotEqual(panels[0].Y.Domain, panels[1].Y.Domain);
        Assert.NotEqual(grid, shared);
        Assert.Equal(grid, shared.WithSharedX(AxisSharing.Independent).WithSharedY(AxisSharing.Independent));
        Assert.Equal(grid, grid.WithSharedLegend().WithSharedLegend(false));
        Assert.Equal(Figure.Single(first), Figure.Single(first).WithSharedX().WithSharedY().WithSharedLegend());
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.WithSharedX((AxisSharing)42));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.WithSharedY((AxisSharing)42));
    }

    [Fact]
    public void ReversedAxesAlignWithEmptyPanelsAndLocalLegends()
    {
        var line = Mark.Line(Column.Copy([1, 2]), Column.Copy([2, 4])).WithTitle("Measurements");
        var first = Panel.Create(line).WithY(Axis.Linear().Reverse().WithMargin(0)).WithX(Axis.Linear().WithTitle("Time"));
        var second = Plots.Points([1, 2], [3, 6]).WithY(Axis.Linear().Reverse().WithMargin(0));
        var grid = Figure.Grid(1, 3, Panel.Create(), first, second).WithSharedY();
        var layout = Layout(grid);
        Assert.Null(layout.Panels[0].X);
        Assert.Single(layout.Labels, label => label.Role == LabelRole.Legend);
        foreach (var panel in layout.Panels)
        {
            Assert.Equal(layout.Panels[0].PlotArea.Y, panel.PlotArea.Y);
            Assert.Equal(layout.Panels[0].PlotArea.Height, panel.PlotArea.Height);
            Assert.Equal(panel.PlotArea.Y, panel.Y!.ToPosition(2));
            Assert.Equal(panel.PlotArea.Bottom, panel.Y.ToPosition(6));
        }

        Assert.Contains("Y shared across the grid.", grid.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void AFixedDomainAppliesToAllPanelsAndOtherFixedLimitsMustAgreeExactly()
    {
        var points = Plots.Points([0, 12], [1, 2]);
        var one = points.WithX(Axis.Linear(new Range<int>(1, 10)));
        var two = points.WithX(Axis.Linear(new Range<decimal>(1, 10)));
        var grid = Figure.Grid(1, 3, points, one, two).WithSharedX();
        foreach (var panel in Layout(grid).Panels)
        {
            Assert.Equal(panel.PlotArea.X, panel.X!.ToPosition(1));
            Assert.Equal(panel.PlotArea.Right, panel.X.ToPosition(10));
        }

        var conflict = points.WithX(Axis.Linear(new Range<decimal>(1, 10.01m)));
        CheckConflict(one, conflict, PlotDiagnosticCode.InvalidData);
        CheckConflict(one, points.WithX(Axis.Linear().Reverse()), PlotDiagnosticCode.InvalidData);
    }

    [Fact]
    public void CategoryKeysAndOrderMustAgree()
    {
        var ab = Plots.Points(["A", "B"], [1, 2]).WithX(Axis.Category());
        var ba = Plots.Points(["B", "A"], [1, 2]).WithX(Axis.Category());
        var shared = Figure.Grid(1, 3, Panel.Create(), ab, ab).WithSharedX().Prepare(Token);
        Assert.All(shared.Panels, panel => Assert.Equal(["A", "B"], panel.X.Categories));
        CheckConflict(ab, ba, PlotDiagnosticCode.AxisTypeMismatch);
        CheckConflict(ab, Plots.Points([1, 2], [1, 2]), PlotDiagnosticCode.AxisTypeMismatch);
    }

    [Fact]
    public void SharedLegendUnitesNamedSeriesInPaintOrderAndCombinesTheirMarks()
    {
        var x = Column.Copy([0, 2]);
        var y = Column.Copy([1, 2]);
        var line = Mark.Line(x, y).WithTitle("Observed").WithKey("data");
        var points = Mark.Points(x, y).WithTitle("Observed").WithKey("data");
        var model = Mark.Line(x, y).WithTitle("Model");
        var grid = Figure.Grid(1, 2, Panel.Create(line, model), Panel.Create(model, points)).WithSharedLegend();
        var prepared = grid.Prepare(Token);
        var layers = prepared.Panels.SelectMany(panel => panel.Layers).ToArray();
        Assert.Equal([0, 1, 1, 0], layers.Select(layer => layer.Series));
        var first = LegendEntry.Group([.. layers])[0];
        Assert.NotNull(first.Lined);
        Assert.NotNull(first.Pointed);
        var layout = Layout(grid);
        var legend = layout.Labels.Where(label => label.Role == LabelRole.Legend);
        Assert.Equal(["Observed", "Model"], legend.Select(label => label.Text));
        Assert.All(legend, label => Assert.True(label.Box.Y >= layout.Panels[0].Bounds.Bottom));
        Assert.Contains("Shared legend.", prepared.Summary, StringComparison.Ordinal);
        Assert.Empty(layout.Diagnostics);
    }

    [Fact]
    public void ASharedSeriesNeedsAConsistentStyleAndTitle()
    {
        var line = Mark.Line(Column.Copy([1, 2]), Column.Copy([3, 4])).WithKey("data").WithTitle("Observed");
        foreach (var other in new[] { line.WithColor(Colors.Red), line.WithOpacity(0.5), line.WithLineWidth(4), line.WithTitle("Other") })
        {
            var grid = Figure.Grid(1, 3, Panel.Create(line), null, Panel.Create(other));
            Assert.True(grid.TryPrepare(out _, out _));
            Assert.False(grid.WithSharedLegend().TryPrepare(out _, out var diagnostics));
            var issue = Assert.Single(diagnostics);
            Assert.Equal(PlotDiagnosticCode.InvalidData, issue.Code);
            Assert.Equal("panel-3", issue.Panel);
            Assert.Equal("data", issue.Layer);
            Assert.Equal("legend", issue.Channel);
            Assert.Contains("panel-1", issue.Message, StringComparison.Ordinal);
            Assert.Contains("panel-3", issue.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SharedLegendChecksTheAvailablePageWidthAndWarningsAcrossPanels()
    {
        var line = Mark.Line(Column.Copy([1, 2]), Column.Copy([3, 4]));
        var panels = Enumerable.Range(0, 7).Select(i => Panel.Create(line.WithTitle($"Series {i}"))).ToArray();
        var layout = Layout(Figure.Grid(2, 4, panels).WithSharedLegend());
        var warning = Assert.Single(layout.Diagnostics);
        Assert.Equal(PlotDiagnosticCode.IndistinctSeries, warning.Code);
        Assert.Equal("panel-7", warning.Panel);

        var wide = Figure.Grid(1, 2, null, Panel.Create(line.WithTitle(new string('W', 200)))).WithSharedLegend();
        Assert.False(wide.Prepare(Token).TryLayout(_size, _style, out _, out var faults));
        var fault = Assert.Single(faults);
        Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, fault.Code);
        Assert.Equal("legend", fault.Channel);
        Assert.Equal("panel-2", fault.Panel);
    }

    private static void CheckConflict(Panel first, Panel second, PlotDiagnosticCode code)
    {
        var grid = Figure.Grid(1, 3, first, null, second).WithSharedX();
        Assert.False(grid.TryPrepare(out _, out var faults));
        var fault = Assert.Single(faults);
        Assert.Equal("x", fault.Channel);
        Assert.Equal(code, fault.Code);
        Assert.Contains("panel-1", fault.Message, StringComparison.Ordinal);
        Assert.Contains("panel-3", fault.Message, StringComparison.Ordinal);
    }

    private static PlotLayout Layout(Figure grid) => grid.Prepare().Layout(_size, _style, CultureInfo.InvariantCulture);
}

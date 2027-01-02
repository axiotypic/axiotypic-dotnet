// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class GridTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly SizeD _page = new(800, 600);
    private static readonly TextStyle _style = new(DejaVuSans.Regular, 12);

    [Fact]
    public void AOneCellGridIsASinglePanel()
    {
        var panel = Plots.Line([10, 20], [3, 8]);
        var single = Figure.Single(panel).WithTitle("Time");
        var grid = Figure.Grid(1, 1, panel).WithTitle("Time");

        Assert.Equal(single, grid);
        Assert.Equal(single.GetHashCode(), grid.GetHashCode());
        Assert.Equal(single.Prepare(Token).Summary, grid.Prepare(Token).Summary);
        Assert.Equal(TableEmitter.Write(single.Prepare(Token)), TableEmitter.Write(grid.Prepare(Token)));
        Assert.Equal(Write(single), Write(grid));
        var placed = Assert.Single(grid.Prepare(Token).Layout(_page, _style, CultureInfo.InvariantCulture, Token).Panels);
        Assert.Equal(new RectD(0, 0, _page.Width, _page.Height), placed.Bounds);
    }

    [Fact]
    public void EmptyCellsCountButDoNotCreatePanels()
    {
        var item = Plots.Line([1, 2], [3, 4]);
        Panel?[] cells = [null, item, null, item];
        var grid = Figure.Grid(2, 3, cells);
        Array.Clear(cells);
        Assert.Equal(2, grid.Rows);
        Assert.Equal(3, grid.Columns);
        Assert.Equal(["panel-2", "panel-4"], grid.PanelKeys);
        Assert.Equal([item, item], grid.Panels);
        Assert.Equal(Figure.Grid(2, 3, null, item, null, item, null, null), grid);
        Assert.NotEqual(Figure.Grid(2, 3, item, null, null, item), grid);
        Assert.NotEqual(Figure.Grid(3, 2, null, item, null, item), grid);
        Assert.Throws<ArgumentOutOfRangeException>(() => Figure.Grid(0, 1, item));
        Assert.Throws<ArgumentOutOfRangeException>(() => Figure.Grid(1, -1, item));
        Assert.Throws<ArgumentException>(() => Figure.Grid(1, 1, item, item));
        Assert.Throws<ArgumentException>(() => Figure.Grid(1, 2, null, null));
        Assert.Throws<ArgumentException>(() => Figure.Grid(1, 1));
    }

    [Fact]
    public void ARepeatedKeyRequiresThePanelForReadingOrReplacingALayer()
    {
        var grid = Measurements();
        var prepared = grid.Prepare(Token);
        Assert.Throws<ArgumentException>(() => prepared.GetTable("limits"));
        Assert.False(prepared.TryGetTable("limits", out var ambiguous));
        Assert.Null(ambiguous);
        Assert.False(prepared.TryGetTable("panel-3", "limits", out _));
        Assert.Throws<ArgumentException>(() => prepared.GetTable("panel-3", "limits"));
        Assert.False(prepared.TryGetTable("panel-2", "time", out _));
        Assert.Equal([10, 20], prepared.GetTable("panel-1", "limits").Values<int>("lower"));
        Assert.True(prepared.TryGetTable("panel-2", "limits", out var second));
        Assert.Equal([30, 40], second.Values<int>("lower"));
        Assert.Same(prepared.GetTable("time"), prepared.GetTable("panel-4", "time"));

        var replacement = Mark.RangeY([1, 2], [2, 3], [3, 4], caps: true);
        Assert.Throws<ArgumentException>(() => grid.ReplaceLayer("limits", replacement));
        Assert.Throws<ArgumentException>(() => grid.ReplaceLayer("panel-3", "limits", replacement));
        var changed = grid.ReplaceLayer("panel-2", "limits", replacement);
        Assert.Same(grid.Panels[0], changed.Panels[0]);
        Assert.Same(grid.Panels[2], changed.Panels[2]);
        Assert.Equal([2, 3], changed.Prepare(Token).GetTable("panel-2", "limits").Values<int>("lower"));
        Assert.Equal([30, 40], grid.Prepare(Token).GetTable("panel-2", "limits").Values<int>("lower"));
        Assert.Equal(grid.ReplaceLayer("panel-4", "time", replacement), grid.ReplaceLayer("time", replacement));
    }

    [Fact]
    public void AMessageGivesTheSizeOfThePanelAndListsEachKeyOnce()
    {
        var panel = Panel.Create(Mark.Histogram([1, 2], Bins.Edges([0, 2, 4]), HistogramScale.Count));
        var prepared = Figure.Grid(1, 2, panel, panel).Prepare(Token);

        // The gap between the cells is 8, so each has 50 of the 108 units.
        Assert.Null(FigureLayout.Create(prepared, new(108, 300), new FixedTextMeasurer(), out var faults, TestContext.Current.CancellationToken));
        Assert.All(faults, fault => Assert.Contains("but the panel of 50 by 300 leaves", fault.Message, StringComparison.Ordinal));
        Assert.EndsWith(
            "The layers with a table are 'layer-1'. (Parameter 'key')",
            Assert.Throws<ArgumentException>(() => prepared.GetTable("none")).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void MarksStayInTheirOwnCellsAndLeaveTheGutterAndBlankCellClear()
    {
        var line = Mark.Line(Column.Copy([-10, 10]), Column.Copy([1, 1])).WithLineWidth(6);
        var axis = Axis.Linear(new Range<int>(0, 2));
        var red = Panel.Create(line.WithColor(Colors.Red)).WithX(axis).WithY(axis);
        var blue = Panel.Create(line.WithColor(Colors.Blue)).WithX(axis).WithY(axis);
        var grid = Figure.Grid(2, 2, red, blue, null, red);
        var layout = grid.Prepare(Token).Layout(_page, _style, CultureInfo.InvariantCulture, Token);
        using var pixels = Rasterizer.Render(layout.Picture, cancellationToken: TestContext.Current.CancellationToken);
        var a = layout.Panels[0];
        var b = layout.Panels[1];
        var c = layout.Panels[2];
        var x = (int)a.X!.ToPosition(1);
        var y = (int)a.Y!.ToPosition(1);
        var right = (int)b.X!.ToPosition(1);
        var bottom = (int)c.Y!.ToPosition(1);
        Assert.Equal<byte>([255, 0, 0, 255], pixels.GetRowSpan(y).Slice(4 * x, 4));
        Assert.Equal<byte>([0, 0, 255, 255], pixels.GetRowSpan(y).Slice(4 * right, 4));
        Assert.Equal<byte>([255, 0, 0, 255], pixels.GetRowSpan(bottom).Slice(4 * right, 4));
        Assert.Equal<byte>([255, 255, 255, 255], pixels.GetRowSpan(bottom).Slice(4 * x, 4));
        Assert.Equal<byte>([255, 255, 255, 255], pixels.GetRowSpan(y).Slice(4 * 400, 4));
    }

    [Fact]
    public void LabelsAndInverseScalesUsePageCoordinatesInEveryCell()
    {
        var figure = Measurements();
        var layout = figure.Prepare(Token).Layout(_page, _style, CultureInfo.InvariantCulture, Token);
        Assert.Equal(figure.PanelKeys, layout.Panels.Select(panel => panel.Key));
        var first = layout.Panels[0].Bounds;
        var second = layout.Panels[1].Bounds;
        var last = layout.Panels[2].Bounds;
        Assert.Equal(8, second.X - first.Right, 10);
        Assert.Equal(8, last.Y - second.Bottom, 10);
        Assert.Equal(second.X, last.X);
        Assert.Equal(_page.Height, last.Bottom, 10);
        Assert.Single(layout.Labels, label => label.Role == LabelRole.FigureTitle);
        foreach (var label in layout.Labels.Where(label => label.Role != LabelRole.FigureTitle))
        {
            Assert.Single(layout.Panels, panel => Contains(panel.Bounds, label.Box));
        }

        for (var i = 0; i < layout.Panels.Length; i++)
        {
            var panel = layout.Panels[i];
            var area = panel.PlotArea;
            Assert.True(Contains(panel.Bounds, area));
            var lower = 10 + (20 * i);

            // The margin is 0.05 of the data, so it takes 0.05 / 1.1 of the axis.
            const double margin = 1.0 / 22;
            Assert.Equal(area.X + (margin * area.Width), panel.X!.ToPosition(1), 10);
            Assert.Equal(area.Right - (margin * area.Width), panel.X.ToPosition(2), 10);
            var end = i == 1 ? area.Y + (margin * area.Height) : area.Bottom - (margin * area.Height);
            Assert.Equal(end, panel.Y!.ToPosition(lower), 10);
            Assert.Equal(1.5, panel.X.FromPosition<double>(panel.X.ToPosition(1.5)), 10);
            Assert.Equal(lower + 6, panel.Y.FromPosition<int>(panel.Y.ToPosition(lower + 6)));
        }

        static bool Contains(RectD outer, RectD inner) =>
            outer.X <= inner.X && outer.Y <= inner.Y && outer.Right >= inner.Right && outer.Bottom >= inner.Bottom;
    }

    [Fact]
    public void PrecisionWarningsUseTheFinalPositionsOnThePage()
    {
        // These positions are distinct near the left edge, but round together farther from the page origin.
        const double next = 5e-17;
        var points = Plots.Points([0.0, next, 1.0], [1, 2, 3]);
        var layout = Figure.Grid(1, 2, points, points).Prepare(Token).Layout(_page, _style, CultureInfo.InvariantCulture, Token);
        var left = layout.Panels[0].X!;
        var right = layout.Panels[1].X!;
        Assert.NotEqual(left.ToPosition(0.0), left.ToPosition(next));
        Assert.Equal(right.ToPosition(0.0), right.ToPosition(next));
        var warning = Assert.Single(layout.Diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        Assert.Equal("panel-2", warning.Panel);
        Assert.Equal("x", warning.Channel);
    }

    [Fact]
    public void TheDescriptionAndClipsFollowTheOccupiedCells()
    {
        var grid = Measurements();
        var summary = grid.Prepare(Token).Summary;
        Assert.Equal("Grid of 2 by 2. " +
            "panel-1 (row 1, column 1). X from 0.95 to 2.05. Height (cm) from 9.25 to 25.75. limits (vertical ranges), 2 intervals. " +
            "panel-2 (row 1, column 2). X from 0.95 to 2.05. Mass (g) from 29.25 to 45.75. limits (vertical ranges), 2 intervals. " +
            "panel-4 (row 2, column 2). X from 0.95 to 2.05. Time (s) from 49.25 to 65.75. time (vertical ranges), 2 intervals.", summary);

        using var stream = new MemoryStream(Write(grid));
        var svg = XDocument.Load(stream);
        var description = Assert.Single(svg.Descendants(), node => node.Name.LocalName == "desc").Value.Split('\n');
        Assert.Equal(summary, description[0]);
        // The SVG writer appends each distinct label once, in drawing order.
        string[] titles = ["Measurements", "Height (cm)", "Mass (g)", "Time (s)"];
        Assert.Equal(titles, description.Skip(1).Where(titles.Contains));
        Assert.Equal(3, svg.Descendants().Attributes("clip-path").Count());
    }

    [Fact]
    public void ThePanelKeyIdentifiesTheBadRowEvenWhenTheLayerKeysMatch()
    {
        var x = Column.Copy([1, 2]);
        var good = Panel.Create(Mark.Points(x, Column.Copy([3.0, 4])).WithKey("sample"));
        var bad = Panel.Create(Mark.Points(x, Column.Copy([3.0, double.PositiveInfinity])).WithKey("sample"));
        var figure = Figure.Grid(2, 2, good, bad, null, bad);
        Assert.False(figure.TryPrepare(out var prepared, out var diagnostics));
        Assert.Null(prepared);
        Assert.Equal(["panel-2", "panel-4"], diagnostics.Select(item => item.Panel));
        Assert.All(diagnostics, item =>
        {
            Assert.Equal(PlotDiagnosticCode.InvalidData, item.Code);
            Assert.Equal("sample", item.Layer);
            Assert.Equal(1, item.Row);
        });
    }

    [Fact]
    public void AWarningIdentifiesThePanelAndLayerThatCausedIt()
    {
        var band = Mark.Band([1, 2], [0, 1], [3, 4]).WithKey("limits").WithTitle("Interval");
        var outer = Mark.Band([1, 2], [-1, 0], [4, 5]).WithKey("outer").WithTitle("Outer");
        var grid = Figure.Grid(1, 2, Panel.Create(band), Panel.Create(outer, band));
        var prepared = grid.Prepare(Token);
        var layout = prepared.Layout(_page, _style, CultureInfo.InvariantCulture, Token);
        var warning = Assert.Single(layout.Diagnostics);
        Assert.Equal(PlotDiagnosticCode.IndistinctSeries, warning.Code);
        Assert.Equal("panel-2", warning.Panel);
        Assert.Equal("limits", warning.Layer);
        Assert.Contains("Interval (band), 2 intervals.", prepared.Summary, StringComparison.Ordinal);
        Assert.Equal([3, 4], prepared.GetTable("panel-2", "limits").Values<int>("upper"));
    }

    [Fact]
    public void AnOversizedLabelNamesItsCellAndLeavesTheStreamEmpty()
    {
        var panel = Plots.Line([1, 2], [3, 4]);
        var wide = panel.WithX(Axis.Linear().WithTitle(new string('W', 50)));
        var figure = Figure.Grid(2, 2, panel, panel, null, wide);
        using var output = new MemoryStream();
        var error = Assert.Throws<PlotException>(() => figure.WriteSvg(output));
        Assert.Equal(0, output.Length);
        var fault = Assert.Single(error.Diagnostics);
        Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, fault.Code);
        Assert.Equal("panel-4", fault.Panel);
        Assert.Equal("x", fault.Channel);
    }

    private static Figure Measurements()
    {
        return Figure.Grid(2, 2, Reading(10, "Height (cm)"), Reading(30, "Mass (g)", reverse: true),
            null, Reading(50, "Time (s)", "time")).WithTitle("Measurements");

        static Panel Reading(int start, string title, string key = "limits", bool reverse = false)
        {
            var layer = Mark.RangeY([1, 2], [start, start + 10], [start + 5, start + 15], caps: false);
            var axis = Axis.Linear().WithTitle(title);
            return Panel.Create(layer.WithKey(key)).WithY(reverse ? axis.Reverse() : axis);
        }
    }

    private static byte[] Write(Figure figure)
    {
        using var stream = new MemoryStream();
        figure.WriteSvg(stream);
        return stream.ToArray();
    }
}

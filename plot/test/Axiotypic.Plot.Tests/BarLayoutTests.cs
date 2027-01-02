// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Plot.Tests;

public class BarLayoutTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OverlayIsTheDefaultAndPanelEditsKeepTheChoice()
    {
        var bars = Mark.Bars(["A"], [2]).WithKey("first");
        var panel = Panel.Create(bars);
        var grouped = panel.WithBarLayout(BarLayout.Grouped);
        Assert.Equal(panel, panel.WithBarLayout(BarLayout.Overlay));
        Assert.NotEqual(panel, grouped);
        Assert.False(Figure.Single(panel).Prepare(Token).TryGetTable("first", out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => panel.WithBarLayout((BarLayout)99));

        var next = Mark.Bars(["A"], [3]);
        var replacement = Mark.Bars(["A"], [4]);
        Panel Edit(Panel p) => p.Add(next).WithX(Axis.Category()).WithY(Axis.Linear()).ReplaceLayer("first", replacement);
        var edited = Edit(grouped);
        Assert.Equal(Edit(panel).WithBarLayout(BarLayout.Grouped), edited);
        Assert.Equal([4], Figure.Single(edited).Prepare(Token).GetTable("first").Values<int>("height"));
        Assert.Equal([2], Figure.Single(grouped).Prepare(Token).GetTable("first").Values<int>("height"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyBarsTakePlacesAndBothEndsAreClipped(bool reversed)
    {
        var first = Mark.Bars(["A"], [5]).WithColor(Colors.Blue);
        var second = Mark.Bars(["A"], [-2]).WithColor(Colors.Red);
        var panel = Panel.Create(first, Mark.RuleY(1), second).WithBarLayout(BarLayout.Grouped)
            .WithX(reversed ? Axis.Category().Reverse() : Axis.Category())
            .WithY(Axis.Linear(new Range<int>(-1, 3)));
        var layout = FixedTextLayout.Create(Figure.Single(panel).Prepare(Token));
        BarGeometry.Check(layout, "#0000ff", reversed ? 0.52 : 0.12, 0, reversed ? 0.88 : 0.48, 0.75);
        BarGeometry.Check(layout, "#ff0000", reversed ? 0.12 : 0.52, 0.75, reversed ? 0.48 : 0.88, 1);
    }

    [Fact]
    public void AnEmptyLayerReservesItsPlaceAndOneSeriesKeepsTheUsualWidth()
    {
        var empty = Mark.Bars(Column.Copy(["unused"]), Column.FromNullable<int>([null]));
        var bars = Mark.Bars(["A"], [5]).WithColor(Colors.Blue);
        var single = Panel.Create(bars).WithBarLayout(BarLayout.Grouped).WithY(Axis.Linear().WithMargin(0));
        BarGeometry.Check(FixedTextLayout.Create(Figure.Single(single).Prepare(Token)), "#0000ff", 0.1, 0, 0.9, 1);

        var pair = Figure.Single(
            Panel.Create(empty, bars).WithBarLayout(BarLayout.Grouped).WithY(Axis.Linear().WithMargin(0))).Prepare(Token);
        Assert.Equal([0], pair.GetTable("layer-1").OmittedRows);
        Assert.Contains("series 2 of 2", pair.Summary, StringComparison.Ordinal);
        var layout = FixedTextLayout.Create(pair);
        BarGeometry.Check(layout, "#0000ff", 0.52, 0, 0.88, 1);
        var area = layout.Panels[0].PlotArea;
        using var bitmap = Rasterizer.Render(layout.Picture, cancellationToken: TestContext.Current.CancellationToken);
        var row = bitmap.GetRowSpan((int)(area.Y + (0.5 * area.Height)));
        Assert.Equal<byte>([255, 255, 255, 255], row.Slice(4 * (int)(area.X + (0.3 * area.Width)), 4));
        Assert.Equal<byte>([0, 0, 255, 255], row.Slice(4 * (int)(area.X + (0.7 * area.Width)), 4));
    }

    [Theory]
    [InlineData(BarLayout.Grouped)]
    [InlineData(BarLayout.Stacked)]
    public void CountsKeepTheirPatternAndLegendEntry(BarLayout choice)
    {
        var bars = Mark.Bars(["A"], [2]).WithTitle("Total");
        var counts = Mark.Counts(Column.Copy(["A", "A"])).WithTitle("Count").WithColor(Colors.Blue).WithOpacity(0.5);
        var panel = Panel.Create(bars, counts).WithBarLayout(choice);
        var layout = FixedTextLayout.Create(Figure.Single(panel).Prepare(Token));
        Assert.Equal(["Total", "Count"], layout.Labels.Where(l => l.Role == LabelRole.Legend).Select(l => l.Text));
        var elements = XDocument.Parse(SvgFile.Write(layout.Picture)).Descendants().ToArray();
        Assert.Equal(2, elements.Count(e => e.Attribute("fill")?.Value == "#0000ff" && e.Attribute("fill-opacity")?.Value == "0.502"));
        Assert.Equal(2, elements.Count(e => e.Attribute("stroke-opacity")?.Value == "0.502"));
    }

    [Fact]
    public void ColumnsPreserveLevelsGapsAndCountMembership()
    {
        const long large = (1L << 53) + 1;
        var levels = CategorySet.CreateOrdered(40, 10, 70);
        var categories = Column.FromSeries(new Series<int>([70, 40, 10]).WithCategories(levels));
        var observations = Column.FromSeries(new Series<int>([70, 40, 70]).WithCategories(levels));
        var bars = Mark.Bars(categories, Column.FromNullable<long>([large, null, 3])).WithTitle("Total");
        var counts = Mark.Counts(observations, MissingObservationHandling.Omit).WithTitle("Count");
        var prepared = Figure.Single(Panel.Create(bars, counts).WithBarLayout(BarLayout.Grouped)).Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal([70, 10], table.Values<int>("category"));
        Assert.Equal([large, 3], table.Values<long>("height"));
        Assert.Equal([0, 2], table.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Equal([1], table.OmittedRows);
        var frequencies = prepared.GetTable("layer-2");
        Assert.Equal([1, 0, 2], frequencies.Values<int>("count"));
        Assert.Equal([0, 2], frequencies.SourceRows[2]);
        Assert.Empty(frequencies.SourceRows[1]);
        Assert.Contains("2 bars, 1 omitted", prepared.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void GroupingRequiresTheSameCategoryOrderAndUniqueHeights()
    {
        var first = Mark.Bars(["A", "B"], [1, 2]);
        foreach (var keys in new[] { new[] { "B", "A" }, ["A", "A"] })
        {
            var panel = Panel.Create(first, Mark.Bars(keys, [3, 4])).WithBarLayout(BarLayout.Grouped);
            Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
            Assert.NotEmpty(faults);
        }
    }
}

internal static class BarGeometry
{
    // The expected edges are fractions of the plot area, from its left and top.
    public static void Check(PlotLayout layout, string color, double left, double top, double right, double bottom)
    {
        var area = layout.Panels[0].PlotArea;
        var paths = XDocument.Parse(SvgFile.Write(layout.Picture)).Descendants();
        var path = Assert.Single(paths, e => e.Attribute("fill")?.Value == color);
        var corners = SvgFile.ReadPart(path.Attribute("d")!.Value.TrimStart('M').TrimEnd('Z'));
        Assert.Equal(area.X + (left * area.Width), corners.Min(p => p.X), 0.001);
        Assert.Equal(area.Y + (top * area.Height), corners.Min(p => p.Y), 0.001);
        Assert.Equal(area.X + (right * area.Width), corners.Max(p => p.X), 0.001);
        Assert.Equal(area.Y + (bottom * area.Height), corners.Max(p => p.Y), 0.001);
    }
}

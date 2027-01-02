// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Drawing;

namespace Axiotypic.Plot.Tests;

public class HiddenLegendTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly SizeD _size = new(960, 680);

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    public void AFigureWithAHiddenLegendLooksLikeOneWithoutTitles(bool isGrid, bool sharesAxes, bool sharesLegend)
    {
        var titled = Make(["Planned", "Measured", "Revised", "Final"]);
        var shown = FixedTextLayout.Create(titled.Prepare(Token));
        var hidden = FixedTextLayout.Create(titled.WithLegend(false).Prepare(Token));
        var untitled = FixedTextLayout.Create(Make(["", "", "", ""]).Prepare(Token));

        Assert.Equal(isGrid ? 4 : 2, shown.Labels.Count(label => label.Role == LabelRole.Legend));
        Assert.DoesNotContain(hidden.Labels, label => label.Role == LabelRole.Legend);
        Assert.Equal<PlacedLabel>(untitled.Labels, hidden.Labels);
        Assert.Equal(untitled.Panels.Select(panel => panel.PlotArea), hidden.Panels.Select(panel => panel.PlotArea));
        Assert.True(hidden.Panels[0].PlotArea.Height > shown.Panels[0].PlotArea.Height);
        Assert.Equal(SvgFile.Write(untitled.Picture), SvgFile.Write(hidden.Picture));

        Figure Make(string[] titles)
        {
            // A titled line has dashes of its own by default and an untitled one is solid, so set them for both.
            var lines = titles.Select((title, i) =>
                Mark.Line(Column.Copy([0, 2]), Column.Copy([i, i + 3])).WithTitle(title).WithDashes((LineDashes)i)).ToArray();
            var first = Panel.Create(lines.AsSpan(..2)).WithX(Axis.Linear().WithTitle("Day"));
            if (!isGrid)
            {
                return Figure.Single(first);
            }

            var grid = Figure.Grid(1, 2, first, Panel.Create(lines.AsSpan(2..))).WithSharedLegend(sharesLegend);
            return sharesAxes ? grid.WithSharedX().WithSharedY() : grid;
        }
    }

    [Fact]
    public void TheTitlesStayInTheSummaryAndTheTables()
    {
        var band = Mark.Band([0, 1], [1, 2], [3, 5]).WithTitle("Limits");
        var figure = Figure.Grid(1, 2, Panel.Create(band), Panel.Create(band));
        var hidden = figure.WithLegend(false);

        Assert.Equal(figure.Prepare(Token).Summary, hidden.Prepare(Token).Summary);
        Assert.Contains("Limits (band), 2 intervals.", hidden.Prepare(Token).Summary, StringComparison.Ordinal);
        Assert.Equal(["panel-1, Limits", "panel-2, Limits"], Tables(hidden));

        // A reader of the summary would look for a shared legend that is not there.
        var shared = figure.WithSharedLegend();
        Assert.Contains(" Shared legend.", shared.Prepare(Token).Summary, StringComparison.Ordinal);
        Assert.Equal(figure.Prepare(Token).Summary, shared.WithLegend(false).Prepare(Token).Summary);

        static IEnumerable<string> Tables(Figure figure) =>
            Assert.IsType<ImageBlock>(Assert.Single(figure.ToContent(ContentOptions.Default).Blocks)).Data.Blocks
                .Select(block => Assert.IsType<TableBlock>(block).Title!.ToString());
    }

    [Fact]
    public void ASharedSeriesKeepsOneStyleInEveryPanel()
    {
        var model = Mark.Line(Column.Copy([0, 2]), Column.Copy([1, 4])).WithTitle("Model");
        var observed = Mark.Points(Column.Copy([0, 2]), Column.Copy([2, 3])).WithTitle("Observed");
        var grid = Figure.Grid(1, 2, Panel.Create(model, observed), Panel.Create(observed));
        var shared = grid.WithSharedLegend().WithLegend(false);

        Assert.Equal([0, 1, 0], Series(grid.WithLegend(false)));
        Assert.Equal([0, 1, 1], Series(shared));

        // Different keys part two layers with the same title, as they do under a visible legend.
        var keyed = Figure.Grid(1, 2, Panel.Create(observed.WithKey("a")), Panel.Create(observed.WithKey("b"))).WithSharedLegend();
        Assert.Equal([0, 1], Series(keyed));
        Assert.Equal([0, 1], Series(keyed.WithLegend(false)));

        // A series still needs one style.
        var conflict = shared.ReplaceLayer("panel-2", "layer-1", observed.WithColor(Colors.Red));
        Assert.False(conflict.TryPrepare(out _, out var diagnostics));
        Assert.Equal(PlotDiagnosticCode.InvalidData, Assert.Single(diagnostics).Code);

        static IEnumerable<int?> Series(Figure figure) => figure.Prepare().Panels.SelectMany(panel => panel.Layers).Select(layer => layer.Series);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATitleThatCannotBeDrawnDoesNotStopTheLayout(bool sharesLegend)
    {
        // The default fonts have no such letter, and no page is wide enough for the other title.
        foreach (var title in new[] { "漢", new string('W', 200) })
        {
            var panel = Panel.Create(Mark.Line(Column.Copy([0, 2]), Column.Copy([1, 4])).WithTitle(title));
            var figure = Figure.Grid(1, 2, panel, null).WithSharedLegend(sharesLegend);
            Assert.NotEmpty(Layout(figure, false));
            Assert.Empty(Layout(figure.WithLegend(false), true));
        }

        static ImmutableArray<PlotDiagnostic> Layout(Figure figure, bool fits)
        {
            Assert.Equal(fits, figure.Prepare().TryLayout(_size, Figure.CreateDefaultTextStyle(), out _, out var diagnostics));
            return diagnostics;
        }
    }

    [Fact]
    public void SeriesThatLookAlikeAreStillReportedOnce()
    {
        // There are six styles, so the seventh series looks like the second without color.
        var lines = Enumerable.Range(0, 7)
            .Select(i => Mark.Line(Column.Copy([1, 2]), Column.Copy([i, i + 1])).WithTitle($"Series {i}").WithKey($"series-{i}")).ToArray();
        Figure[] figures =
        [
            Figure.Single(Panel.Create(lines)),
            Figure.Grid(1, 2, Panel.Create(lines[0]), Panel.Create(lines)),
            Figure.Grid(2, 4, [.. lines.Select(line => Panel.Create(line))]).WithSharedLegend(),
        ];
        string[] panels = ["panel-1", "panel-2", "panel-7"];
        foreach (var (figure, panel) in figures.Zip(panels))
        {
            foreach (var show in new[] { true, false })
            {
                var layout = figure.WithLegend(show).Layout(_size, Figure.CreateDefaultTextStyle(), CultureInfo.InvariantCulture);
                var warning = Assert.Single(layout.Diagnostics);
                Assert.Equal((PlotDiagnosticCode.IndistinctSeries, panel, "series-6"), (warning.Code, warning.Panel, warning.Layer));
            }
        }
    }

    [Fact]
    public void ALegendCanBeShownAgain()
    {
        var figure = Figure.Single(Panel.Create(Mark.RuleY(1).WithTitle("Target")));
        Assert.NotEqual(figure, figure.WithLegend(false));
        Assert.Equal(figure, figure.WithLegend(false).WithLegend());
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class LegendPositionTests
{
    private const double Tolerance = 1e-9;

    private static readonly SizeD _page = new(640, 480);
    private static readonly TextStyle _style = new(DejaVuSans.Regular, 12);

    // Each character is 6 units wide, and a line is 10 units high.
    private static readonly FixedTextMeasurer _text = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheLegendStartsLevelWithThePlotAreaAndTakesItsWidthFromIt()
    {
        var figure = Figure.Single(Lines("North", "South")).WithLegendPosition(LegendPosition.Right);
        var layout = Layout(figure, new(300, 200));

        // A sample of 24, a gap of 4 and five characters make 58. Another gap of 8 separates the legend from the plot area.
        // Half of the last tick label, "10", takes 6 of the room between the padding and the legend.
        var area = layout.Panels[0].PlotArea;
        const double legend = 300 - 8 - 58;
        Assert.Equal(legend - 8 - 6, area.Right, Tolerance);
        AssertPlace(layout, "North", new(legend + 28, area.Y, 30, 10));
        AssertPlace(layout, "South", new(legend + 28, area.Y + 14, 30, 10));

        // The bottom keeps no room for it.
        Assert.Equal(200 - 8 - 10 - 9, area.Bottom, Tolerance);
        CheckLabels(layout, new(300, 200));
    }

    [Fact]
    public void ATallLegendMovesUpAndThenTakesAnotherColumn()
    {
        var names = Enumerable.Range(1, 6).Select(i => $"L{i}").ToArray();
        var figure = Figure.Single(Lines(names).WithY(Axis.Linear(new Range<int>(0, 5)))).WithLegendPosition(LegendPosition.Right);

        // Six rows of 10 with five gaps of 4 need 80, and the padding 16. The plot area starts at 13, so the legend moves up to 8.
        var one = Layout(figure, new(300, 96));
        Assert.Single(Entries(one).Select(label => label.Box.X).Distinct());
        Assert.Equal(8, Entries(one)[0].Box.Y, Tolerance);
        CheckLabels(one, new(300, 96));

        // One unit less leaves room for five rows.
        var two = Layout(figure, new(300, 95));
        Assert.Equal(names, Entries(two).Select(label => label.Text));
        Assert.Equal([5, 1], Entries(two).GroupBy(label => label.Box.X).Select(column => column.Count()));
        Assert.Equal(24 + 4 + 12 + 12, Entries(two)[5].Box.X - Entries(two)[0].Box.X, Tolerance);
        CheckLabels(two, new(300, 95));
    }

    [Fact]
    public void ALongEntryBreaksOnlyWhenTheLegendWouldTakeMoreThanAThird()
    {
        // The entry is 25 characters long, so the legend is 28 + 150 wide on one line and 28 + 78 on two.
        var figure = Figure.Single(Lines("Northern sales by quarter", "South")).WithLegendPosition(LegendPosition.Right);

        Assert.Equal(["Northern sales by quarter", "South"], Entries(Layout(figure, new(534, 200))).Select(label => label.Text));
        var layout = Layout(figure, new(533, 200));
        Assert.Equal(["Northern sales", "by quarter", "South"], Entries(layout).Select(label => label.Text));
        Assert.Equal([0, 10, 24], Entries(layout).Select(label => Math.Round(label.Box.Y - Entries(layout)[0].Box.Y, 9)));
        CheckLabels(layout, new(533, 200));
    }

    [Fact]
    public void TwentyFourSeriesLeaveATallPlotArea()
    {
        var figure = Figure.Single(Lines([.. Enumerable.Range(1, 24).Select(i => $"Series {i}")]));
        Assert.False(figure.Prepare().TryLayout(_page, _style, CultureInfo.InvariantCulture, out _, out _));

        var layout = Draw(figure.WithLegendPosition(LegendPosition.Right));
        Assert.True(layout.Panels[0].PlotArea.Height >= 240);
        Assert.Equal(24, Entries(layout).Length);
        CheckLabels(layout, _page);
    }

    [Fact]
    public void ALargerPageIsNeverRefusedAndNoLabelsOverlap()
    {
        var panel = Lines("Sales in the northern region", "South", "Every region together")
            .WithX(Axis.Linear().WithTitle("Weeks since the start")).WithY(Axis.Linear().WithTitle("Sales"));
        Figure[] figures =
        [
            Figure.Single(panel).WithTitle("Sales by week and by region"),
            Figure.Grid(1, 2, panel, panel).WithSharedX().WithTitle("Sales by week and by region"),
            Figure.Grid(1, 2, panel, panel).WithSharedY().WithSharedLegend().WithTitle("Sales by week and by region"),
        ];
        Assert.All(figures, figure =>
        {
            var prepared = figure.WithLegendPosition(LegendPosition.Right).Prepare();
            var before = new bool[10];
            var fitted = 0;
            for (var width = 60; width <= 700; width += 32)
            {
                var fits = false;
                for (var i = 0; i < before.Length; i++)
                {
                    var page = new SizeD(width, 40 + (24 * i));
                    var layout = FigureLayout.Create(prepared, page, _text, out var faults, Token);
                    Assert.False(layout is null && (fits || before[i]), $"A page of {page} is refused, but a smaller one is not.");
                    before[i] = fits = layout is not null;
                    if (layout is null)
                    {
                        Assert.NotEmpty(faults);
                        continue;
                    }

                    Assert.Empty(faults);
                    CheckLabels(layout, page);
                    fitted++;
                }
            }

            Assert.InRange(fitted, 50, 21 * 10);
        });
    }

    [Fact]
    public void PanelsThatShareAnAxisKeepTheWidestRoomInTheirGroup()
    {
        var wide = Lines("Northern region", "South").WithX(Axis.Linear().WithTitle("Week"));
        var narrow = Lines("A").WithX(Axis.Linear().WithTitle("Week"));
        var none = Plots.Line([0, 10], [0, 5]).WithX(Axis.Linear().WithTitle("Week"));
        var grid = Figure.Grid(2, 2, wide, narrow, none, wide).WithLegendPosition(LegendPosition.Right);

        var separate = Draw(grid);
        Assert.NotEqual(separate.Panels[0].PlotArea.Width, separate.Panels[2].PlotArea.Width);
        CheckLabels(separate, _page);

        var shared = Draw(grid.WithSharedX().WithSharedY());
        CheckLabels(shared, _page);
        var first = Local(shared.Panels[0]);
        Assert.All(shared.Panels, panel =>
        {
            var area = Local(panel);
            Assert.Equal(first.X, area.X, Tolerance);
            Assert.Equal(first.Y, area.Y, Tolerance);
            Assert.Equal(first.Width, area.Width, Tolerance);
            Assert.Equal(first.Height, area.Height, Tolerance);
        });

        // By column, only the second column has room for the short entry alone, beside the long one below it.
        var columns = Draw(Figure.Grid(1, 2, narrow, wide).WithLegendPosition(LegendPosition.Right).WithSharedX(AxisSharing.Column));
        Assert.True(columns.Panels[0].PlotArea.Width > columns.Panels[1].PlotArea.Width);
    }

    [Fact]
    public void ASharedLegendTakesOneStripBeforeTheGridIsDivided()
    {
        var panel = Lines("North", "South");
        var grid = Figure.Grid(2, 2, panel, panel, panel, panel).WithSharedX().WithSharedY().WithSharedLegend().WithTitle("Sales")
            .WithLegendPosition(LegendPosition.Right);
        var layout = Layout(grid, new(500, 300));

        // The strip is 8 + 58 wide, so the cells share 434 units with a gap of 8. The title takes 8 + 10 above them.
        Assert.All(layout.Panels, item => Assert.Equal(213, item.Bounds.Width, Tolerance));
        Assert.Equal((300 - 18 - 8) / 2.0, layout.Panels[0].Bounds.Height, Tolerance);
        Assert.Equal(["North", "South"], Entries(layout).Select(label => label.Text));
        AssertPlace(layout, "North", new(500 - 8 - 30, layout.Panels[0].PlotArea.Y, 30, 10));
        CheckLabels(layout, new(500, 300));
    }

    [Fact]
    public void AMessageNamesTheEntryThatNeedsTheRoom()
    {
        var word = new string('n', 30);
        var single = Figure.Single(Lines("A", word)).WithLegendPosition(LegendPosition.Right);
        var faults = Fail(single, new(240, 200));
        Assert.Equal(["x", "legend"], faults.Select(fault => fault.Channel));
        Assert.Equal(
            $"On the right, the legend with the entry '{word}' takes 208 units of width. That leaves too little for the x axis of panel " +
            "'panel-1'. Use a larger page, smaller text or shorter entries.",
            faults[1].Message);

        // The panel without a legend fails because of its neighbor.
        var grid = Figure.Grid(1, 2, Plots.Line([0, 10], [0, 5]), Lines(word)).WithSharedX().WithLegendPosition(LegendPosition.Right);
        Assert.Equal(["panel-1", "panel-2"], Fail(grid, new(480, 200)).Where(fault => fault.Channel == "legend").Select(fault => fault.Panel));

        var shared = Figure.Grid(1, 2, Lines("A"), Lines(word)).WithSharedLegend().WithLegendPosition(LegendPosition.Right);
        var fault = Assert.Single(Fail(shared, new(290, 200)), fault => fault.Channel == "legend");
        Assert.Contains($"'{word}' takes 208 units of width. That leaves too little for the panels.", fault.Message, StringComparison.Ordinal);

        // An entry on two lines needs 20 units, but the page leaves 19 between the title and the bottom.
        var low = Fail(Figure.Single(Lines("Aaaaaaaa bbbbbbbb")).WithLegendPosition(LegendPosition.Right), new(105, 35));
        Assert.Contains(low, fault => fault.Message.StartsWith(
            "One column of the legend with the entry 'Aaaaaaaa bbbbbbbb' needs 20 units of height", StringComparison.Ordinal));
    }

    [Fact]
    public void EachLineOfAnEntryCanBeDrawnOnItsOwn()
    {
        // The font has the Serbian forms only for Cyrillic, so it cannot set the year on a line of its own with this feature.
        var style = new TextStyle(DejaVuSans.Regular, 12) { Language = "sr", Features = [new("locl")] };
        // It cannot set tick labels either, so the axis has none.
        var panel = Panel.Create(Mark.RuleY(1).WithTitle("Од маја 2026")).WithY(Axis.Linear().WithTicks<int>([]));
        var figure = Figure.Single(panel).WithLegendPosition(LegendPosition.Right);
        var layout = figure.Prepare().Layout(new(200, 200), style, CultureInfo.InvariantCulture, Token);
        Assert.Equal(["Од", "маја 2026"], Entries(layout).Select(label => label.Text));

        // Spaces around an entry take no room.
        var padded = Figure.Single(Panel.Create(Line("Year".PadRight(80)))).WithLegendPosition(LegendPosition.Right);
        Assert.Equal(["Year"], Entries(Layout(padded, new(200, 200))).Select(label => label.Text));
    }

    [Fact]
    public void OnlyTheRightChangesTheOutput()
    {
        // The version before legends had a position wrote these files.
        var panel = Lines("North", "South").WithX(Axis.Linear().WithTitle("Week"));
        var single = Figure.Single(panel).WithTitle("Sales");
        var grid = Figure.Grid(1, 2, panel, panel).WithSharedY().WithTitle("Sales");
        Assert.Equal("446CD7D937C11D7D28328E5876A96AF145187152962A1D2399ADC4268BE3FEC6", Digest(single));
        Assert.Equal("F07FF0D8AC45F772837BA185AC310EDFE095085DB77C5A0FE5E731BC82C118B0", Digest(grid));
        Assert.Equal("BE9A23DEE2751709692CB6DC961613B22E2D2225165BE1A65418AE7E52190FB3", Digest(grid.WithSharedLegend()));

        Assert.All([single, grid, grid.WithSharedLegend()], figure =>
        {
            var right = figure.WithLegendPosition(LegendPosition.Right);
            Assert.NotEqual(figure, right);
            Assert.NotEqual(Digest(figure), Digest(right));
            Assert.Equal(figure, right.WithLegendPosition(LegendPosition.Bottom));
            Assert.Equal(figure.GetHashCode(), right.WithLegendPosition(LegendPosition.Bottom).GetHashCode());
            Assert.Equal(figure.Prepare().Summary, right.Prepare().Summary);

            // The other settings keep the position.
            Assert.Equal(
                right.WithTitle("T").WithDescription("D").WithTheme(PlotTheme.Dark).WithSharedX().ReplaceLayer("panel-1", "layer-1", Line("N")),
                figure.WithTitle("T").WithDescription("D").WithTheme(PlotTheme.Dark).WithSharedX().ReplaceLayer("panel-1", "layer-1", Line("N"))
                    .WithLegendPosition(LegendPosition.Right));
        });
        Assert.Throws<ArgumentOutOfRangeException>("position", () => single.WithLegendPosition((LegendPosition)2));

        // Without a titled layer the position has no effect.
        var plain = Figure.Single(Plots.Line([0, 10], [0, 5]));
        Assert.Equal(Digest(plain), Digest(plain.WithLegendPosition(LegendPosition.Right)));
    }

    [Fact]
    public void BothLanguagesDrawTheSameLegend()
    {
        string[] names = ["Sales in the northern region by quarter", "South"];
        var csharp = Figure.Grid(1, 2, Lines(names), Lines(names)).WithSharedLegend();
        var fsharp = FSharp.Figure.withLegendPosition(LegendPosition.Right, csharp);
        csharp = csharp.WithLegendPosition(LegendPosition.Right);

        Assert.Equal(csharp, fsharp);
        Assert.Equal(csharp.Prepare().Summary, fsharp.Prepare().Summary);
        Assert.Equal(Digest(csharp), Digest(fsharp));
    }

    private static Layer Line(string title) => Mark.Line(Column.Copy([0, 10]), Column.Copy([0, 5])).WithTitle(title);

    /// <summary>Makes a panel with a line for each title and an x axis from 0 to 10.</summary>
    private static Panel Lines(params string[] titles) =>
        Panel.Create([.. titles.Select(Line)]).WithX(Axis.Linear(new Range<int>(0, 10)));

    private static PlacedLabel[] Entries(PlotLayout layout) => [.. layout.Labels.Where(label => label.Role == LabelRole.Legend)];

    private static RectD Local(PanelLayout panel) =>
        new(panel.PlotArea.X - panel.Bounds.X, panel.PlotArea.Y - panel.Bounds.Y, panel.PlotArea.Width, panel.PlotArea.Height);

    private static PlotLayout Draw(Figure figure) => figure.Prepare().Layout(_page, _style, CultureInfo.InvariantCulture, Token);

    private static string Digest(Figure figure)
    {
        using var stream = new MemoryStream();
        Draw(figure).WriteSvg(stream);
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }

    private static PlotLayout Layout(Figure figure, SizeD size)
    {
        var layout = FigureLayout.Create(figure.Prepare(), size, _text, out var faults, Token);
        Assert.Empty(faults.Select(fault => fault.Message));
        return layout!;
    }

    private static ImmutableArray<PlotDiagnostic> Fail(Figure figure, SizeD size)
    {
        Assert.Null(FigureLayout.Create(figure.Prepare(), size, _text, out var faults, Token));
        Assert.All(faults, fault => Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, fault.Code));
        return faults;
    }

    private static void AssertPlace(PlotLayout layout, string text, RectD box)
    {
        var label = Assert.Single(layout.Labels, label => label.Text == text);
        Assert.Equal(box.X, label.Box.X, Tolerance);
        Assert.Equal(box.Y, label.Box.Y, Tolerance);
        Assert.Equal(box.Width, label.Box.Width, Tolerance);
        Assert.Equal(box.Height, label.Box.Height, Tolerance);
        Assert.Equal(box.X, label.Baseline.X, Tolerance);
        Assert.Equal(box.Y + 8, label.Baseline.Y, Tolerance);
    }

    /// <summary>
    /// Checks that every label is inside the padding of the page and that no two of them overlap each other or a plot area. A box in the
    /// legend counts with its sample.
    /// </summary>
    private static void CheckLabels(PlotLayout layout, SizeD page)
    {
        var boxes = layout.Labels
            .Select(label => label.Role == LabelRole.Legend
                ? new RectD(label.Box.X - 28, label.Box.Y, label.Box.Width + 28, label.Box.Height)
                : label.Box)
            .Concat(layout.Panels.Select(panel => panel.PlotArea)).ToArray();
        for (var i = 0; i < boxes.Length; i++)
        {
            var box = boxes[i];
            Assert.True(
                box.X > 7.999 && box.Y > 7.999 && box.Right < page.Width - 7.999 && box.Bottom < page.Height - 7.999,
                $"{box} is not inside a page of {page}.");
            foreach (var other in boxes.AsSpan(0, i))
            {
                var width = Math.Min(box.Right, other.Right) - Math.Max(box.X, other.X);
                var height = Math.Min(box.Bottom, other.Bottom) - Math.Max(box.Y, other.Y);
                Assert.False(width > 0.001 && height > 0.001, $"{box} and {other} overlap on a page of {page}.");
            }
        }
    }
}

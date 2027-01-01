// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using StudyDesigner.Core.Charts;
using StudyDesigner.Core.Pages;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>The results: a message, the most important numbers, the charts and a table.</summary>
internal sealed class ResultsPanel : Component<ResultsPanelProps>
{
    public override Element Render()
    {
        var page = Props.Page;
        var isDark = UseIsDarkTheme();
        var palette = isDark ? ChartPalette.Dark : ChartPalette.Light;
        var (isTableOpen, setIsTableOpen) = UseState(false);
        var charts = page.Charts.Select(chart => Component<ChartCard, ChartCardProps>(new(chart, palette)).WithKey(chart.Key));
        List<Element> parts = [];
        if (page.Notice is { } notice)
        {
            parts.Add(Notice(notice, page.Progress));
        }

        if (!page.Tiles.IsEmpty)
        {
            parts.Add(Parts.Columns(Props.Width >= 760 ? 4 : Props.Width >= 380 ? 2 : 1,
                [.. page.Tiles.Select(tile => Tile(tile, palette))]));
        }

        if (!page.Charts.IsEmpty)
        {
            parts.Add(Parts.Columns(Props.Width >= 760 ? 2 : 1, [.. charts]));
        }

        if (page.Table is { } table)
        {
            // The charts of a t test show the same numbers, so its table is closed until somebody wants it.
            parts.Add(page.Inputs.Analysis == Core.AnalysisKind.PValue
                ? Expander(table.Title, Table(table), isTableOpen, setIsTableOpen)
                    .HAlign(Microsoft.UI.Xaml.HorizontalAlignment.Stretch)
                    .Set(static expander => expander.HorizontalContentAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch)
                : Parts.Section(table.Title, Parts.Note(table.Subtitle), Table(table)));
        }

        return VStack(Parts.Gap, [.. parts]);
    }

    private InfoBarElement Notice(StudyNotice notice, double? progress)
    {
        var bar = InfoBar(notice.Title, notice.Message).IsClosable(false);
        bar = notice.IsWarning ? bar.Warning() : bar.Informational();
        bar = notice.Action switch
        {
            NoticeAction.Simulate => (bar with { ActionButtonContent = "Simulate" }).ActionButtonClick(Props.Simulate),
            NoticeAction.Cancel => (bar with { ActionButtonContent = "Cancel" }).ActionButtonClick(Props.Cancel),
            _ => bar,
        };
        if (progress is { } share)
        {
            bar = bar.Content(Progress(100 * share).AutomationName("Progress of the simulation").Margin(0, 0, 16, 16));
        }

        // Reactor leaves the button of an earlier notice in place, so a notice with another button is another control.
        return bar.WithKey($"{notice.Action}");
    }

    private static BorderElement Tile(ResultTile tile, ChartPalette palette) => Card(VStack(4,
            HStack(8, tile.Color is { } color ? Parts.Dot(palette[color]) : Empty(), TextBlock(tile.Label).TextWrapping()),
            Title(tile.Value),
            Parts.Note(tile.Caption)))
        .Padding(Parts.Gap);

    private static GridElement Table(ResultTable table)
    {
        List<Element> cells =
            [.. table.Headings.Select((heading, column) => BodyStrong(heading).TextWrapping().Grid(row: 0, column: column))];
        for (var row = 0; row < table.Rows.Length; row++)
        {
            cells.AddRange(table.Rows[row].Select((cell, column) =>
                TextBlock(cell).TextWrapping().IsTextSelectionEnabled().Grid(row: row + 1, column: column)));
        }

        return Grid([.. table.Headings.Select((heading, column) => GridSize.Star(Weight(heading, column)))],
            Parts.Repeat(GridSize.Auto, table.Rows.Length + 1), [.. cells]) with
        {
            ColumnSpacing = Parts.Gap,
            RowSpacing = 10,
        };

        // A column is as wide as its longest text needs. A minimum keeps the widths still while numbers arrive.
        double Weight(string heading, int column) =>
            double.Max(18, double.Max(heading.Length, table.Rows.Max(row => row[column].Length)));
    }
}

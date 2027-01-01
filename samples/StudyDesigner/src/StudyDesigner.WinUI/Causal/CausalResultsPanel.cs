// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using StudyDesigner.Core.Causal;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI.Causal;

/// <summary>
/// The results below the graph: what each choice costs, or else what answers the question without one, and the predictions.
/// </summary>
internal sealed class CausalResultsPanel : Component<CausalResultsPanelProps>
{
    private const int ShownPredictions = 4;

    // A graph with ten variables to choose from has 1,024 choices. Nobody reads that many.
    private const int MostRows = 100;

    private static readonly GridSize[] s_choiceColumns = [GridSize.Px(20), GridSize.Star(5), GridSize.Star(1.2), GridSize.Star(2), GridSize.Star(2)];
    private static readonly GridSize[] s_frontDoorColumns = [GridSize.Star(3), GridSize.Star(2)];
    private static readonly GridSize[] s_remedyColumns = [GridSize.Star(5), GridSize.Star(2), GridSize.Star(2), GridSize.Px(60)];

    public override Element Render()
    {
        var page = Props.Page;
        var (areAllChoicesShown, showAllChoices) = UseState(false);
        var (areAllPredictionsShown, showAllPredictions) = UseState(false);
        List<Element> cards = [];
        if (!page.Choices.IsEmpty)
        {
            cards.Add(Choices());
        }
        else if (!page.Remedies.IsEmpty)
        {
            cards.Add(Remedies());
        }

        if (page.PredictionsSubtitle.Length > 0)
        {
            cards.Add(Predictions());
        }

        return VStack(Parts.Gap,
            When(!page.FrontDoor.IsEmpty, FrontDoor),
            Parts.Split(Props.Width >= 760 && cards.Count == 2, [GridSize.Star(2.1), GridSize.Star()], [.. cards]));

        Element FrontDoor() => Parts.Section("Front-door analysis",
            Parts.Note(page.FrontDoorSubtitle),
            VStack(0,
            [
                Row(s_frontDoorColumns, false, [Heading("Regression"), Heading("Keep")]),
                .. page.FrontDoor.Select(row => Row(s_frontDoorColumns, false, [Text(row.Regression), Text(row.Keep)]).WithKey(row.Regression)),
            ]),
            Parts.Note(page.FrontDoorCaution));

        Element Choices()
        {
            var rows = areAllChoicesShown ? page.Choices.Take(MostRows) : page.Choices.Where(row => row.IsKey);
            var all = page.Choices.Length > MostRows
                ? $"Show {MostRows} of {page.Choices.Length.ToString("N0", CultureInfo.InvariantCulture)}"
                : $"Show all {page.Choices.Length}";
            return Parts.Section("What each choice costs",
                Parts.Note(page.ChoicesSubtitle),
                VStack(0,
                [
                    Row(s_choiceColumns, false, [Empty(), .. page.ChoiceHeadings.Select(Heading)]),
                    .. rows.Select(row => Choice(row).WithKey(row.Name)),
                ]),
                HStack(8,
                    When(page.Choices.Any(row => !row.IsKey), () =>
                        HyperlinkButton(areAllChoicesShown ? "Show fewer" : all, onClick: () => showAllChoices(!areAllChoicesShown))),
                    When(Props.Plan is not null, () =>
                        HyperlinkButton("Plan this study in Power and assurance", onClick: Props.Plan))));
        }

        Element Choice(ChoiceRow row)
        {
            var isValid = row.Reason is null;
            var mark = Icon(FontIcon(isValid ? "\uE73E" : "\uE711", fontSize: 12))
                .Foreground(Parts.ToBrush(isValid ? Props.Palette.Success : Props.Palette.Problem))
                .AutomationName(isValid ? "Valid" : "Not valid");
            Element[] cells = isValid
                ? [mark, Text(row.Name), Text(row.Finds), Text(row.Power), Text(row.People)]
                : [mark, Text(row.Name), Text(row.Finds), Text(row.Reason!).Foreground(Theme.SecondaryText)];
            return Row(s_choiceColumns, row.IsCurrent, cells).AutomationName(row.IsCurrent ? "The analysis now" : "");
        }

        Element Remedies() => Parts.Section(page.RemediesTitle,
            Parts.Note(page.ChoicesSubtitle),
            VStack(0,
            [
                Row(s_remedyColumns, false, [.. page.ChoiceHeadings.Where((_, i) => i != 1).Select(Heading), Empty()]),
                .. page.Remedies.Select(row => Row(s_remedyColumns, false,
                    [
                        VStack(2, TextBlock(row.Title).TextWrapping(), Parts.Note(row.Message)),
                        Text(row.Power),
                        Text(row.People),
                        Button(row.Suggestion.Text, () => Props.Apply(row.Suggestion)).HelpText(row.Title),
                    ]).WithKey(row.Title)),
            ]));

        Element Predictions()
        {
            var rows = page.Predictions.Take(areAllPredictionsShown ? int.MaxValue : ShownPredictions);
            return Parts.Section("What your data should show",
            [
                Parts.Note(page.PredictionsSubtitle),
                .. rows.Select((row, i) => VStack(2, TextBlock(row.Pair).TextWrapping(), Parts.Note(row.Among)).WithKey($"{i}")),
                When(page.Predictions.Length > ShownPredictions, () =>
                    HyperlinkButton(areAllPredictionsShown ? "Show fewer" : $"Show all {page.Predictions.Length}",
                        onClick: () => showAllPredictions(!areAllPredictionsShown))),
            ]);
        }
    }

    private static Element Heading(string text) => Parts.Note(text);

    private static TextBlockElement Text(string text) =>
        TextBlock(text).TextWrapping().IsTextSelectionEnabled().VAlign(VerticalAlignment.Center);

    // The last cell takes the columns that are left.
    private static BorderElement Row(GridSize[] columns, bool isMarked, Element[] cells)
    {
        var row = Border(Grid(columns, [GridSize.Auto], [.. cells.Select((cell, i) => cell.Grid(row: 0, column: i,
                columnSpan: i == cells.Length - 1 ? columns.Length - i : 1))]) with
        {
            ColumnSpacing = 12,
        }).Padding(8, 7).CornerRadius(4);
        return isMarked ? row.Background(Theme.SubtleFill).WithBorder(Theme.CardStroke) : row;
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using StudyDesigner.Core;
using StudyDesigner.Core.Causal;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI.Causal;

/// <summary>
/// The causal graph page. It holds the graph and the edits, starts the analysis, and shows the page that
/// <see cref="StudyDesigner.Core"/> makes of the results.
/// </summary>
internal sealed class CausalGraphPage : Component<CausalGraphPageProps>
{
    public override Element Render()
    {
        var (history, update) = UseReducer(new EditHistory<CausalInputs>(CausalInputs.Example));
        var (result, setResult) = UseState<CausalPage?>(null);
        var (error, setError) = UseState<Exception?>(null);
        var (isCodeOpen, setIsCodeOpen) = UseState(false);
        var analyzing = UseRef<LatestWork<CausalInputs, CausalPage>?>(null);
        var isDark = UseIsDarkTheme();
        var palette = isDark ? GraphPalette.Dark : GraphPalette.Light;
        var (windowWidth, _) = UseWindowSize();
        if (error is not null)
        {
            throw new InvalidOperationException("The graph could not be analyzed.", error);
        }

        var inputs = history.Value;
        var isComplete = inputs.GetProblems().IsEmpty;
        UseEffect(() =>
        {
            var analyst = new CausalAnalyst();
            var work = new LatestWork<CausalInputs, CausalPage>(
                (request, token) => CausalPage.Create(analyst.Analyze(request, token)), setResult, setError);
            analyzing.Current = work;
            return work.Dispose;
        });
        UseEffect(() =>
        {
            if (isComplete)
            {
                analyzing.Current!.Request(inputs);
            }
        }, inputs);

        var page = isComplete ? result : CausalPage.ForProblems(inputs);

        // An analysis takes a moment, so after an edit the page still shows the one for the earlier inputs.
        var current = page is { Analysis: not null } && page.Inputs.HasSameResults(inputs) ? page : null;
        var isWide = windowWidth >= Parts.WideWindow;
        var width = windowWidth - (2 * Parts.PagePadding) - (isWide ? Parts.InputsWidth + Parts.Gap : 0);
        var form = Component<CausalInputsPanel, CausalInputsPanelProps>(new(inputs, page, Edit));
        var results = VStack(Parts.Gap,
        [
            page is null ? Empty() : Notice(page.Notice),
            page is null or { Tiles.IsEmpty: true }
                ? Empty()
                : Parts.Columns(width >= 760 ? 4 : width >= 380 ? 2 : 1, [.. page.Tiles.Select(tile => Parts.Tile(
                    tile.Label, tile.Value, tile.Caption, tile.Kind is { } kind ? palette[kind] : null))]),
            Component<GraphCard, GraphCardProps>(
                new(history, page?.Analysis, palette, width, Props.IsActive, Edit, update)).WithKey("graph"),
            page is null
                ? Empty()
                : Component<CausalResultsPanel, CausalResultsPanelProps>(new(page, palette, width, Apply,
                    current?.CreateStudy(new()) is null ? null : () => Props.Plan(current))),
        ]);

        return Grid([GridSize.Star()], [GridSize.Star()],
            ScrollView(VStack(Parts.Gap,
                Parts.Header("Causal graph", "Which analyses answer your question, and how many people does each one need?",
                    current is null ? null : () => (CausalReport.ToMarkdown(current), CausalReport.ToHtml(current)),
                    current is null ? null : () => setIsCodeOpen(true)),
                Parts.Split(isWide, [GridSize.Px(Parts.InputsWidth), GridSize.Star()], form, results)).Padding(Parts.PagePadding)),
            Component<CodeDialog, CodeDialogProps>(new(
                isCodeOpen && page?.Analysis is { } analysis ? CausalCode.Create(analysis) : null, () => setIsCodeOpen(false))));

        void Edit(Func<CausalInputs, CausalInputs> change, string? action = null) => update(old =>
        {
            var changed = change(old.Value);
            return ReferenceEquals(changed, old.Value) ? old : old.Edit(changed, action);
        });

        // The suggestion belongs to the inputs of the results. If those are not the inputs any more, new results are on their way.
        void Apply(Suggestion suggestion) => Edit(old => page?.Inputs == old ? suggestion.Inputs : old);

        InfoBarElement Notice(CausalNotice notice)
        {
            var bar = InfoBar(notice.Title, notice.Message).IsClosable(false);
            bar = notice.Level switch
            {
                NoticeLevel.Success => bar.Success(),
                NoticeLevel.Problem => bar.Error(),
                _ => bar.Informational(),
            };
            if (notice.Suggestion is { } suggestion)
            {
                bar = (bar with { ActionButtonContent = suggestion.Text }).ActionButtonClick(() => Apply(suggestion));
            }

            // Reactor leaves the button of an earlier notice in place, so a notice with another button is another control.
            return bar.WithKey($"notice {notice.Suggestion?.Text}");
        }
    }
}

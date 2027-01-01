// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using StudyDesigner.Core;
using StudyDesigner.Core.Pages;
using StudyDesigner.Core.Simulation;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>
/// The power and assurance page. It holds the inputs, starts the work that they need, and shows the page that
/// <see cref="StudyDesigner.Core"/> makes of the results.
/// </summary>
internal sealed class PowerPage : Component
{
    private const double InputsWidth = 340;

    public override Element Render()
    {
        var (inputs, update) = UseReducer(new StudyInputs());
        var (plan, setPlan) = UseState<StudyPage?>(null);
        var (simulation, setSimulation) = UseState<SimulationState?>(null);
        var (error, setError) = UseState<Exception?>(null);
        var (isCodeOpen, setIsCodeOpen) = UseState(false);
        var planning = UseRef<LatestWork<StudyInputs, StudyPage>?>(null);
        var simulating = UseRef<SimulationRunner?>(null);
        var (windowWidth, _) = UseWindowSize();

        if (error is not null)
        {
            // Work on another thread has nobody to catch what it throws. Reactor shows an error of the UI thread.
            throw new InvalidOperationException("The results could not be calculated.", error);
        }

        var isComplete = inputs.GetProblems().IsEmpty;
        var isPlan = inputs.Analysis == AnalysisKind.PValue;
        UseEffect(() =>
        {
            var planner = new StudyPlanner();
            var work = new LatestWork<StudyInputs, StudyPage>(
                (request, token) => PlanPage.Create(planner.Plan(request, token)), setPlan, setError);
            // One processor stays free for the window.
            var runner = new SimulationRunner(setSimulation, setError, int.Max(1, Environment.ProcessorCount - 1));
            (planning.Current, simulating.Current) = (work, runner);
            return () =>
            {
                work.Dispose();
                runner.Dispose();
            };
        });
        UseEffect(() =>
        {
            if (isComplete && isPlan)
            {
                planning.Current!.Request(inputs);
            }
        }, inputs);
        UseEffect(() =>
        {
            // Results for other inputs would mislead, so an edit ends the simulation.
            if (simulation?.IsFor(inputs) == false)
            {
                simulating.Current!.Discard();
                setSimulation(null);
            }
        }, inputs);

        var page = !isComplete ? StudyPage.ForProblems(inputs)
            : isPlan ? plan
            : SimulationPage.Create(simulation?.IsFor(inputs) == true ? simulation with { Inputs = inputs } : new(inputs));

        // A plan takes a moment, so after an edit the page still shows the one for the earlier inputs.
        var isCurrent = page?.Inputs == inputs;
        var isWide = windowWidth >= 1000;
        var resultsWidth = windowWidth - (2 * Parts.PagePadding) - (isWide ? InputsWidth + Parts.Gap : 0);
        var form = Component<InputsPanel, InputsPanelProps>(new(inputs, update));
        var results = page is null
            ? Empty()
            : Component<ResultsPanel, ResultsPanelProps>(new(page, resultsWidth,
                    () => simulating.Current!.Start(inputs), () => simulating.Current!.Stop()))
                .Opacity(isCurrent ? 1 : 0.5).OpacityTransition(TimeSpan.FromMilliseconds(200)).ItemStatus(isCurrent ? "" : "Updating");

        return Grid([GridSize.Star()], [GridSize.Star()],
            ScrollView(VStack(Parts.Gap,
                Header(isCurrent ? page : null, isComplete, () => setIsCodeOpen(true)),
                isWide
                    ? Parts.SideBySide(Parts.Gap, [GridSize.Px(InputsWidth), GridSize.Star()], form, results)
                    : VStack(Parts.Gap, form, results)).Padding(Parts.PagePadding)),
            Component<CodeDialog, CodeDialogProps>(new(isCodeOpen && isComplete ? StudyCode.Create(inputs) : null,
                () => setIsCodeOpen(false))));
    }

    private static GridElement Header(StudyPage? page, bool isComplete, Action showCode) =>
        Parts.SideBySide(Parts.Gap, [GridSize.Star(), GridSize.Auto],
            VStack(4,
                Title("Power and assurance").HeadingLevel(Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1),
                TextBlock("How likely is this study to find a gain, and how many people does it need?")
                    .TextWrapping().Foreground(Theme.SecondaryText)),
            HStack(8,
                Component<CopyButton, CopyButtonProps>(new("Copy report", page is { Tiles.IsEmpty: false } ? page : null)),
                Button("Show code", showCode).IsEnabled(isComplete)).VAlign(Microsoft.UI.Xaml.VerticalAlignment.Center));
}

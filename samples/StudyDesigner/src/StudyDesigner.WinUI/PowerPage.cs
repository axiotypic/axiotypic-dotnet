// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using StudyDesigner.Core;
using StudyDesigner.Core.Kinds;
using StudyDesigner.Core.Pages;
using StudyDesigner.Core.Simulation;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>
/// The power and assurance page. It starts the work that the inputs need, and shows the page that
/// <see cref="StudyDesigner.Core"/> makes of the results.
/// </summary>
internal sealed class PowerPage : Component<PowerPageProps>
{
    public override Element Render()
    {
        var inputs = Props.Draft.Inputs;
        var (plan, setPlan) = UseState<StudyPage?>(null);
        var (simulation, setSimulation) = UseState<PageSimulation?>(null);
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

        // A kind of study needs either a calculation, which follows each edit, or a simulation, which waits for the person.
        var newSimulation = isComplete ? inputs.Kind.CreateSimulation(inputs) : null;
        var isCalculated = isComplete && newSimulation is null;
        UseEffect(() =>
        {
            var calculator = new StudyCalculator();
            var work = new LatestWork<StudyInputs, StudyPage>(
                calculator.Calculate, setPlan, setError);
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
            if (isCalculated)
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
            : newSimulation is null ? plan
            : (simulation?.IsFor(inputs) == true ? simulation : newSimulation).CreatePage(inputs);

        // A plan takes a moment, so after an edit the page still shows the one for the earlier inputs.
        var isCurrent = page?.Inputs == inputs;
        var isWide = windowWidth >= Parts.WideWindow;
        var resultsWidth = windowWidth - (2 * Parts.PagePadding) - (isWide ? Parts.InputsWidth + Parts.Gap : 0);
        var form = Component<InputsPanel, InputsPanelProps>(new(Props.Draft, Props.Update));
        var results = page is null
            ? Empty()
            : Component<ResultsPanel, ResultsPanelProps>(new(page, resultsWidth,
                    () => simulating.Current!.Start(newSimulation!), () => simulating.Current!.Stop()))
                .Opacity(isCurrent ? 1 : 0.5).OpacityTransition(TimeSpan.FromMilliseconds(200)).ItemStatus(isCurrent ? "" : "Updating");

        return Grid([GridSize.Star()], [GridSize.Star()],
            ScrollView(VStack(Parts.Gap,
                Parts.Header("Power and assurance", "How likely is this study to find a gain, and how many people does it need?",
                    isCurrent && page is { Tiles.IsEmpty: false } ? () => (StudyReport.ToMarkdown(page), StudyReport.ToHtml(page)) : null,
                    isComplete ? () => setIsCodeOpen(true) : null),
                Parts.Split(isWide, [GridSize.Px(Parts.InputsWidth), GridSize.Star()], form, results)).Padding(Parts.PagePadding)),
            Component<CodeDialog, CodeDialogProps>(new(isCodeOpen && isComplete ? inputs.Kind.CreateCode(inputs) : null,
                () => setIsCodeOpen(false))));
    }

}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using StudyDesigner.Core;
using StudyDesigner.Core.Pages;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>The form. A field shows its problem below it, and the results say when one is still missing.</summary>
internal sealed class InputsPanel : Component<InputsPanelProps>
{
    private const int LargestSliderSize = 200;

    public override Element Render()
    {
        var inputs = Props.Inputs;
        var update = Props.Update;
        var problems = inputs.GetProblems().ToDictionary(problem => problem.Field, problem => problem.Message);
        return VStack(Parts.Gap, Truth(), Analysis(), inputs.Analysis == AnalysisKind.PValue ? Size() : Simulation());

        Element Truth() => Parts.Section("What is true",
            ComboBox([.. InputLabels.GetDesigns(inputs)], (int)inputs.Design, i => update(old => Choose(old, i)))
                .Header("Design").HAlign(Microsoft.UI.Xaml.HorizontalAlignment.Stretch),
            When(InputLabels.Regression(inputs) is not null, () => Parts.Note(InputLabels.Regression(inputs)!)),
            Pair(
                Number("Gain (points)", nameof(StudyInputs.Gain), inputs.Gain, static (old, value) => old with { Gain = value }),
                Number(InputLabels.Spread(inputs.Design), nameof(StudyInputs.StandardDeviation), inputs.StandardDeviation,
                    static (old, value) => old with { StandardDeviation = value })),
            CheckBox(inputs.GainIsUncertain, isOn => update(old => old with { GainIsUncertain = isOn }), "The gain is uncertain"),
            When(inputs.GainIsUncertain, () => Number("SD of plausible gains (points)", nameof(StudyInputs.GainStandardDeviation),
                inputs.GainStandardDeviation, static (old, value) => old with { GainStandardDeviation = value })),
            When(InputLabels.PlausibleGains(inputs) is not null, () => Parts.Note(InputLabels.PlausibleGains(inputs)!)));

        Element Analysis() => Parts.Section("How the study will be analyzed",
            RadioButtons(["p-value", "Posterior probability"], (int)inputs.Analysis,
                i => update(old => old with { Analysis = (AnalysisKind)i })).AutomationName("Analysis")
                .IsEnabled(inputs.Design != StudyDesign.Regression),
            inputs.Analysis == AnalysisKind.PValue
                ? VStack(12,
                    ComboBox(["Gains only (one-sided)", "Gains or losses (two-sided)"], (int)inputs.Claim,
                            i => update(old => old with { Claim = (StudyClaim)i }))
                        .Header("Claim").HAlign(Microsoft.UI.Xaml.HorizontalAlignment.Stretch),
                    Number("Significance level", nameof(StudyInputs.Level), inputs.Level,
                        static (old, value) => old with { Level = value }))
                : VStack(12,
                    Pair(
                        Number("Prior mean", nameof(StudyInputs.PriorMean), inputs.PriorMean,
                            static (old, value) => old with { PriorMean = value }),
                        Number("Prior SD", nameof(StudyInputs.PriorStandardDeviation), inputs.PriorStandardDeviation,
                            static (old, value) => old with { PriorStandardDeviation = value })),
                    Number("Claim a gain if its probability is above", nameof(StudyInputs.ClaimAbove), inputs.ClaimAbove,
                        static (old, value) => old with { ClaimAbove = value }),
                    Number("A narrow interval is at most (points)", nameof(StudyInputs.NarrowWidth), inputs.NarrowWidth,
                        static (old, value) => old with { NarrowWidth = value })));

        Element Size() => Parts.Section("Size and target",
            Parts.SideBySide(12, [GridSize.Star(), GridSize.Px(96)],
                Slider(double.IsNaN(inputs.Size) ? 2 : double.Clamp(inputs.Size, 2, LargestSliderSize), 2, LargestSliderSize,
                        size => update(old => old with { Size = size }))
                    .Header(InputLabels.Size(inputs.Design)),
                NumberBox(inputs.Size, size => update(old => old with { Size = size })).NumberFormatter(Parts.WholeNumber)
                    .AutomationName(InputLabels.Size(inputs.Design))
                    .VAlign(Microsoft.UI.Xaml.VerticalAlignment.Bottom)),
            Problem(nameof(StudyInputs.Size)),
            TargetPercent());

        Element Simulation() => Parts.Section("Sizes and simulation",
            WithProblem(nameof(StudyInputs.Sizes),
                TextBox(inputs.Sizes, text => update(old => old with { Sizes = text }))
                    .Header(InputLabels.Size(inputs.Design) + ", separated by commas")),
            Pair(
                Number("Studies per size", nameof(StudyInputs.Studies), inputs.Studies,
                    static (old, value) => old with { Studies = value }),
                Number("Seed", nameof(StudyInputs.Seed), inputs.Seed, static (old, value) => old with { Seed = value })),
            TargetPercent());

        Element TargetPercent() => Number("Target chance of success (%)", nameof(StudyInputs.TargetPercent), inputs.TargetPercent,
            static (old, value) => old with { TargetPercent = value });

        Element Number(string label, string field, double value, Func<StudyInputs, double, StudyInputs> change) =>
            WithProblem(field, NumberBox(value, entered => update(old => change(old, entered)), label).NumberFormatter(Parts.WholeNumber));

        Element WithProblem(string field, Element control) => VStack(4, control, Problem(field));

        // An empty gain is where everybody starts. The results ask for it, and a red text would look like a mistake.
        Element Problem(string field) =>
            problems.TryGetValue(field, out var message) && !(field == nameof(StudyInputs.Gain) && double.IsNaN(inputs.Gain))
                ? Parts.Note(message).Foreground(Theme.SystemCritical).LiveRegion()
                : Empty();
    }

    // The app can only plan a p-value for a regression.
    private static StudyInputs Choose(StudyInputs old, int design) => (StudyDesign)design == StudyDesign.Regression
        ? old with { Design = StudyDesign.Regression, Analysis = AnalysisKind.PValue }
        : old with { Design = (StudyDesign)design };

    private static GridElement Pair(Element first, Element second) =>
        Parts.SideBySide(12, [GridSize.Star(), GridSize.Star()], first, second);
}

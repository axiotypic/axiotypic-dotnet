// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using StudyDesigner.Core.Causal;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI.Causal;

/// <summary>The form: the question, the variables to adjust for, and the size of the study.</summary>
internal sealed class CausalInputsPanel : Component<CausalInputsPanelProps>
{
    public override Element Render()
    {
        var (inputs, page, edit) = (Props.Inputs, Props.Page, Props.Edit);
        var problems = inputs.GetProblems().ToDictionary(problem => problem.Field, problem => problem.Message);
        var variables = inputs.Graph.Variables;
        return VStack(Parts.Gap, Question(), Adjustment(), Size());

        Element Question() => Parts.Section("Question",
            Choice("What is the effect of", nameof(CausalInputs.Cause), inputs.Cause, static (old, id) => old.WithCause(id)),
            Choice("on", nameof(CausalInputs.Outcome), inputs.Outcome, static (old, id) => old.WithOutcome(id)));

        Element Adjustment() => Parts.Section("Adjust for",
        [
            Parts.Note("The analysis compares people who are alike in these."),
            .. CausalPage.GetCandidates(inputs, page?.Analysis).Select(row => VStack(0,
                CheckBox(row.IsAdjusted, isOn => edit(old => old.WithAdjusted(row.Variable.Id, isOn)), row.Variable.Name)
                    .IsEnabled(row.Variable.IsMeasured).HelpText(row.Caption),
                Parts.Note(row.Caption).Margin(28, 0, 0, 0)).WithKey($"{row.Variable.Id}")),
            Button("Use the best choice", () => edit(old => page?.UseBest is { } best && page.Inputs == old ? best.Inputs : old))
                .IsEnabled(page?.UseBest is not null),
            When(page is { Regression.Length: > 0 }, () => VStack(4,
                Parts.Note("The regression that this gives"),
                TextBlock(page!.Regression).TextWrapping().IsTextSelectionEnabled())),
        ]);

        Element Size() => Parts.Section("Size and target",
            Number("People in the study", "in total", nameof(CausalInputs.People), inputs.People, 10,
                static (old, value) => old with { People = value }),
            Number("Target power", "%", nameof(CausalInputs.TargetPercent), inputs.TargetPercent, 5,
                static (old, value) => old with { TargetPercent = value }),
            Parts.Note("A one-sided test in the direction of the effect, at level 0.025."));

        Element Choice(string label, string field, int? selected, Func<CausalInputs, int, CausalInputs> change)
        {
            // The study can only ask about what it measures. A variable that is no longer measured stays until somebody chooses.
            var choices = variables.Where(variable => variable.IsMeasured || variable.Id == selected).ToList();
            return VStack(4,
                ComboBox([.. choices.Select(variable => variable.Name)], choices.FindIndex(variable => variable.Id == selected),
                        i =>
                        {
                            if (i >= 0 && choices[i].Id != selected)
                            {
                                edit(old => change(old, choices[i].Id));
                            }
                        })
                    .Header(label).PlaceholderText("Choose a variable").HAlign(HorizontalAlignment.Stretch),
                Problem(field));
        }

        Element Number(string label, string unit, string field, double value, double step,
            Func<CausalInputs, double, CausalInputs> change) => VStack(4,
                TextBlock(label),
                HStack(8,
                    (NumberBox(value, entered => edit(old => change(old, entered), field)) with { SmallChange = step })
                        .NumberFormatter(Parts.WholeNumber).SpinButtons(Microsoft.UI.Xaml.Controls.NumberBoxSpinButtonPlacementMode.Compact)
                        .AutomationName($"{label} ({unit})").Width(110),
                    TextBlock(unit).Foreground(Theme.SecondaryText).VAlign(VerticalAlignment.Center)),
                Problem(field));

        Element Problem(string field) => problems.TryGetValue(field, out var message)
            ? Parts.Note(message).Foreground(Theme.SystemCritical).LiveRegion()
            : Empty();
    }
}

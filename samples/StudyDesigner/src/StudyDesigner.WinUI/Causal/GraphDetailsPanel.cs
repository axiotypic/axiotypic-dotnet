// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using StudyDesigner.Core.Causal;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI.Causal;

/// <summary>Shows and changes the variable, the arrow or the new arrow that is selected.</summary>
internal sealed class GraphDetailsPanel : Component<GraphDetailsPanelProps>
{
    public override Element Render()
    {
        var (graph, selection, select, edit) = (Props.Graph, Props.Selection, Props.Select, Props.Edit);
        var (refused, setRefused) = UseState<GraphArrow?>(null);
        return selection.Part switch
        {
            GraphPart.Variable => Variable(graph[selection.From!.Value]),
            GraphPart.Arrow => Arrow(graph.Find(selection.From!.Value, selection.To!.Value)!),
            GraphPart.NewArrow => NewArrow(),
            _ => VStack(12, Parts.Note("Select a variable or an arrow to change it.")).WithKey("nothing"),
        };

        Element Variable(GraphVariable variable) => VStack(12,
            BodyStrong("Variable"),
            Component<NameBox, NameBoxProps>(new(graph, variable,
                name => edit(old => old.WithGraph(old.Graph.Rename(variable.Id, name)), $"name {variable.Id}"), Props.Finish,
                () => Props.Cancel($"name {variable.Id}"))),
            CheckBox(variable.IsMeasured, isOn => edit(old => old.WithGraph(old.Graph.SetMeasured(variable.Id, isOn))), "We can measure it"),
            When(!variable.IsMeasured, () => Parts.Note("It can still cause bias, but you cannot adjust for it.")),
            Listed("Affected by", GraphDetails.GetCauses(graph, variable.Id)),
            Listed("Affects", GraphDetails.GetEffects(graph, variable.Id)),
            Button("Delete", () => Remove(old => old.Remove(variable.Id)))).WithKey($"variable {variable.Id}");

        Element Arrow(GraphArrow arrow) => VStack(12,
        [
            BodyStrong("Arrow"),
            TextBlock(GraphDetails.GetTitle(graph, arrow.From, arrow.To)).TextWrapping(),
            VStack(4,
                TextBlock("Effect"),
                HStack(8,
                    (NumberBox(arrow.Effect, SetEffect) with { SmallChange = 0.05 })
                        .Range(-CausalGraph.LargestEffect, CausalGraph.LargestEffect).NumberFormatter(Parts.TwoDecimals)
                        .SpinButtons(Microsoft.UI.Xaml.Controls.NumberBoxSpinButtonPlacementMode.Compact)
                        .AutomationName("Effect in SD").Width(160),
                    TextBlock("SD").Foreground(Theme.SecondaryText).VAlign(VerticalAlignment.Center))),
            .. GraphDetails.Describe(graph, arrow).Select(sentence => Parts.Note(sentence)),

            // Another edit can take the loop away, so this asks the graph that is on the page.
            refused == arrow && graph.GetReconnectProblem(arrow, arrow.To, arrow.From) is { } problem ? Problem(problem) : Empty(),
            HStack(8,
                Button("Reverse", () => Reverse(arrow)),
                Button("Delete", () => Remove(old => old.Remove(arrow.From, arrow.To)))),
        ]).WithKey($"arrow {int.Min(arrow.From, arrow.To)} {int.Max(arrow.From, arrow.To)}"); // Reverse keeps the keyboard.

        Element NewArrow()
        {
            var problem = selection is { From: { } from, To: { } to } ? graph.GetArrowProblem(from, to) : null;
            return VStack(12,
                BodyStrong("New arrow"),
                Choice("From", selection.From, id => select(GraphSelection.NewArrow(id, selection.To))),
                Choice("To", selection.To, id => select(GraphSelection.NewArrow(selection.From, id))),
                problem is null ? Empty() : Problem(problem),
                HStack(8,
                    Button("Add arrow", Add).AccentButton()
                        .IsEnabled(selection is { From: not null, To: not null } && problem is null),
                    Button("Cancel", Cancel)))
                .WithKey("new arrow");
        }

        Element Choice(string label, int? selected, Action<int> choose) =>
            ComboBox([.. graph.Variables.Select(variable => variable.Name)],
                    selected is { } id ? graph.Variables.IndexOf(graph[id]) : -1,
                    i =>
                    {
                        if (i >= 0 && graph.Variables[i].Id != selected)
                        {
                            choose(graph.Variables[i].Id);
                        }
                    })
                .Header(label).PlaceholderText("Choose a variable").HAlign(HorizontalAlignment.Stretch);

        void Remove(Func<CausalGraph, CausalGraph> remove)
        {
            Props.Leave();
            edit(old => old.WithGraph(remove(old.Graph)));
        }

        void Cancel()
        {
            Props.Leave();
            select(selection.From is { } id ? GraphSelection.Variable(id) : GraphSelection.None);
        }

        void Add()
        {
            Props.Leave();
            var (from, to) = (selection.From!.Value, selection.To!.Value);
            edit(old => old.WithGraph(old.Graph.Add(from, to, GraphGesture.NewEffect)));
            select(GraphSelection.Arrow(from, to));
        }

        void SetEffect(double effect)
        {
            // An empty box is NaN. The arrow keeps its effect until there is a number.
            if (double.Abs(effect) <= CausalGraph.LargestEffect)
            {
                edit(old => old.WithGraph(old.Graph.SetEffect(selection.From!.Value, selection.To!.Value, effect)),
                    $"effect {selection.From} {selection.To}");
            }
        }

        void Reverse(GraphArrow arrow)
        {
            if (graph.GetReconnectProblem(arrow, arrow.To, arrow.From) is not null)
            {
                setRefused(arrow);
                return;
            }

            edit(old => old.WithGraph(old.Graph.Reconnect(arrow, arrow.To, arrow.From)));
            select(GraphSelection.Arrow(arrow.To, arrow.From));
        }
    }

    private static StackElement Problem(ArrowProblem problem) => VStack(8,
        BodyStrong(problem.Title).TextWrapping().Foreground(Theme.SystemCritical).LiveRegion(),
        Parts.Note(problem.Message),
        When(problem.Advice.Length > 0, () => Parts.Note(problem.Advice)));

    private static StackElement Listed(string heading, ImmutableArray<ListedEffect> effects) => VStack(4,
        [
            TextBlock(heading),
            When(effects.IsEmpty, () => Parts.Note("Nothing in this graph")),
            .. effects.Select(effect => Parts.SideBySide(8, [GridSize.Star(), GridSize.Auto],
                Parts.Note(effect.Name), Parts.Note(effect.Effect)).WithKey(effect.Name)),
        ]);
}

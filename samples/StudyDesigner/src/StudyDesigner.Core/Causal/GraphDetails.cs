// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using static StudyDesigner.Core.Causal.GraphText;

namespace StudyDesigner.Core.Causal;

/// <summary>What the page says about the arrow or the variable that a person selected.</summary>
public static class GraphDetails
{
    /// <summary>The name of an arrow: "From tutoring to score".</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="from">The cause.</param>
    /// <param name="to">What it affects.</param>
    public static string GetTitle(CausalGraph graph, int from, int to)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return $"From {InSentence(graph[from].Name)} to {InSentence(graph[to].Name)}";
    }

    /// <summary>What the effect of an arrow means, and how much more of an effect takes another way.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="arrow">An arrow of the graph.</param>
    public static ImmutableArray<string> Describe(CausalGraph graph, GraphArrow arrow)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(arrow);
        var (from, to) = (InSentence(graph[arrow.From].Name), InSentence(graph[arrow.To].Name));
        var between = graph.GetBetween(arrow.From, arrow.To).Select(variable => InSentence(variable.Name)).ToList();
        var change = double.Round(arrow.Effect, 2);
        var direct = change == 0
            ? $"One SD more {from} does not change {to}"
            : $"One SD more {from} {(change > 0 ? "raises" : "lowers")} {to} by {Effect(double.Abs(change))} SD";
        if (between.Count == 0)
        {
            return [direct + "."];
        }

        // The page shows two decimals, and the three numbers should add up.
        var whole = double.Round(graph.GetEffect(arrow.From, arrow.To), 2);
        var others = whole - change;
        var isMany = between.Count > 2;
        return
        [
            $"{direct} if {(isMany ? "everything between them" : List(between))} {(between.Count == 2 ? "stay" : "stays")} the same.",
            $"Through {(isMany ? "other variables" : List(between))} it {(others < 0 ? "takes away" : "adds")} " +
                $"{(others < 0 ? "" : "another ")}{Effect(double.Abs(others))}. The whole effect is {Effect(whole)}.",
        ];
    }

    /// <summary>What affects a variable.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="id">The variable.</param>
    public static ImmutableArray<ListedEffect> GetCauses(CausalGraph graph, int id)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return [.. graph.Arrows.Where(arrow => arrow.To == id).Select(arrow => new ListedEffect(graph[arrow.From].Name, Effect(arrow.Effect)))];
    }

    /// <summary>What a variable affects.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="id">The variable.</param>
    public static ImmutableArray<ListedEffect> GetEffects(CausalGraph graph, int id)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return [.. graph.Arrows.Where(arrow => arrow.From == id).Select(arrow => new ListedEffect(graph[arrow.To].Name, Effect(arrow.Effect)))];
    }
}

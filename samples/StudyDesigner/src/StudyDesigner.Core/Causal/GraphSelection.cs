// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>The part of the graph whose details the page shows.</summary>
/// <param name="Part">The kind of part.</param>
/// <param name="From">The variable, or the cause of the arrow.</param>
/// <param name="To">The variable that the arrow affects.</param>
public sealed record GraphSelection(GraphPart Part, int? From = null, int? To = null)
{
    /// <summary>Nothing is selected.</summary>
    public static GraphSelection None { get; } = new(GraphPart.None);

    /// <summary>Selects a variable.</summary>
    /// <param name="id">The variable.</param>
    public static GraphSelection Variable(int id) => new(GraphPart.Variable, id);

    /// <summary>Selects an arrow.</summary>
    /// <param name="from">The cause.</param>
    /// <param name="to">What it affects.</param>
    public static GraphSelection Arrow(int from, int to) => new(GraphPart.Arrow, from, to);

    /// <summary>Selects an arrow that a person is about to add.</summary>
    /// <param name="from">The cause, or null until somebody chooses it.</param>
    /// <param name="to">What it affects, or null until somebody chooses it.</param>
    public static GraphSelection NewArrow(int? from, int? to) => new(GraphPart.NewArrow, from, to);

    /// <summary>What is left of the selection in a graph that may have changed.</summary>
    /// <param name="graph">The graph.</param>
    public GraphSelection In(CausalGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return Part switch
        {
            GraphPart.Variable when graph.Find(From!.Value) is null => None,
            GraphPart.Arrow when graph.Find(From!.Value, To!.Value) is null => None,
            GraphPart.NewArrow => NewArrow(Keep(From), Keep(To)),
            _ => this,
        };

        int? Keep(int? id) => id is { } known && graph.Find(known) is not null ? id : null;
    }
}

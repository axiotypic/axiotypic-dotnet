// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Plot;

/// <summary>Draws the assumptions of a causal model.</summary>
public static class CausalPlot
{
    /// <summary>Starts a layered diagram with each variable labeled by its ID. Call <see cref="DagDiagram.Layout"/> to draw it.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="graph"/> is null.</exception>
    public static DagDiagram Diagram(Dag graph) => new(DagLayout.Layered(graph));
}

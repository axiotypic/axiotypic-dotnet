// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography;

namespace Axiotypic.Causal.Plot;

/// <summary>Draws the assumptions and estimates of a causal model.</summary>
public static class CausalPlot
{
    /// <summary>
    /// Starts a layered diagram with each variable labeled by its ID. Call <see cref="DagDiagram.Layout(TextStyle)"/> to draw it.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="graph"/> is null.</exception>
    public static DagDiagram Diagram(Dag graph) => new(DagLayout.Layered(graph));

    /// <summary>Plots one or more estimates of the same comparison in the order supplied.</summary>
    /// <param name="estimates">
    /// Each summary gives the control mean, treated mean and treated minus control difference, in that order.
    /// All summaries must use probabilities or all must use outcome means in the same units. Only the difference
    /// can carry an interval. The plot copies the lists and keeps the immutable rows.
    /// </param>
    /// <exception cref="ArgumentNullException">The array of estimates is null.</exception>
    /// <exception cref="ArgumentException">
    /// A summary is missing or incomplete, or the measures, interventions, their order or the target differ.
    /// </exception>
    public static EffectPlot Effects(params IReadOnlyList<EffectRow>[] estimates)
    {
        ArgumentNullException.ThrowIfNull(estimates);
        return new(estimates);
    }
}

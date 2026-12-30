// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

// Retain only the measurement information, not the expressions or the compiled graph.
internal sealed record SimulationRows(int[]? Trials, Offset? Offset, bool UsesNewGroups, bool Observed, LikelihoodKind Kind)
{
    /// <summary>Gets the labels for answer positions or columns of counts, or null if the response has no labels.</summary>
    internal string[]? Answers { get; init; }
}

public sealed partial class VariableDraws
{
    internal SimulationRows? Simulation { get; init; }

    // A probability and an expected count can have exactly the same dimensions and labels.
    // Store row totals here for expected and simulated category counts. Other outputs leave this null.
    internal int[]? CategoryTrials { get; init; }
}

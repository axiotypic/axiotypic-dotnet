// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

// Retain only the measurement information, not the expressions or the compiled graph.
internal sealed record SimulationRows(int[]? Trials, Offset? Offset, bool UsesNewGroups, bool Observed, LikelihoodKind Kind)
{
    /// <summary>Gets the labels of ordered answers, whose draws are positions in this list, or null for other responses.</summary>
    internal string[]? Answers { get; init; }
}

public sealed partial class VariableDraws
{
    internal SimulationRows? Simulation { get; init; }
}

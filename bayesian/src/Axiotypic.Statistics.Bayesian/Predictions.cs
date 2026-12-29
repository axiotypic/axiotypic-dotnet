// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Conditional means or replicated observations in their source's joint draw order.</summary>
public sealed class Predictions : DrawSet
{
    internal Predictions(ParameterDraws source, ulong? seed, VariableDraws[] variables)
        : base(variables, source.Importance, source.Order) => (Source, Seed) = (source, seed);

    /// <summary>Gets the parameter draws used for this prediction.</summary>
    public ParameterDraws Source { get; }
    /// <summary>Gets the seed for group or observation simulation, or null for deterministic predictions.</summary>
    public ulong? Seed { get; }
}

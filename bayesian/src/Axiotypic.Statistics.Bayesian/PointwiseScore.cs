// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One held-out unit's expected log predictive density and effective parameter count.</summary>
public readonly record struct PointwiseScore(int Unit, double Elpd, double EffectiveParameters,
    double? ParetoK, bool HasWarning)
{
    /// <summary>Whether the caller supplied the held-out log predictive density from a refit.</summary>
    public bool IsExactRefit { get; internal init; }
}

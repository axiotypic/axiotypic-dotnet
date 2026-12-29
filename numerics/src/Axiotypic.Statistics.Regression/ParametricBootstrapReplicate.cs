// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>One simulated comparison, indexed in generation order. A null status means no fit was returned.</summary>
/// <param name="ReducedStatus">Outcome of fitting the model that generated the response.</param>
/// <param name="FullStatus">Outcome of fitting the larger model to that same response.</param>
/// <param name="Statistic">F or likelihood-ratio statistic. Check <see cref="Succeeded"/> before using it.</param>
public readonly record struct ParametricBootstrapReplicate(FitStatus? ReducedStatus, FitStatus? FullStatus, double Statistic)
{
    /// <summary>Whether both fits and the comparison produced a finite statistic.</summary>
    public bool Succeeded => ReducedStatus == FitStatus.Success && FullStatus == FitStatus.Success
        && double.IsFinite(Statistic);
}

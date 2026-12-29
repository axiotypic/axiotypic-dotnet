// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>One simulated comparison, indexed in generation order. A null status means no fit was returned.</summary>
public readonly record struct ParametricBootstrapReplicate(FitStatus? ReducedStatus, FitStatus? FullStatus, double Statistic)
{
    /// <summary>Whether both fits and the comparison produced a finite statistic.</summary>
    public bool Succeeded => ReducedStatus == FitStatus.Success && FullStatus == FitStatus.Success
        && double.IsFinite(Statistic);
}

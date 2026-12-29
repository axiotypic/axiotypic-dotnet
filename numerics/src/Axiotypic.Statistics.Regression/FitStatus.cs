// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The outcome of a recorded fit or a bootstrap refit.</summary>
public enum FitStatus
{
    /// <summary>All coefficients have unique estimates. Residual degrees of freedom may be zero.</summary>
    Success,
    /// <summary>The specification has missing inputs.</summary>
    MissingData,
    /// <summary>The design has more columns than observations or failed the numerical rank check.</summary>
    RankDeficient,
    /// <summary>A separating direction precludes a finite maximum, including a Poisson rate driven to zero.</summary>
    Separated,
    /// <summary>The iteration limit or numerical precision prevented a reliable fit.</summary>
    NotConverged,
}

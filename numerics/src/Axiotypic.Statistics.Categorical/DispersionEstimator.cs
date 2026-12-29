// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>A way to estimate the dispersion of a table from the fit of a large model.</summary>
/// <remarks>
/// The dispersion is the variance of the counts as a multiple of the variance that the sampling plan gives them. It is one if
/// the plan is right.
/// </remarks>
public enum DispersionEstimator
{
    /// <summary>The sum of the squared Pearson residuals, divided by the residual degrees of freedom.</summary>
    Pearson,

    /// <summary>The deviance, divided by the residual degrees of freedom.</summary>
    Deviance
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Covariance structure among the coefficients within a group.</summary>
/// <remarks>
/// For a line with varying intercept and slope, the intercept is the level at zero on the
/// encoded predictor scale. With positive covariance, groups with higher intercepts tend
/// to have larger slopes. A diagonal covariance sets the covariance between them to zero.
/// </remarks>
public enum Covariance
{
    /// <summary>Allow all pairwise correlations.</summary>
    Unstructured,
    /// <summary>Separate scales with zero correlations.</summary>
    Diagonal,
}

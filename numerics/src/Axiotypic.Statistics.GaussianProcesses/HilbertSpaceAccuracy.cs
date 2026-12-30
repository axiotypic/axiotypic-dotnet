// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.GaussianProcesses;

/// <summary>Chooses how closely the covariance of a <see cref="HilbertSpaceBasis"/> must follow the exact kernel.</summary>
/// <remarks>
/// Let r be the distance from the center to the farthest input, L the half-width and ℓ the length scale. Each limit holds
/// in exact arithmetic, for every pair of inputs and every length scale that meets both of its conditions.
/// </remarks>
public enum HilbertSpaceAccuracy
{
    /// <summary>An error of at most 0.5% of the variance.</summary>
    /// <remarks>This needs L ≥ r + 2ℓ and at least 2L / ℓ waves.</remarks>
    Standard,

    /// <summary>An error of at most 10⁻⁷ of the variance, with at least twice as many waves.</summary>
    /// <remarks>This needs L ≥ r + 3ℓ and at least 4L / ℓ waves.</remarks>
    Strict,
}

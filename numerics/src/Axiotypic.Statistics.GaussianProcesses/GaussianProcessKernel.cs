// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.GaussianProcesses;

/// <summary>Chooses how covariance falls with distance in <see cref="StationaryCovariance"/>.</summary>
/// <remarks>
/// Each formula uses the variance v and the distance r = |x − y| / ℓ, measured in units of the length scale ℓ.
/// All of them give v at equal inputs. The choice affects how smoothly a random curve can change direction.
/// </remarks>
public enum GaussianProcessKernel
{
    /// <summary>Squared exponential (radial basis function). Gives the smoothest curves of the four.</summary>
    /// <remarks>The covariance is v exp(−r² / 2).</remarks>
    SquaredExponential,

    /// <summary>Matérn with smoothness 3/2. Allows more abrupt changes in slope than <see cref="Matern52"/>.</summary>
    /// <remarks>The covariance is v (1 + t) exp(−t), where t = √3 × r.</remarks>
    Matern32,

    /// <summary>Matérn with smoothness 5/2. Gives curves between the squared exponential and <see cref="Matern32"/>.</summary>
    /// <remarks>The covariance is v (1 + t + t² / 3) exp(−t), where t = √5 × r.</remarks>
    Matern52,

    /// <summary>Exponential, which is Matérn with smoothness 1/2. Its curves have no slope at any point.</summary>
    /// <remarks>The covariance is v exp(−r).</remarks>
    Exponential,
}

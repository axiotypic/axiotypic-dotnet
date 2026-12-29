// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.GaussianProcesses;

/// <summary>Stationary covariance functions for a real-valued input.</summary>
public enum GaussianProcessKernel
{
    /// <summary>Squared exponential (radial basis function).</summary>
    SquaredExponential,
    /// <summary>Matérn with smoothness 3/2.</summary>
    Matern32,
    /// <summary>Matérn with smoothness 5/2.</summary>
    Matern52,
}

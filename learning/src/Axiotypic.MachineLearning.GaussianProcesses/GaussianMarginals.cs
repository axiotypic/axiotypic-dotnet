// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Univariate predictive distributions in query order.</summary>
public sealed class GaussianMarginals
{
    private readonly double[] _mean;
    private readonly double[] _variance;

    internal GaussianMarginals(double[] mean, double[] variance, int clampedVarianceCount)
    {
        _mean = mean;
        _variance = variance;
        ClampedVarianceCount = clampedVarianceCount;
    }

    /// <summary>Posterior mean at each query row.</summary>
    public ReadOnlySpan<double> Mean => _mean;

    /// <summary>Marginal variance at each row, including noise only for observation predictions.</summary>
    public ReadOnlySpan<double> Variance => _variance;

    /// <summary>Number of latent variances rounded up to zero after a small negative round-off error.</summary>
    public int ClampedVarianceCount { get; }
}

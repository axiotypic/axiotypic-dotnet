// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics.Conditioning;

/// <summary>
/// The mean and covariance of a Gaussian vector after an observation, or the reason why there are none.
/// </summary>
/// <inheritdoc cref="GaussianCovarianceResult" path="/remarks"/>
public sealed class GaussianConditioningResult : GaussianCovarianceResult
{
    private readonly double[] _mean;
    private readonly double[] _residual;
    private readonly double _logDensity;

    internal GaussianConditioningResult(GaussianConditioningStatus failure) : base(failure, default)
    {
        _mean = [];
        _residual = [];
    }

    internal GaussianConditioningResult(double[] residual, double[] mean, NumericMatrix<double> covariance,
        double logDensity) : base(GaussianConditioningStatus.Success, covariance)
    {
        _residual = residual;
        _mean = mean;
        _logDensity = logDensity;
    }

    /// <summary>The mean of the vector after the observation, in the units of the mean before it.</summary>
    /// <exception cref="InvalidOperationException">The calculation did not succeed.</exception>
    public ReadOnlySpan<double> Mean
    {
        get
        {
            EnsureSucceeded();
            return _mean;
        }
    }

    /// <summary>
    /// The observation minus the mean predicted for it, in the units of the observation. The predicted mean is
    /// Hm + b for a linear observation, or the observation mean that was supplied.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calculation did not succeed.</exception>
    public ReadOnlySpan<double> Residual
    {
        get
        {
            EnsureSucceeded();
            return _residual;
        }
    }

    /// <summary>
    /// The natural log of the density of the observation before it was seen, including the constant term.
    /// </summary>
    /// <remarks>
    /// This is a density per unit of the observation. If every entry of an observation of length d is multiplied by c,
    /// with its predicted mean and covariances to match, the log density falls by d log |c|.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The calculation did not succeed.</exception>
    public double LogDensity
    {
        get
        {
            EnsureSucceeded();
            return _logDensity;
        }
    }
}

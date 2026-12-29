// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Gaussian process regression for one real-valued response.</summary>
public static class GaussianProcessRegressors
{
    /// <summary>
    /// Configures exact conditioning with zero prior mean, a fixed kernel and independent Gaussian
    /// observation noise. The same finite nonnegative noise variance applies to every observation.
    /// No numerical jitter is added. Fitting rejects positive noise that cannot be resolved
    /// at the scale of a training diagonal in double precision.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The noise variance is negative or not finite.</exception>
    public static ExactGaussianProcessRegressor Exact(Kernel kernel, double noiseVariance)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        if (!double.IsFinite(noiseVariance) || noiseVariance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(noiseVariance),
                "Observation noise variance must be finite and nonnegative.");
        }

        return new ExactGaussianProcessRegressor(kernel, noiseVariance);
    }

    /// <summary>
    /// Estimates array storage in bytes for an exact fit, excluding inputs, object headers and
    /// arithmetic temporaries. Includes the training covariance, Cholesky factor, feature copy,
    /// ordered targets, weights, optional weight exponents and pivot permutation. A likelihood
    /// retry needs temporary storage for three additional doubles per observation. Also excludes the
    /// training covariances that a model keeps after a refined prediction.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A count is not positive.</exception>
    /// <exception cref="OverflowException">A matrix for these counts is too large for an array.</exception>
    public static long EstimateExactFitBytes(int observationCount, int featureCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(observationCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(featureCount);
        var square = (long)observationCount * observationCount;
        var data = (long)observationCount * featureCount;
        if (square > Array.MaxLength || data > Array.MaxLength)
        {
            throw new OverflowException("A dense training matrix exceeds the maximum array length.");
        }

        return sizeof(double) * (2 * square + data + 2L * observationCount) + 2L * sizeof(int) * observationCount;
    }

    // Subnormal numbers are one double.Epsilon apart, so their relative precision
    // degrades as the covariance approaches zero.
    internal static double RelativeTolerance(int observations, double variance) =>
        double.IsSubnormal(variance)
            ? 32.0 * observations * (double.Epsilon / variance)
            : Math.ScaleB(32.0 * observations, -52);
}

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
    public static ExactGaussianProcessRegressor Exact(Kernel kernel, double noiseVariance) =>
        Configure(kernel, noiseVariance, trend: null);

    /// <summary>
    /// Configures exact conditioning on a linear trend plus a zero-mean process with a fixed kernel. The prior
    /// uncertainty in the trend's coefficients enters every variance and covariance. Observation noise and
    /// numerical limits are as in <see cref="Exact(Kernel, double)"/>.
    /// </summary>
    /// <param name="kernel">Covariance of the process around the trend. Leave out the covariance that the trend
    /// adds.</param>
    /// <param name="noiseVariance">Variance of the independent noise in each observation.</param>
    /// <param name="trend">Prior for the intercept and one slope per feature. A fit throws
    /// <see cref="ArgumentException"/> if the features have another number of columns.</param>
    /// <exception cref="ArgumentNullException">The kernel or the trend is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The noise variance is negative or not finite.</exception>
    public static ExactGaussianProcessRegressor Exact(Kernel kernel, double noiseVariance, LinearTrend trend)
    {
        ArgumentNullException.ThrowIfNull(trend);
        return Configure(kernel, noiseVariance, trend);
    }

    private static ExactGaussianProcessRegressor Configure(Kernel kernel, double noiseVariance, LinearTrend? trend)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        if (!double.IsFinite(noiseVariance) || noiseVariance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(noiseVariance),
                "Observation noise variance must be finite and nonnegative.");
        }

        return new ExactGaussianProcessRegressor(kernel, noiseVariance, trend);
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

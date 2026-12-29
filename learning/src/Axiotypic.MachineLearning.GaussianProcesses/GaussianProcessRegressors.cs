// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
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

    /// <summary>
    /// Configures a process whose overall variance is unknown, and averages over a list of kernels with prior masses, for
    /// example one kernel per length scale. The training data then weight the kernels.
    /// </summary>
    /// <param name="kernels">Covariance functions in units of the common variance scale. A kernel with variance 1 gives
    /// the process that variance scale as its own variance.</param>
    /// <param name="priorMasses">Relative prior probability of each kernel, above zero. The sum need not be one.</param>
    /// <param name="relativeNoiseVariance">Variance of the independent noise in each observation, in the same
    /// units.</param>
    /// <param name="scale">Prior for the common variance scale.</param>
    /// <param name="trend">Prior for a linear trend, or null for a prior mean of zero. Its covariance is in the same
    /// units, so its variances grow and shrink with the kernel's.</param>
    /// <exception cref="ArgumentNullException">The kernels, one of them or the scale is null.</exception>
    /// <exception cref="ArgumentException">There is no kernel, or not one mass per kernel.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A mass is not positive and finite, or the noise variance is negative or
    /// not finite.</exception>
    public static UnknownScaleGaussianProcessRegressor UnknownScale(IReadOnlyList<Kernel> kernels,
        ReadOnlySpan<double> priorMasses, double relativeNoiseVariance, VarianceScalePrior scale, LinearTrend? trend = null)
    {
        ArgumentNullException.ThrowIfNull(kernels);
        ArgumentNullException.ThrowIfNull(scale);
        CheckNoise(relativeNoiseVariance, nameof(relativeNoiseVariance));
        Kernel[] copy = [.. kernels];
        if (copy.Length == 0)
        {
            throw new ArgumentException("Supply at least one kernel.", nameof(kernels));
        }

        if (Array.Exists(copy, kernel => kernel is null))
        {
            throw new ArgumentNullException(nameof(kernels), "A kernel is null.");
        }

        if (priorMasses.Length != copy.Length)
        {
            throw new ArgumentException($"Supply one mass per kernel, {copy.Length} in all.", nameof(priorMasses));
        }

        // Divide by the largest mass first, because the sum could overflow. The exact sum does not depend on the order.
        var largest = 0.0;
        foreach (var mass in priorMasses)
        {
            if (!(mass > 0) || !double.IsFinite(mass))
            {
                throw new ArgumentOutOfRangeException(nameof(priorMasses), "Every mass must be positive and finite.");
            }

            largest = Math.Max(largest, mass);
        }

        var total = new ExactProductSum();
        var masses = new double[copy.Length];
        for (var i = 0; i < masses.Length; i++)
        {
            masses[i] = priorMasses[i] / largest;
            total.AddProduct(masses[i], 1);
        }

        for (var i = 0; i < masses.Length; i++)
        {
            masses[i] /= total.GetSum();
        }

        return new UnknownScaleGaussianProcessRegressor(copy, masses, relativeNoiseVariance, scale, trend);
    }

    private static ExactGaussianProcessRegressor Configure(Kernel kernel, double noiseVariance, LinearTrend? trend)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        CheckNoise(noiseVariance, nameof(noiseVariance));
        return new ExactGaussianProcessRegressor(kernel, noiseVariance, trend);
    }

    private static void CheckNoise(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(name, "Observation noise variance must be finite and nonnegative.");
        }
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

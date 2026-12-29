// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Creates a Gaussian process regressor for one numeric response per row of features.</summary>
/// <remarks>
/// A Gaussian process models an unknown function f. Its values at any finite set of inputs have a joint
/// normal distribution. The kernel gives the covariance between two function values, describing how they
/// vary together. Fitting uses the observed responses to update this distribution. The fitted model can
/// then predict both the function and the uncertainty about it at new inputs.
/// </remarks>
public static class GaussianProcessRegressors
{
    /// <summary>Configures exact Gaussian process regression with a fixed kernel and noise variance.</summary>
    /// <param name="kernel">The covariance function for the underlying function f, before observing data.
    /// Create one with <see cref="Kernels"/>. The regressor retains this immutable kernel.</param>
    /// <param name="noiseVariance">The finite, nonnegative variance of the measurement error in each response.
    /// For a noise standard deviation of 0.5, pass 0.25. Zero treats every measurement as exact.</param>
    /// <returns>A reusable regressor. Call <c>Fit</c> on it with training features and responses to obtain
    /// an <see cref="ExactGaussianProcessModel"/>.</returns>
    /// <remarks>
    /// <para>
    /// Each response is y = f(x) + ε. Before seeing data, the expected value of f(x) is zero at every input.
    /// Each error ε is normal with mean zero and variance <paramref name="noiseVariance"/>. The errors are
    /// independent of the function and of one another, even for repeated measurements at the same input.
    /// </para>
    /// <para>
    /// Exact regression uses the full covariance matrix of the training responses. Fitting keeps the supplied
    /// parameters fixed and adds no extra variance for numerical stability (jitter).
    /// See <see cref="ExactGaussianProcessRegressor"/> for the limits on noiseless and nearly noiseless fits.
    /// </para>
    /// </remarks>
    /// <example>
    /// At one input, the function has prior variance 2 and the measurement has noise variance 1.
    /// Observing 3 moves the mean two thirds of the way from 0 to 3. Another measurement has the same
    /// predicted mean but includes a fresh unit of noise variance.
    /// <code>
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.GaussianProcesses;
    /// using Axiotypic.Statistics.GaussianProcesses;
    ///
    /// var x = Tensor.Create(new double[] { 0 }, [1, 1]);
    /// var kernel = Kernels.SquaredExponential(variance: 2, lengthScale: 1);
    /// var model = GaussianProcessRegressors.Exact(kernel, noiseVariance: 1).Fit(x, [3.0]);
    /// var function = model.PredictLatent(x);
    /// var measurement = model.PredictObservations(x);
    /// // Both means are 2. The variances are 2/3 and 5/3, respectively.
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="kernel"/> is null.</exception>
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

    /// <summary>Estimates how many bytes the main arrays need during an exact fit.</summary>
    /// <param name="observationCount">The number n of training rows, at least one.</param>
    /// <param name="featureCount">The number p of feature columns per row, at least one.</param>
    /// <returns>16n² + 8np + 24n bytes. For example, three observations with two features need 264 bytes
    /// for these arrays.</returns>
    /// <remarks>
    /// <para>
    /// The two n × n matrices hold the training covariance and its Cholesky factor. Doubling the row count
    /// quadruples their storage. The estimate also counts the feature copy, responses, weights, optional
    /// weight exponents and row order.
    /// </para>
    /// <para>
    /// Actual memory use can be higher. The estimate excludes the caller's data, object headers,
    /// temporary calculations and the cache of high-precision covariances. For example, recomputing the
    /// likelihood with a scaled matrix needs three more doubles per row.
    /// </para>
    /// </remarks>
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

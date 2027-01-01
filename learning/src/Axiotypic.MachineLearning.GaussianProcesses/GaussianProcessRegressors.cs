// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Creates a Gaussian process regressor for one numeric response per row of features.</summary>
/// <remarks>
/// A Gaussian process models an unknown function f. Its values at any finite set of inputs have a joint
/// normal distribution. The kernel gives the covariance between two function values, describing how they
/// vary together. Fitting uses the observed responses to update this distribution. The fitted model can
/// then predict both the function and the uncertainty about it at new inputs.
/// <para>
/// Choose <see cref="Exact(Kernel, double)"/> when the kernel and noise variance are fixed.
/// Add a <see cref="LinearTrend"/> for a known or uncertain baseline. Use <see cref="EstimatedLengthScale"/>
/// to choose one length scale from the training data. Use <see cref="UnknownScale"/>
/// when the variances share an unknown multiplier. It also lets you average predictions over
/// a finite set of possible kernels.
/// </para>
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
    /// <code language="csharp">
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
    public static ExactGaussianProcessRegressor Exact(Kernel kernel, double noiseVariance) =>
        Configure(kernel, noiseVariance, trend: null);

    /// <summary>Configures exact Gaussian process regression around a linear trend with uncertain
    /// coefficients.</summary>
    /// <param name="kernel">The covariance function for what is left around the trend. Leave out the covariance
    /// that the trend adds.</param>
    /// <param name="noiseVariance">The finite, nonnegative variance of the measurement error in each response.</param>
    /// <param name="trend">The prior for the intercept and one slope per feature. A fit throws
    /// <see cref="ArgumentException"/> if the features have another number of columns.</param>
    /// <returns>A reusable regressor. Call <c>Fit</c> on it with training features and responses to obtain
    /// an <see cref="ExactGaussianProcessModel"/>.</returns>
    /// <remarks>
    /// The function is the trend plus an independent process with mean zero. A fixed coefficient
    /// shifts the prior mean. An uncertain coefficient also links predictions at different inputs.
    /// For example, an uncertain intercept adds the same random amount to every function value.
    /// The noise and the numerical limits are the same as in <see cref="Exact(Kernel, double)"/>.
    /// </remarks>
    /// <example>
    /// Start with a known baseline of 10. The prior variance around it is 2 and the noise
    /// variance is 1. A reading of 13 is 3 above the baseline. The fitted mean at that input
    /// is <c>10 + (2 / 3) × 3 = 12</c>.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.GaussianProcesses;
    /// using Axiotypic.Statistics.GaussianProcesses;
    ///
    /// var x = Tensor.Create&lt;double&gt;([0], [1, 1]);
    /// var trend = LinearTrend.Independent(means: [10, 0], variances: [0, 0]);
    /// var kernel = Kernels.Exponential(variance: 2, lengthScale: 1);
    /// var model = GaussianProcessRegressors.Exact(kernel, noiseVariance: 1, trend: trend).Fit(x, [13.0]);
    /// Console.WriteLine(model.Predict(x)[0]); // About 12
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The kernel or the trend is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The noise variance is negative or not finite.</exception>
    public static ExactGaussianProcessRegressor Exact(Kernel kernel, double noiseVariance, LinearTrend trend)
    {
        ArgumentNullException.ThrowIfNull(trend);
        return Configure(kernel, noiseVariance, trend);
    }

    /// <summary>Configures Gaussian process regression that chooses one length scale from the training data.</summary>
    /// <param name="initialKernel">A <see cref="Kernels.SquaredExponential"/>, <see cref="Kernels.Matern52"/>,
    /// <see cref="Kernels.Matern32"/> or <see cref="Kernels.Exponential"/> kernel with a positive variance. Its length
    /// scale is where the search starts. Its variance stays fixed.</param>
    /// <param name="noiseVariance">The finite, nonnegative variance of the measurement error in each response. It stays
    /// fixed.</param>
    /// <param name="trend">The prior for a linear trend, or null for a prior mean of zero. It stays fixed. A fit throws
    /// <see cref="ArgumentException"/> if the features have another number of columns than the trend.</param>
    /// <param name="options">The limits and the tolerance of the search, or null for the defaults of
    /// <see cref="LbfgsOptions"/>. The gradient tolerance applies to the derivative of the log marginal likelihood with
    /// respect to the natural logarithm of the length scale.</param>
    /// <returns>A reusable regressor. Call <c>Fit</c> on it with training features and responses to obtain an
    /// <see cref="ExactGaussianProcessModel"/> whose <see cref="ExactGaussianProcessModel.LengthScaleEstimate"/>
    /// reports on the search.</returns>
    /// <remarks>
    /// <para>
    /// A length scale says how far apart two inputs can be before their function values have little to do with each
    /// other. The fit looks for the length scale that gives the training responses the highest log marginal likelihood.
    /// The likelihood can have more than one peak, and the search climbs from where it starts. Start near the typical
    /// distance between rows, and compare fits from more than one start.
    /// </para>
    /// <para>
    /// The predictions treat the length scale that the search found as if you had known it. Their intervals leave out the
    /// uncertainty about it, which can be large with few rows. <see cref="UnknownScale"/> can average over a list
    /// of length scales instead.
    /// </para>
    /// </remarks>
    /// <example>
    /// The responses follow a sine wave, so rows close together have similar values. The search moves from a length scale
    /// of 1 to one that suits the wave.
    /// <code language="csharp">
    /// using System;
    /// using System.Linq;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.GaussianProcesses;
    /// using Axiotypic.Statistics.GaussianProcesses;
    ///
    /// double[] hours = [0, 1, 2, 3, 4, 5, 6, 7];
    /// var x = Tensor.Create(hours, [8, 1]);
    /// var y = hours.Select(Math.Sin).ToArray();
    /// var start = Kernels.SquaredExponential(variance: 1, lengthScale: 1);
    /// var model = GaussianProcessRegressors.EstimatedLengthScale(start, noiseVariance: 0.01).Fit(x, y);
    /// var estimate = model.LengthScaleEstimate!;
    /// Console.WriteLine(estimate.Converged); // True
    /// Console.WriteLine(estimate.LengthScale); // About 1.80
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="initialKernel"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="initialKernel"/> is another kind of kernel, a sum or product,
    /// or has zero variance.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The noise variance is negative or not finite, the gradient tolerance
    /// is negative or not finite, or a limit in <paramref name="options"/> is not positive.</exception>
    public static EstimatedLengthScaleGaussianProcessRegressor EstimatedLengthScale(Kernel initialKernel,
        double noiseVariance, LinearTrend? trend = null, LbfgsOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(initialKernel);
        CheckNoise(noiseVariance, nameof(noiseVariance));
        if (initialKernel is not DistanceKernel start)
        {
            throw new ArgumentException(
                "Supply one squared exponential, Matérn or exponential kernel with a positive variance.", nameof(initialKernel));
        }

        return new EstimatedLengthScaleGaussianProcessRegressor(start, noiseVariance, trend, Lbfgs.Check(options));
    }

    /// <summary>Configures Gaussian process regression that averages over an unknown overall variance and a list
    /// of kernels.</summary>
    /// <param name="kernels">One or more covariance functions evaluated at a common scale of one.
    /// The regressor copies the list and keeps the kernels in the supplied order.</param>
    /// <param name="priorMasses">One finite positive weight per kernel. For example, weights of 3 and 1
    /// assign probabilities of 0.75 and 0.25 before seeing the data.</param>
    /// <param name="relativeNoiseVariance">Finite, nonnegative noise variance at unit scale. If the
    /// common variance is v, each observation has noise variance v times this value.</param>
    /// <param name="scale">Prior for the common variance scale.</param>
    /// <param name="trend">Prior for a linear trend, or null for a prior mean of zero. Its covariance is in the same
    /// units, so its variances grow and shrink with the kernel's.</param>
    /// <returns>A reusable regressor. Call <c>Fit</c> on it with training features and responses to obtain
    /// an <see cref="UnknownScaleGaussianProcessModel"/>.</returns>
    /// <remarks>
    /// Supply one kernel to average over the variance with a fixed kernel shape. With several
    /// kernels, the fit updates their probabilities using the training responses. It averages
    /// predictions from the separate fits. Every kernel must fit the training data successfully.
    /// <para>
    /// The common multiplier preserves variance ratios. For example, with a kernel diagonal of 2
    /// and a relative noise variance of 0.1, the noise variance is 5% of the kernel variance.
    /// Any uncertainty about trend coefficients also scales with the multiplier.
    /// </para>
    /// </remarks>
    /// <example>
    /// Compare two length scales. A single measurement cannot distinguish these kernels because
    /// both have the same variance at the measured input. Their posterior probabilities are
    /// therefore still 0.75 and 0.25. At a new input the two predictions differ.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.GaussianProcesses;
    /// using Axiotypic.Statistics.GaussianProcesses;
    ///
    /// Kernel[] kernels = [Kernels.Exponential(1, 1), Kernels.Exponential(1, 2)];
    /// var prior = new VarianceScalePrior(degreesOfFreedom: 4, scale: 1);
    /// var plan = GaussianProcessRegressors.UnknownScale(kernels, [3, 1], relativeNoiseVariance: 1, scale: prior);
    /// var x = Tensor.Create&lt;double&gt;([0], [1, 1]);
    /// var model = plan.Fit(x, [2.0]);
    /// var query = Tensor.Create&lt;double&gt;([1], [1, 1]);
    /// Console.WriteLine(model.Candidates[0].PosteriorMass); // 0.75
    /// Console.WriteLine(model.Predict(query)[0]); // 0.75 exp(-1) + 0.25 exp(-0.5), about 0.428
    /// </code>
    /// </example>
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
    /// likelihood with a scaled matrix needs three more doubles per row. For 10,000 rows with
    /// two features, <c>EstimateExactFitBytes(10_000, 2)</c> gives 1,600,400,000 bytes, about
    /// 1.49 GiB. A successful estimate does not guarantee enough memory for the fit.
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

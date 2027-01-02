// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Predicts the mean and uncertainty of a function after fitting a Gaussian process.</summary>
/// <remarks>
/// <para>
/// Give each prediction method one row per query with the same features, order and units used for fitting.
/// Use <see cref="RegressionModel.Predict"/> for just the means, <see cref="PredictLatent(Tensor{double})"/>
/// for uncertainty about the function, or <see cref="PredictObservations(Tensor{double})"/> for uncertainty
/// about a new measurement. Use <see cref="PredictJointLatent(Tensor{double})"/> to compare function values
/// at different inputs. An empty matrix with the right number of columns gives an empty result.
/// </para>
/// <para>
/// For a query x, let b contain the values of the kernel k between x and the training rows. Let A be the
/// training covariance including noise and y the training responses. The predicted mean is the dot
/// product bᵀα, where Aα = y. In other words, multiply each covariance in b by the corresponding
/// coefficient in α and add the products. The weights applied directly to y at this query solve Aw = b.
/// The function variance is k(x,x) − bᵀw. The first term is the variance before seeing the data
/// (the prior). The second measures how much the observations reduce it. The remaining variance describes
/// uncertainty after seeing the data (the posterior). With fixed settings and training inputs,
/// changing the responses can change the mean but leaves this variance unchanged.
/// See algorithm 2.1 in <see href="https://gaussianprocess.org/gpml/chapters/RW2.pdf">chapter 2 of
/// Gaussian Processes for Machine Learning</see> by Rasmussen and Williams.
/// </para>
/// <para>
/// With a <see cref="Trend"/>, k and A also include the covariance from the uncertain coefficients, and y holds the
/// responses less the prior mean. The prediction then adds the prior mean at x.
/// </para>
/// <para>
/// The model reuses the training factorization. Asking for means alone usually avoids additional solves.
/// Nearly dependent rows, terms that nearly cancel or values near the limits of double precision can
/// require extra work. The model can cache high-precision training covariances for later calls within
/// a 64 MiB budget. Each prediction uses its own workspace, so several threads can predict at once.
/// </para>
/// <para>
/// The model retains the training features and responses for its lifetime. With a trend it stores
/// the responses after subtracting the prior mean. Treat the fitted model like the original data.
/// <see cref="FittedPipeline{TModel}.Save"/> throws <see cref="NotSupportedException"/> for a pipeline
/// containing this model. To recreate it, keep the training data and settings and fit again.
/// </para>
/// </remarks>
public sealed class ExactGaussianProcessModel : RegressionModel
{
    private const int QueryBlockSize = 64;
    private readonly TrainingSystem _system;
    private readonly ScaledLinearSolution _weights;
    private readonly double[] _targets;
    private readonly int _targetNormPower;
    private readonly double _refinementThreshold;
    private readonly double _varianceThreshold;
    private readonly double _minimumCrossMagnitude;
    private readonly double _meanThreshold;
    private readonly bool _forceMeanRefinement;
    private readonly bool _constant;
    private readonly (ExactProductSum Linear, ExactProductSum Constant)? _affine;

    // A noiseless fit with one independent equation per coefficient determines the affine function everywhere.
    // The positive definiteness check at fit time guarantees independence.
    private readonly bool _determined;

    // Bounds on ‖L⁻¹b‖ for a row of covariances b, and ‖L⁻¹y‖ for the responses y.
    private readonly double _projectionGain; // Per unit of the largest |bᵢ| / √Aᵢᵢ.
    private readonly double _crossGain; // Per unit of the largest |bᵢ|.
    private readonly double _lostProjection; // From range lost in b or the solve.
    private readonly double _targetNorm;

    // The variance of a query that the training data hardly inform, if the prior variance is the same everywhere.
    // It applies while ‖L⁻¹b‖ is below _negligibleProjection, which is zero if it never does.
    private readonly double _distantVariance;
    private readonly double _negligibleProjection;

    // Whether the prior variance itself rounds to a different double. A covariance above _visibleCovariance, in
    // units of 2^-512, reduces the variance by more than 2^-3200, which the exact calculation can detect.
    private readonly bool _roundsUp;
    private readonly double _visibleCovariance;

    // A row of covariances below the normal range is evaluated times 2^512. It then keeps every
    // covariance above 2^-1534, and one below MinimumCrossMagnitude leaves room for the solve.
    private const int DistantPower = CompensatedSum.ScaledPower;

    // The targets are the responses less the prior mean, in factor order.
    internal ExactGaussianProcessModel(Kernel kernel, LinearTrend? trend, int featureCount, TrainingSystem system,
        ScaledLinearSolution weights, LikelihoodTerms likelihood, GaussianProcessCondition condition, double[] targets)
        : base(featureCount)
    {
        Kernel = kernel;
        Trend = trend;
        _system = system;
        _weights = weights;
        _targets = targets;
        Likelihood = likelihood;
        var halfQuadratic = likelihood.HalfQuadratic;
        _targetNormPower = halfQuadratic == 0 ? -1074 : Math.ILogB(halfQuadratic) + 1;
        _refinementThreshold = condition.RefinementThreshold;
        _varianceThreshold = condition.VarianceThreshold;
        _minimumCrossMagnitude = condition.MinimumCrossMagnitude;
        _projectionGain = condition.ProjectionGain;
        _crossGain = condition.ProjectionGain / condition.SmallestScale;
        // A scaled covariance loses at most a few units of 2^-1074 × max(1, √Aᵢᵢ) for each kernel in a sum, and
        // each step of the solve loses at most one. Another 34 bits allow for more rows and kernels than fit in memory.
        _lostProjection = _crossGain * Math.ScaleB(Math.Max(1, condition.LargestScale), -1074 + 34);
        if (VectorKernels.MaxAbs(targets) != 0)
        {
            // The norm of L⁻¹y is sqrt(2 * halfQuadratic). Take square roots
            // before multiplying to keep the bound finite at extreme scales.
            _targetNorm = Math.Sqrt(Math.Max(halfQuadratic, double.Epsilon)) * Math.Sqrt(2);
        }

        if (condition.RequiresRefinement)
        {
            // Poor conditioning affects both the weights and the bound
            // used to screen queries. A mean exceeding that bound can itself
            // be a symptom of the error.
            _forceMeanRefinement = _targetNorm != 0;
        }
        else if (system.Order > 1)
        {
            _meanThreshold = _targetNorm * _refinementThreshold;
        }

        if (Prior.TryGetVariance(out var variance))
        {
            (_distantVariance, _negligibleProjection, _roundsUp) = RoundBelow(variance);
            // The reduction ‖L⁻¹b‖² is at least bᵢ² / Aᵢᵢ.
            _visibleCovariance = Math.ScaleB(condition.LargestScale, DistantPower - 1600);
        }

        if (Prior.TryGetExactAffineParameters(out var linear, out var constant))
        {
            _constant = linear.Sign == 0;
            if (!_constant)
            {
                _affine = (Shorten(linear), Shorten(constant));
                _determined = NoiseVariance == 0 && system.Order == featureCount + constant.Sign;
            }
        }

        // Drops trailing zeros, which every product with the variance would otherwise carry.
        static ExactProductSum Shorten(in ExactProductSum sum)
        {
            var (odd, exponent) = sum.GetOddPart();
            return ExactProductSum.FromFixedPoint(odd, -exponent);
        }
    }

    /// <summary>The kernel that gives the prior covariance between function values, without the covariance
    /// that a trend adds. For covariance after fitting, use <see cref="PredictJointLatent(Tensor{double})"/>.</summary>
    public Kernel Kernel { get; }

    /// <summary>The prior for a linear trend, or null for a prior mean of zero.</summary>
    /// <remarks>Predictions account for what the data say about the coefficients. This property
    /// still describes the coefficients before seeing the data.</remarks>
    public LinearTrend? Trend { get; }

    /// <summary>The fixed variance of each independent measurement error. It affects the fit and
    /// contributes once more to the variance of a new measurement.</summary>
    public double NoiseVariance => _system.NoiseVariance;

    /// <summary>The natural logarithm of the joint probability density of the training responses
    /// given the training features, kernel, noise variance and any prior for a trend.</summary>
    /// <remarks>
    /// <para>
    /// The density averages over the possible underlying function values. A larger value means the
    /// model gives the observed data higher density. Compare settings on the same data in the same
    /// units. This number can be positive and does not give the probability that the model is correct.
    /// </para>
    /// <para>
    /// For n responses y with covariance A including noise, the value is
    /// −½(yᵀA⁻¹y + log(det A) + n log(2π)). The first term inside the parentheses measures the size
    /// of y relative to the model's uncertainty. The determinant term accounts for the spread of
    /// the distribution. See <see href="https://gaussianprocess.org/gpml/chapters/RW2.pdf">Rasmussen
    /// and Williams, equation 2.30</see>. With a <see cref="Trend"/>, y holds the responses less the prior mean
    /// and A includes the covariance that the trend adds.
    /// </para>
    /// </remarks>
    public double LogMarginalLikelihood => Likelihood.LogDensity;

    /// <summary>How the search for the length scale went, or null if the kernel was fixed.</summary>
    /// <remarks>Set by a fit from <see cref="GaussianProcessRegressors.EstimatedLengthScale"/>. <see cref="Kernel"/>
    /// then has the length scale that the search ended with, whether or not it converged.</remarks>
    public LengthScaleEstimate? LengthScaleEstimate { get; internal set; }

    internal LikelihoodTerms Likelihood { get; }

    // The derivative of LogMarginalLikelihood with respect to the log of the length scale of a kernel that has one. The
    // refined system and the matrix come from the fit. If the likelihood needed a refined system, so does its slope.
    // Otherwise the terms of the slope can cancel to less than the rounding error in each.
    internal double LogLengthScaleDerivative(DistanceKernel kernel, RefinedSystem? refined, double[] matrix,
        CancellationToken cancellationToken)
    {
        var averaged = _system.AverageRepeatedResponses(_targets);
        // A rounding error in a mean can cost half the significand in a slope of order one when the
        // response quadratic exceeds 2^26. Keep the low parts even if the factor itself is well conditioned.
        var keepRemainders = averaged is not null && _targetNormPower > 26
            && Array.Exists(averaged.Remainders, part => part.Value != 0);
        if (refined is null && !keepRemainders)
        {
            var weights = averaged is null ? _weights : _system.Factor.SolveScaled(averaged.Values);
            var derivative = _system.LogLengthScaleDerivative(kernel, weights, matrix, cancellationToken);
            if (double.IsFinite(derivative))
            {
                return derivative;
            }
        }

        refined ??= new RefinedSystem(_system, _targets, matrix, new int[_targets.Length], cancellationToken);
        return refined.LogLengthScaleDerivative(kernel, averaged, cancellationToken);
    }

    // The covariance of two latent values, with the coefficients of the trend integrated out.
    private Kernel Prior => _system.Kernel;

    internal TrainingCovariances Covariances => _system.Covariances;

    /// <summary>Predicts the expected response at each input, with cancellation support.</summary>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <param name="cancellationToken">Requests a stop between blocks of queries or during refinement.</param>
    /// <returns>A new array of means in query order. The underlying function and a new measurement
    /// have the same mean.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is null.</exception>
    /// <exception cref="ArgumentException">The input has the wrong shape or a nonfinite value.</exception>
    /// <exception cref="OverflowException">A mean exceeds the range of a <see cref="double"/>.</exception>
    /// <exception cref="InvalidOperationException">Refinement fails to converge.</exception>
    /// <exception cref="OperationCanceledException">The call detected a cancellation request.</exception>
    public double[] Predict(Tensor<double> features, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        var queries = features.AsReadOnlyTensorSpan();
        var means = new double[ValidateFeatures(queries)];
        PredictMeans(queries, means, cancellationToken);
        return means;
    }

    /// <summary>Writes one predicted mean per query row into a reusable buffer.</summary>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <param name="destination">Exactly one element per query row, separate from the input.</param>
    /// <param name="cancellationToken">Requests a stop between blocks of queries or during refinement.</param>
    /// <remarks>Invalid arguments or cancellation already requested on entry leave the buffer unchanged.
    /// A failure or cancellation during prediction can leave it partly written.</remarks>
    /// <exception cref="ArgumentException">The input has the wrong shape or a nonfinite value,
    /// or the buffer has the wrong length or overlaps the input.</exception>
    /// <exception cref="OverflowException">A mean exceeds the range of a <see cref="double"/>.</exception>
    /// <exception cref="InvalidOperationException">Refinement fails to converge.</exception>
    /// <exception cref="OperationCanceledException">The call detected a cancellation request.</exception>
    public void PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CheckBuffer(features, ValidateFeatures(features), destination, nameof(destination));
        PredictMeans(features, destination, cancellationToken);
    }

    /// <summary>Predicts the underlying function (the latent value) at each query row.</summary>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <returns>One mean and variance per row, in query order, excluding any new measurement error.</returns>
    /// <remarks>The noise in the training data still affects both values. For the variance of a
    /// future measurement use <see cref="PredictObservations(Tensor{double})"/>. To compare inputs use
    /// <see cref="PredictJointLatent(Tensor{double})"/>.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is null.</exception>
    /// <exception cref="ArgumentException">The input has the wrong shape or a nonfinite value.</exception>
    /// <exception cref="OverflowException">A prior variance or result exceeds the range of a
    /// <see cref="double"/>. The prior variance can overflow even when the final values are finite
    /// and <see cref="RegressionModel.Predict"/> succeeds.</exception>
    /// <exception cref="InvalidOperationException">Refinement fails to converge or a variance is
    /// negative by more than rounding can explain.</exception>
    public GaussianMarginals PredictLatent(Tensor<double> features) => PredictLatent(features, CancellationToken.None);

    /// <inheritdoc cref="PredictLatent(Tensor{double})"/>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <param name="cancellationToken">Requests a stop between blocks of queries or during refinement.</param>
    /// <exception cref="OperationCanceledException">The call detected a cancellation request.</exception>
    public GaussianMarginals PredictLatent(Tensor<double> features, CancellationToken cancellationToken) =>
        PredictMarginals(features, 0, cancellationToken);

    /// <summary>Predicts a new measurement at each query row.</summary>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <returns>One mean and variance per row, in query order. The mean matches
    /// <see cref="PredictLatent(Tensor{double})"/>. The variance is the function variance plus
    /// <see cref="NoiseVariance"/>, even at a training input.</returns>
    /// <remarks>Each new measurement has its own independent error. With zero noise variance the
    /// function and measurement predictions coincide. For two new readings at the same input,
    /// the unknown function value is shared. Subtracting the readings cancels it, leaving a
    /// difference with mean zero and variance twice <see cref="NoiseVariance"/>.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is null.</exception>
    /// <exception cref="ArgumentException">The input has the wrong shape or a nonfinite value.</exception>
    /// <exception cref="OverflowException">A prior variance or result exceeds the range of a
    /// <see cref="double"/>. The prior variance can overflow even when the final values are finite
    /// and <see cref="RegressionModel.Predict"/> succeeds.</exception>
    /// <exception cref="InvalidOperationException">Refinement fails to converge or a variance is
    /// negative by more than rounding can explain.</exception>
    public GaussianMarginals PredictObservations(Tensor<double> features) =>
        PredictObservations(features, CancellationToken.None);

    /// <inheritdoc cref="PredictObservations(Tensor{double})"/>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <param name="cancellationToken">Requests a stop between blocks of queries or during refinement.</param>
    /// <exception cref="OperationCanceledException">The call detected a cancellation request.</exception>
    public GaussianMarginals PredictObservations(Tensor<double> features, CancellationToken cancellationToken) =>
        PredictMarginals(features, NoiseVariance, cancellationToken);

    /// <summary>Writes the mean and variance of the underlying function into reusable buffers.</summary>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <param name="mean">Receives one predicted mean per row. Its length must equal the row count.</param>
    /// <param name="variance">Receives one function variance per row. Its length must equal the row count.</param>
    /// <returns>The number of small negative function variances set to zero because of rounding.</returns>
    /// <remarks>
    /// Gives the same values as <see cref="PredictLatent(Tensor{double})"/> without allocating result arrays.
    /// The call only borrows the inputs and buffers. Invalid arguments leave both buffers unchanged.
    /// A failure during prediction can leave either buffer partly written.
    /// </remarks>
    /// <example>
    /// Reuse two buffers for the same queries. Read the latent variance before the second
    /// call overwrites it. The mean stays the same, and each variance increases by 0.25.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.GaussianProcesses;
    /// using Axiotypic.Statistics.GaussianProcesses;
    ///
    /// var x = Tensor.Create&lt;double&gt;([0, 1], [2, 1]);
    /// var kernel = Kernels.SquaredExponential(variance: 1, lengthScale: 1);
    /// var model = GaussianProcessRegressors.Exact(kernel, noiseVariance: 0.25).Fit(x, [1.0, 2.0]);
    /// var queries = Tensor.Create&lt;double&gt;([0.5, 1.5], [2, 1]);
    /// var means = new double[2];
    /// var variances = new double[2];
    /// model.PredictLatentInto(queries, means, variances);
    /// double latent = variances[0];
    /// model.PredictObservationsInto(queries, means, variances);
    /// Console.WriteLine(variances[0] - latent); // About 0.25
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">The input has the wrong shape or a nonfinite value,
    /// a buffer has the wrong length, or either buffer overlaps the input or the other buffer.</exception>
    /// <exception cref="OverflowException">A prior variance or result exceeds the range of a
    /// <see cref="double"/>.</exception>
    /// <exception cref="InvalidOperationException">Refinement fails to converge or a variance is
    /// negative by more than rounding can explain.</exception>
    public int PredictLatentInto(in ReadOnlyTensorSpan<double> features, Span<double> mean, Span<double> variance) =>
        PredictLatentInto(features, mean, variance, CancellationToken.None);

    /// <inheritdoc cref="PredictLatentInto(in ReadOnlyTensorSpan{double}, Span{double}, Span{double})"/>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <param name="mean">Receives one predicted mean per row. Its length must equal the row count.</param>
    /// <param name="variance">Receives one function variance per row. Its length must equal the row count.</param>
    /// <param name="cancellationToken">Requests a stop between blocks of queries or during refinement.</param>
    /// <exception cref="OperationCanceledException">Cancellation on entry leaves both buffers unchanged.
    /// Cancellation during prediction can leave either buffer partly written.</exception>
    public int PredictLatentInto(in ReadOnlyTensorSpan<double> features, Span<double> mean, Span<double> variance,
        CancellationToken cancellationToken) => PredictMarginalsInto(features, mean, variance, 0, cancellationToken);

    /// <summary>Writes the mean and variance of a new measurement into reusable buffers.</summary>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <param name="mean">Receives one predicted mean per row. Its length must equal the row count.</param>
    /// <param name="variance">Receives one measurement variance per row. Its length must equal the row count.</param>
    /// <returns>The number of small negative function variances set to zero because of rounding,
    /// before adding <see cref="NoiseVariance"/>.</returns>
    /// <remarks>
    /// Gives the same values as <see cref="PredictObservations(Tensor{double})"/> without allocating result arrays.
    /// The call only borrows the inputs and buffers. Invalid arguments leave both buffers unchanged.
    /// A failure during prediction can leave either buffer partly written.
    /// </remarks>
    /// <exception cref="ArgumentException">The input has the wrong shape or a nonfinite value,
    /// a buffer has the wrong length, or either buffer overlaps the input or the other buffer.</exception>
    /// <exception cref="OverflowException">A prior variance or result exceeds the range of a
    /// <see cref="double"/>.</exception>
    /// <exception cref="InvalidOperationException">Refinement fails to converge or a variance is
    /// negative by more than rounding can explain.</exception>
    public int PredictObservationsInto(in ReadOnlyTensorSpan<double> features, Span<double> mean,
        Span<double> variance) => PredictObservationsInto(features, mean, variance, CancellationToken.None);

    /// <inheritdoc cref="PredictObservationsInto(in ReadOnlyTensorSpan{double}, Span{double}, Span{double})"/>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <param name="mean">Receives one predicted mean per row. Its length must equal the row count.</param>
    /// <param name="variance">Receives one measurement variance per row. Its length must equal the row count.</param>
    /// <param name="cancellationToken">Requests a stop between blocks of queries or during refinement.</param>
    /// <exception cref="OperationCanceledException">Cancellation on entry leaves both buffers unchanged.
    /// Cancellation during prediction can leave either buffer partly written.</exception>
    public int PredictObservationsInto(in ReadOnlyTensorSpan<double> features, Span<double> mean, Span<double> variance,
        CancellationToken cancellationToken) =>
        PredictMarginalsInto(features, mean, variance, NoiseVariance, cancellationToken);

    /// <summary>Predicts the underlying function at all query rows together, including how the
    /// values vary with one another.</summary>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <returns>The mean at each input and a symmetric matrix of covariances between function values,
    /// in query order. The diagonal gives the variance at each input.</returns>
    /// <remarks>
    /// Use the covariance to calculate the uncertainty in a difference, sum or average.
    /// For two new measurements, add <see cref="NoiseVariance"/> to each diagonal entry in
    /// your calculation. The covariance between different measurements stays the same.
    /// The diagonal estimates the same variances as <see cref="PredictLatent(Tensor{double})"/> but can
    /// differ in the last digits because joint prediction can refine more entries. Repeated queries
    /// can make the matrix singular. A zero variance implies a zero row and column.
    /// For q queries and n training rows the call allocates both a q × q matrix and a q × n workspace.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is null.</exception>
    /// <exception cref="ArgumentException">The input has the wrong shape or a nonfinite value.</exception>
    /// <exception cref="OverflowException">A matrix is too large for an array or a prior covariance
    /// or result exceeds the range of a <see cref="double"/>.</exception>
    /// <exception cref="InvalidOperationException">Refinement fails to converge or a variance is
    /// negative by more than rounding can explain.</exception>
    public JointGaussianPrediction PredictJointLatent(Tensor<double> features) =>
        PredictJointLatent(features, CancellationToken.None);

    /// <inheritdoc cref="PredictJointLatent(Tensor{double})"/>
    /// <param name="features">A matrix of finite values with one row per query and
    /// <see cref="RegressionModel.FeatureCount"/> columns.</param>
    /// <param name="cancellationToken">Requests a stop between query blocks, between pairs of queries
    /// or during refinement.</param>
    /// <exception cref="OperationCanceledException">The call detected a cancellation request.</exception>
    public JointGaussianPrediction PredictJointLatent(Tensor<double> features, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        var queries = features.AsReadOnlyTensorSpan();
        var count = ValidateFeatures(queries);
        var n = _system.Order;
        var square = checked(count * count);
        var rectangle = checked(count * n);
        if (square > Array.MaxLength || rectangle > Array.MaxLength)
        {
            throw new OverflowException("A joint prediction matrix exceeds the maximum array length.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var means = new double[count];
        var covariance = new double[square];
        FillPrior(queries, covariance, count, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var solved = new double[rectangle];
        Span<CrossRefinement> refine = count <= QueryBlockSize
            ? stackalloc CrossRefinement[count] : new CrossRefinement[count];
        for (var start = 0; start < count; start += QueryBlockSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(QueryBlockSize, count - start);
            var block = queries.Slice([start..(start + length), 0..]);
            PredictBlock(block, means.AsSpan(start, length), solved.AsSpan(start * n, length * n),
                refine.Slice(start, length), covariance.AsSpan(start * (count + 1)), count + 1, cancellationToken);
        }

        var clamped = 0;
        // Cache only within this prediction. A query can occur in many pairs.
        var projections = new QueryProjection?[count];
        var projectionNorms = new double[count];
        for (var i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = solved.AsSpan(i * n, n);
            var diagonal = i * count + i;
            covariance[diagonal] = LatentVariance(queries, i, covariance[diagonal], row,
                refine[i], ref clamped, out var reduction, projections, cancellationToken);
            projectionNorms[i] = ProjectionNorm(row, reduction);
        }

        for (var i = 0; i < count; i++)
        {
            var row = solved.AsSpan(i * n, n);
            for (var j = i + 1; j < count; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Keep the row consistent with the reported variance, even if a positive variance rounded to zero.
                var value = covariance[i * count + i] == 0 || covariance[j * count + j] == 0
                    ? 0 : PosteriorCovariance(queries, i, j, covariance[j * count + i],
                        PinnedPrimitives.Dot(row, solved.AsSpan(j * n, n)), projections,
                        LostRange(refine[i]) || LostRange(refine[j]),
                        projectionNorms[i] * projectionNorms[j], cancellationToken);
                covariance[i * count + j] = covariance[j * count + i] = value;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new JointGaussianPrediction(means, covariance, clamped);

        // Another query can lift a lost covariance back into range, even one that is negligible here.
        static bool LostRange(CrossRefinement refine) => refine is CrossRefinement.Projection or CrossRefinement.Covariance;
    }

    private void FillPrior(in ReadOnlyTensorSpan<double> queries, Span<double> covariance, int count,
        CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled || count <= QueryBlockSize)
        {
            Prior.Symmetric(queries, covariance);
            return;
        }

        // The full symmetric kernel has no stop point. Only the lower triangle is read before
        // the posterior replaces both halves, so compute one row of that triangle at a time.
        for (var i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = covariance.Slice(i * count, i + 1);
            Prior.Cross(queries.Slice([i..(i + 1), 0..]), queries.Slice([0..(i + 1), 0..]), row);
        }
    }

    /// <inheritdoc/>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        PredictBlocks(features, destination, default, 0, CancellationToken.None);
    }

    private void PredictMeans(in ReadOnlyTensorSpan<double> queries, Span<double> means,
        CancellationToken cancellationToken)
    {
        PredictBlocks(queries, means, default, 0, cancellationToken);
        if (!TensorPrimitives.IsFiniteAll((ReadOnlySpan<double>)means))
        {
            throw new OverflowException("A prediction is outside the finite double range.");
        }
    }

    private GaussianMarginals PredictMarginals(Tensor<double> features, double queryNoise,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        var queries = features.AsReadOnlyTensorSpan();
        var count = ValidateFeatures(queries);
        var means = new double[count];
        var variances = new double[count];
        var clamped = PredictBlocks(queries, means, variances, queryNoise, cancellationToken);
        return new GaussianMarginals(means, variances, clamped);
    }

    private int PredictMarginalsInto(in ReadOnlyTensorSpan<double> features, Span<double> mean, Span<double> variance,
        double queryNoise, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var count = ValidateFeatures(features);
        CheckBuffer(features, count, mean, nameof(mean));
        CheckBuffer(features, count, variance, nameof(variance));
        if (variance.Overlaps(mean))
        {
            throw new ArgumentException("The variances overlap the means.", nameof(variance));
        }

        return PredictBlocks(features, mean, variance, queryNoise, cancellationToken);
    }

    private static void CheckBuffer(in ReadOnlyTensorSpan<double> features, int count, ReadOnlySpan<double> buffer,
        string name)
    {
        if (buffer.Length != count)
        {
            throw new ArgumentException($"Supply one element per query row, {count} in all.", name);
        }

        if (GuardMatrix.Overlaps(features, buffer, stackalloc nint[2]))
        {
            throw new ArgumentException("The buffer overlaps the features.", name);
        }
    }

    private int PredictBlocks(in ReadOnlyTensorSpan<double> queries, Span<double> means,
        Span<double> variances, double queryNoise, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var n = _system.Order;
        var blockSize = Math.Min(QueryBlockSize, means.Length);
        Span<CrossRefinement> refine = stackalloc CrossRefinement[blockSize];
        var workspace = ArrayPool<double>.Shared.Rent(checked(n * blockSize));
        var clamped = 0;
        try
        {
            for (var start = 0; start < means.Length;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = Math.Min(blockSize, means.Length - start);
                var block = queries.Slice([start..(start + count), 0..]);
                var prior = variances.IsEmpty ? default : variances.Slice(start, count);
                if (!prior.IsEmpty)
                {
                    Prior.Diagonal(block, prior);
                }

                PredictBlock(block, means.Slice(start, count), workspace.AsSpan(0, count * n), refine[..count],
                    prior, 1, cancellationToken);
                if (!variances.IsEmpty)
                {
                    for (var i = 0; i < count; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var row = workspace.AsSpan(i * n, n);
                        var variance = LatentVariance(block, i, variances[start + i], row,
                            refine[i], ref clamped, out _, null, cancellationToken);
                        variances[start + i] = AddNoise(block, i, variance, queryNoise, cancellationToken);
                    }
                }

                start += count;
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(workspace);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return clamped;
    }

    internal double AddNoise(in ReadOnlyTensorSpan<double> queries, int index, double variance, double queryNoise,
        CancellationToken cancellationToken)
    {
        var total = variance + queryNoise;
        if (queryNoise > 0 && total >= double.MaxValue / 2)
        {
            // Rounding the latent variance before adding noise can move the observation to either side of overflow.
            var projection = Project(queries, index, null, cancellationToken);
            total = QueryProjection.Covariance(projection, projection, queryNoise);
        }

        return CheckResult(total);
    }

    // Each contiguous row b holds the covariances of one query with all training rows.
    // Compute its mean bᵀα before reusing that row for z, the solution of Lz = b.
    // The reduction in variance is zᵀz. For two queries the reduction in covariance is zᵢᵀzⱼ.
    private void PredictBlock(in ReadOnlyTensorSpan<double> queries, Span<double> means, Span<double> cross,
        Span<CrossRefinement> refine, ReadOnlySpan<double> prior, int diagonalStride,
        CancellationToken cancellationToken)
    {
        var n = _system.Order;
        Prior.CrossForPrediction(queries, _system.Rows, _weights, cross, means, refine, prior.IsEmpty, _minimumCrossMagnitude);
        if (!prior.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProjectBlock(cross, refine);
        }

        for (var i = 0; i < means.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = cross.Slice(i * n, n);
            if (refine[i] == CrossRefinement.None)
            {
                refine[i] = CheckMean(queries, i, means[i], prior, diagonalStride, row);
            }

            if (refine[i] == CrossRefinement.Projection && CanScale
                && TryPredictDistant(queries, i, row, !prior.IsEmpty, ref refine[i], out var mean))
            {
                means[i] = mean;
            }
            else if (refine[i] != CrossRefinement.None)
            {
                // Rebuild the cross terms from the original features. A flagged
                // mean-only row can contain an unrepresentable covariance.
                means[i] = CheckResult(_system.RefineMean(queries, i, _targets, _targetNormPower, cancellationToken));
            }
        }

        // Until here each mean describes only what the prior mean leaves.
        Trend?.AddMeans(queries, means);
    }

    // False when a pivot is too small to bound the effect of a lost covariance.
    private bool CanScale => double.IsFinite(_crossGain);

    // Far from every training row the covariances b lose range, but that rarely matters. Evaluate them times
    // 2^512 and use two bounds to decide whether the prediction needs exact arithmetic:
    // |mean| ≤ ‖L⁻¹b‖ ‖L⁻¹y‖, and variance = prior - ‖L⁻¹b‖². Returns false if the mean needs refinement.
    // If the variance is wanted and the reduction is negligible, clears the row and changes refine to Covariance.
    // Otherwise the row is left as scratch.
    private bool TryPredictDistant(in ReadOnlyTensorSpan<double> queries, int index, Span<double> row,
        bool needsVariance, ref CrossRefinement refine, out double mean)
    {
        mean = 0;
        if (!Prior.TryCrossScaled(queries, index, _system.Rows, row, out var canceled))
        {
            return false;
        }

        // Below this limit the solve cannot overflow.
        var largest = VectorKernels.MaxAbs(row);
        var bound = _crossGain * largest + _lostProjection;
        if (!(bound < double.MaxValue / 4))
        {
            return false;
        }

        var accurate = TryScaledMean(row, bound, canceled, out mean);
        if (needsVariance && IsReductionNegligible(Math.ScaleB(bound, -DistantPower), largest > _visibleCovariance))
        {
            row.Clear();
            refine = CrossRefinement.Covariance;
        }

        return accurate;
    }

    private bool TryScaledMean(Span<double> scaledRow, double bound, bool canceled, out double mean)
    {
        mean = 0;
        // The mean rounds to zero below 2^-1075. Leave a factor of four for rounding in the bound.
        if (bound * _targetNorm <= Math.ScaleB(1, DistantPower - 1077))
        {
            return true;
        }

        // The test below compares the mean with the covariances, so it cannot detect digits that they have already
        // lost. The lost range must also change the mean by less than a thousandth of the smallest double.
        if (_forceMeanRefinement || canceled || _lostProjection * _targetNorm > Math.ScaleB(1, DistantPower - 1084)
            || !_weights.TryDotFast(scaledRow, 1, out var scaledMean))
        {
            return false;
        }

        // Apply the test for an ordinary mean, first with the bound and then with the projection itself.
        var magnitude = Math.Abs(scaledMean);
        if (magnitude <= _meanThreshold * bound)
        {
            _system.Factor.SolveLower(scaledRow, scaledRow, out _);
            var norm = ProjectionNorm(scaledRow, PinnedPrimitives.Dot<double>(scaledRow, scaledRow));
            if (magnitude <= _meanThreshold * (norm + _lostProjection))
            {
                return false;
            }
        }

        mean = Math.ScaleB(scaledMean, -DistantPower);
        return true;
    }

    // Whether the exact calculation rounds the variance to _distantVariance. Set reduced if it can tell that the
    // training data reduce the variance at all. Otherwise it rounds the prior.
    private bool IsReductionNegligible(double projectionBound, bool reduced) =>
        projectionBound < _negligibleProjection && (reduced || !_roundsUp);

    // Rounds the exact prior variance less a positive amount too small to matter. Rounding the prior alone differs
    // if it lies halfway between two doubles, as the sum of two variances can. A joint prediction rounds the
    // exact covariance of such a query with itself, so the two must agree. Also returns the largest ‖L⁻¹b‖ that
    // leaves the result unchanged, with a factor of two for rounding in its bound.
    private static (double Variance, double Projection, bool RoundsUp) RoundBelow(in ExactProductSum prior)
    {
        var below = prior;
        below.AddProduct(-double.Epsilon, double.Epsilon);
        var variance = below.GetSum();
        if (!double.IsNormal(variance))
        {
            return default;
        }

        // The result changes halfway to the next double down.
        var margin = prior;
        margin.AddProduct(-0.5, variance);
        margin.AddProduct(-0.5, Math.BitDecrement(variance));
        return (variance, 0.5 * Math.Sqrt(margin.GetSum()), prior.GetSum() != variance);
    }

    private void ProjectBlock(Span<double> cross, Span<CrossRefinement> refine)
    {
        var n = _system.Order;
        var count = refine.Length;
        if (CanScale)
        {
            // These rows are evaluated again, so leave nothing for this solve to do.
            for (var i = 0; i < count; i++)
            {
                if (refine[i] == CrossRefinement.Projection)
                {
                    cross.Slice(i * n, n).Clear();
                }
            }
        }

        Span<bool> underflowed = stackalloc bool[count]; // At most QueryBlockSize.
        if (count == 1)
        {
            // This solve sums in the same order as the batched one.
            _system.Factor.SolveLower(cross, cross, out underflowed[0]);
        }
        else
        {
            // View the contiguous query rows as columns without copying or transposing them.
            // With one training point this is already a dense row of query values.
            var columns = n == 1
                ? new TensorSpan<double>(cross, [1, count])
                : new TensorSpan<double>(cross, [n, count], [1, n]);
            _system.Factor.SolveLowerMany(columns, underflowed);
        }

        for (var i = 0; i < count; i++)
        {
            if (underflowed[i] && NeedsProjectionRefinement(cross.Slice(i * n, n)))
            {
                refine[i] = CrossRefinement.Projection;
            }
        }
    }

    private static bool NeedsProjectionRefinement(ReadOnlySpan<double> row)
    {
        // Even a normal cross entry can lose its range when divided by a
        // large pivot. Trust the rounded projection only if the lost terms
        // are negligible compared with a surviving component.
        return VectorKernels.MaxAbs(row) < GaussianProcessCondition.MinimumProjectionMagnitude;
    }

    // Whether a mean computed from the rounded weights needs refinement. Returns None or Mean, or
    // Projection if the projection solved for this test lost range.
    private CrossRefinement CheckMean(in ReadOnlyTensorSpan<double> queries, int row, double mean,
        ReadOnlySpan<double> prior, int diagonalStride, Span<double> workspace)
    {
        // Even an exact dot product uses rounded training weights. Close to
        // overflow, let the original observations decide whether the mean fits.
        if (Math.Abs(mean) >= double.MaxValue / 2)
        {
            return CrossRefinement.Mean;
        }

        if (_meanThreshold == 0)
        {
            // With no covariance at all the mean is zero, whatever the weights.
            return _forceMeanRefinement && workspace.ContainsAnyExcept(0.0) ? CrossRefinement.Mean : CrossRefinement.None;
        }

        // The dot product alone cannot detect a weight rounded away from zero.
        // Bound |bᵀA⁻¹y| by sqrt(k(q,q)) ||L⁻¹y||, independently of the weights.
        // For mean-only queries an overflowing prior need not imply an infinite mean.
        var variance = prior.IsEmpty ? Prior.Evaluate(queries, row, queries, row) : prior[row * diagonalStride];
        if (!double.IsFinite(variance))
        {
            return CrossRefinement.Mean;
        }

        if (Math.Abs(mean) > _meanThreshold * Math.Sqrt(Math.Max(variance, double.Epsilon)))
        {
            return CrossRefinement.None;
        }

        // The query may simply be far from all training points. Tighten the
        // bound to ||L⁻¹b|| ||L⁻¹y|| before paying for exact kernel evaluations.
        // Marginal and joint predictions already have this projection.
        if (prior.IsEmpty)
        {
            _system.Factor.SolveLower(workspace, workspace, out var underflowed);
            if (underflowed && NeedsProjectionRefinement(workspace))
            {
                return CrossRefinement.Projection;
            }
        }

        var norm = ProjectionNorm(workspace, PinnedPrimitives.Dot(workspace, workspace));
        return norm > 0 && Math.Abs(mean) <= _meanThreshold * norm ? CrossRefinement.Mean : CrossRefinement.None;
    }

    // The norm itself may be representable even when its square is not.
    private static double ProjectionNorm(ReadOnlySpan<double> row, double squaredNorm) =>
        double.IsNormal(squaredNorm) ? Math.Sqrt(squaredNorm) : DenseMatrix.Norm(row);

    private double PosteriorCovariance(in ReadOnlyTensorSpan<double> queries, int i, int j, double prior,
        double reduction, QueryProjection?[]? projections, bool refine, double projectionBound,
        CancellationToken cancellationToken)
    {
        var residual = prior - reduction;
        // Errors in the triangular solves can rotate nearly orthogonal projections.
        // Even the sum of absolute pairwise products can then be misleadingly small.
        var magnitude = Math.Max(projectionBound, Math.Max(Math.Abs(prior), Math.Abs(reduction)));
        // The training condition determines how much cancellation we can afford.
        // A small pivot or correlation eigenvalue can affect even a large residual.
        // Only a joint prediction has a list of projections. It refines a variance whenever it would refine the
        // covariances beside it. Otherwise the correlation of two nearby queries could be above 1.
        var threshold = i == j && projections is null ? _varianceThreshold : _refinementThreshold;
        if (!refine && _refinementThreshold < 1 && double.IsFinite(residual) && !double.IsSubnormal(prior)
            && (magnitude == 0 || Math.Abs(residual) > magnitude * threshold))
        {
            return residual;
        }

        if (_determined)
        {
            return 0;
        }

        var first = Project(queries, i, projections, cancellationToken);
        var second = i == j ? first : Project(queries, j, projections, cancellationToken);
        return CheckResult(QueryProjection.Covariance(first, second));
    }

    private QueryProjection Project(in ReadOnlyTensorSpan<double> queries, int row, QueryProjection?[]? cache,
        CancellationToken cancellationToken)
    {
        if (cache?[row] is { } cached)
        {
            return cached;
        }

        QueryProjection projection = _affine is var (linear, constant)
            ? new AffineProjection(_system, linear, constant, queries, row, cancellationToken)
            : new KernelProjection(_system, queries, row, cancellationToken);
        if (cache is not null)
        {
            cache[row] = projection;
        }

        return projection;
    }

    private double LatentVariance(in ReadOnlyTensorSpan<double> queries, int index, double prior,
        ReadOnlySpan<double> solved, CrossRefinement refine, ref int clamped, out double reduction,
        QueryProjection?[]? projections, CancellationToken cancellationToken)
    {
        reduction = PinnedPrimitives.Dot(solved, solved);
        if (NoiseVariance == 0)
        {
            if (_constant)
            {
                // A single observation determines the function everywhere.
                // Preserve the diagnostic for a negative rounded residual.
                if (Prior.CovarianceResidual(queries, index, index, solved, solved) < 0)
                {
                    clamped++;
                }

                return 0;
            }

            if (IsTrainingRow(queries, index))
            {
                return 0;
            }
        }

        // An ill-conditioned fit refines every variance, unless the reduction is too small to matter. The rounded
        // projection z can show that. It solves L z = b closely even when it is far from L⁻¹b, so |bᵢ| / √Aᵢᵢ ≤ ‖z‖.
        if (refine != CrossRefinement.Projection && _refinementThreshold == 1)
        {
            var norm = ProjectionNorm(solved, reduction);
            // A norm above zero is at least 2^-1074, so the exact calculation can detect the reduction.
            if (IsReductionNegligible(_projectionGain * norm + _lostProjection, norm > 0))
            {
                refine = CrossRefinement.Covariance;
            }
        }

        if (refine == CrossRefinement.Covariance)
        {
            return _distantVariance;
        }

        var variance = PosteriorCovariance(queries, index, index, prior, reduction, projections,
            refine == CrossRefinement.Projection, 0, cancellationToken);
        if (variance >= 0)
        {
            return variance;
        }

        // The prior remains finite even when the squared norm rounds to infinity.
        // A subnormal prior (including one rounded to zero) has spacing double.Epsilon.
        var tolerance = prior == 0
            ? 32.0 * solved.Length * double.Epsilon
            : GaussianProcessRegressors.RelativeTolerance(solved.Length, prior) * prior;
        if (-variance > tolerance)
        {
            throw new InvalidOperationException("The posterior variance is significantly negative.");
        }

        clamped++;
        return 0;
    }

    private bool IsTrainingRow(in ReadOnlyTensorSpan<double> queries, int row)
    {
        for (var i = 0; i < _system.Order; i++)
        {
            var training = _system.Row(i);
            var j = 0;
            while (j < training.Length && training[j] == queries[row, j])
            {
                j++;
            }

            if (j == training.Length)
            {
                return true;
            }
        }

        return false;
    }

    private static double CheckResult(double value) => double.IsFinite(value)
        ? value : throw new OverflowException("The prediction exceeded the range of double precision.");
}

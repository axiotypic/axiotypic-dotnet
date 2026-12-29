// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>
/// A fitted Gaussian process. Each prediction uses its own workspace and the cached training
/// factorization. Mean-only prediction skips the variance solves. Severe cancellation, a mean
/// near overflow, an ill-conditioned training covariance or a cross-covariance entry outside
/// the normal range can require additional solves to refine the mean.
/// </summary>
/// <remarks>
/// Refinement evaluates the training covariances at high precision. The model keeps up to 64 MiB
/// of them for later predictions, so the first refined prediction is the slowest.
/// <para>
/// The model keeps a copy of the training features and responses for as long as it lives, because it
/// predicts from them. It cannot be saved yet: <see cref="FittedPipeline{TModel}.Save"/> throws
/// <see cref="NotSupportedException"/> for a pipeline that holds one. Several threads can predict at once.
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

    // An affine function is known everywhere after as many noiseless observations as it has coefficients.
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

    /// <summary>Latent covariance function used for the fit, without the covariance that the trend adds.</summary>
    public Kernel Kernel { get; }

    /// <summary>Prior for a linear trend, or null for a prior mean of zero.</summary>
    /// <remarks>Every latent value includes the trend. The training data have updated its coefficients.</remarks>
    public LinearTrend? Trend { get; }

    /// <summary>Variance of independent noise in each observation.</summary>
    public double NoiseVariance => _system.NoiseVariance;

    /// <summary>Natural log probability density of the training responses under the fixed parameters.</summary>
    public double LogMarginalLikelihood => Likelihood.LogDensity;

    internal LikelihoodTerms Likelihood { get; }

    // The covariance of two latent values, with the coefficients of the trend integrated out.
    private Kernel Prior => _system.Kernel;

    internal TrainingCovariances Covariances => _system.Covariances;

    /// <inheritdoc cref="RegressionModel.Predict"/>
    /// <param name="features">One query per row.</param>
    /// <param name="cancellationToken">Stops the calculation, including refinement of a single mean.</param>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public double[] Predict(Tensor<double> features, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        var queries = features.AsReadOnlyTensorSpan();
        var means = new double[ValidateFeatures(queries)];
        PredictMeans(queries, means, cancellationToken);
        return means;
    }

    /// <inheritdoc cref="RegressionModel.PredictInto"/>
    /// <param name="features">One query per row.</param>
    /// <param name="destination">Receives one mean per row. Must be disjoint from the features.</param>
    /// <param name="cancellationToken">Stops the calculation, including refinement of a single mean.</param>
    /// <exception cref="OperationCanceledException">The destination can be partly written if canceled.</exception>
    public void PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CheckBuffer(features, ValidateFeatures(features), destination, nameof(destination));
        PredictMeans(features, destination, cancellationToken);
    }

    /// <summary>Returns the mean and variance of the latent function at each query row.</summary>
    /// <exception cref="ArgumentException">The features have another width than the training rows, or a value is not
    /// finite.</exception>
    /// <exception cref="OverflowException">A result is outside the range of a double. The prior variance of a query row
    /// is one of the values calculated, so this can happen where the posterior mean and variance are finite. The mean
    /// alone, from <see cref="RegressionModel.Predict"/>, can then succeed.</exception>
    /// <exception cref="InvalidOperationException">A result cannot be calculated to working precision.</exception>
    public GaussianMarginals PredictLatent(Tensor<double> features) => PredictLatent(features, CancellationToken.None);

    /// <inheritdoc cref="PredictLatent(Tensor{double})"/>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public GaussianMarginals PredictLatent(Tensor<double> features, CancellationToken cancellationToken) =>
        PredictMarginals(features, 0, cancellationToken);

    /// <summary>Returns the mean and variance for a new noisy observation at each query row.</summary>
    /// <exception cref="ArgumentException">The features have another width than the training rows, or a value is not
    /// finite.</exception>
    /// <exception cref="OverflowException">A result is outside the range of a double. The prior variance of a query row
    /// is one of the values calculated, so this can happen where the posterior mean and variance are finite. The mean
    /// alone, from <see cref="RegressionModel.Predict"/>, can then succeed.</exception>
    /// <exception cref="InvalidOperationException">A result cannot be calculated to working precision.</exception>
    public GaussianMarginals PredictObservations(Tensor<double> features) =>
        PredictObservations(features, CancellationToken.None);

    /// <inheritdoc cref="PredictObservations(Tensor{double})"/>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public GaussianMarginals PredictObservations(Tensor<double> features, CancellationToken cancellationToken) =>
        PredictMarginals(features, NoiseVariance, cancellationToken);

    /// <summary>Writes the mean and variance of the latent function at each query row into your own buffers.</summary>
    /// <remarks>
    /// The values match <see cref="PredictLatent(Tensor{double})"/>. The call creates no arrays for them.
    /// An <see cref="ArgumentException"/> leaves both buffers unchanged. After another exception they can be
    /// partly written.
    /// </remarks>
    /// <param name="features">One query per row. The call only borrows them.</param>
    /// <param name="mean">Receives one posterior mean per query row, and has exactly that length.</param>
    /// <param name="variance">Receives one variance per query row, and has exactly that length.</param>
    /// <returns>The number of variances rounded up to zero after a small negative round-off error.</returns>
    /// <exception cref="ArgumentException">The features have another width than the training rows, a value is not
    /// finite, a buffer has the wrong length, or a buffer overlaps the features or the other buffer.</exception>
    /// <exception cref="OverflowException">A result is outside the range of a double, as for
    /// <see cref="PredictLatent(Tensor{double})"/>.</exception>
    /// <exception cref="InvalidOperationException">A result cannot be calculated to working precision.</exception>
    public int PredictLatentInto(in ReadOnlyTensorSpan<double> features, Span<double> mean, Span<double> variance) =>
        PredictLatentInto(features, mean, variance, CancellationToken.None);

    /// <inheritdoc cref="PredictLatentInto(in ReadOnlyTensorSpan{double}, Span{double}, Span{double})"/>
    /// <exception cref="OperationCanceledException">Either buffer can be partly written if canceled.</exception>
    public int PredictLatentInto(in ReadOnlyTensorSpan<double> features, Span<double> mean, Span<double> variance,
        CancellationToken cancellationToken) => PredictMarginalsInto(features, mean, variance, 0, cancellationToken);

    /// <summary>Writes the mean and variance for a new noisy observation at each query row into your own
    /// buffers.</summary>
    /// <remarks>
    /// The values match <see cref="PredictObservations(Tensor{double})"/>. The call creates no arrays for them.
    /// An <see cref="ArgumentException"/> leaves both buffers unchanged. After another exception they can be
    /// partly written.
    /// </remarks>
    /// <param name="features">One query per row. The call only borrows them.</param>
    /// <param name="mean">Receives one posterior mean per query row, and has exactly that length.</param>
    /// <param name="variance">Receives one variance per query row, including the noise, and has exactly that
    /// length.</param>
    /// <returns>The number of latent variances rounded up to zero after a small negative round-off error.</returns>
    /// <exception cref="ArgumentException">The features have another width than the training rows, a value is not
    /// finite, a buffer has the wrong length, or a buffer overlaps the features or the other buffer.</exception>
    /// <exception cref="OverflowException">A result is outside the range of a double, as for
    /// <see cref="PredictObservations(Tensor{double})"/>.</exception>
    /// <exception cref="InvalidOperationException">A result cannot be calculated to working precision.</exception>
    public int PredictObservationsInto(in ReadOnlyTensorSpan<double> features, Span<double> mean,
        Span<double> variance) => PredictObservationsInto(features, mean, variance, CancellationToken.None);

    /// <inheritdoc cref="PredictObservationsInto(in ReadOnlyTensorSpan{double}, Span{double}, Span{double})"/>
    /// <exception cref="OperationCanceledException">Either buffer can be partly written if canceled.</exception>
    public int PredictObservationsInto(in ReadOnlyTensorSpan<double> features, Span<double> mean, Span<double> variance,
        CancellationToken cancellationToken) =>
        PredictMarginalsInto(features, mean, variance, NoiseVariance, cancellationToken);

    /// <summary>
    /// Returns latent means and their full symmetric covariance in query order.
    /// The covariance may be singular, for example when query rows repeat.
    /// If a variance rounds to zero, the corresponding row and column are zero too.
    /// </summary>
    /// <exception cref="ArgumentException">The features have another width than the training rows, or a value is not
    /// finite.</exception>
    /// <exception cref="OverflowException">A result is outside the range of a double, or a matrix is
    /// too large for an array. The prior covariances of the query rows are among the values calculated, so this can
    /// happen where the posterior means and covariances are finite. The means alone, from
    /// <see cref="RegressionModel.Predict"/>, can then succeed.</exception>
    /// <exception cref="InvalidOperationException">A result cannot be calculated to working precision.</exception>
    public JointGaussianPrediction PredictJointLatent(Tensor<double> features) =>
        PredictJointLatent(features, CancellationToken.None);

    /// <inheritdoc cref="PredictJointLatent(Tensor{double})"/>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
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
                        var total = variance + queryNoise;
                        if (queryNoise > 0 && total >= double.MaxValue / 2)
                        {
                            // Rounding the latent variance before adding noise can
                            // move the observation to either side of overflow.
                            var projection = Project(block, i, null, cancellationToken);
                            total = QueryProjection.Covariance(projection, projection, queryNoise);
                        }

                        variances[start + i] = CheckResult(total);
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

    // Store K(query, training) so each right-hand side is contiguous and can be solved in place.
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

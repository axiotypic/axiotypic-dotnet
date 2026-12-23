// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Learning.GaussianProcesses;

/// <summary>
/// A fitted Gaussian process. Each prediction uses its own workspace and the cached training
/// factorization. Mean-only prediction skips the variance solves. Severe cancellation, a mean
/// near overflow, an ill-conditioned training covariance or a cross-covariance entry outside
/// the normal range can require additional solves to refine the mean.
/// </summary>
/// <remarks>
/// Refinement evaluates the training covariances at high precision. The model keeps up to 64 MiB
/// of them for later predictions, so the first refined prediction is the slowest.
/// </remarks>
public sealed class ExactGaussianProcessModel : RegressionModel
{
    private readonly double[] _training;
    private readonly TrainingCovariances _covariances;
    private readonly CholeskyFactorization _factor;
    private readonly ScaledLinearSolution _weights;
    private readonly AffinePosterior? _affine;
    private readonly double[] _targets;
    private readonly int _targetNormPower;
    private readonly double _refinementThreshold;
    private readonly double _minimumCrossMagnitude;
    private readonly double _meanThreshold;
    private readonly bool _forceMeanRefinement;
    private readonly bool _constant;

    private readonly record struct ProjectionCache(ExactProductSum[]?[]? Affine, KernelProjection?[]? General);

    internal ExactGaussianProcessModel(ExactGaussianProcessRegressor estimator, int featureCount, double[] training,
        TrainingCovariances covariances, CholeskyFactorization factor, ScaledLinearSolution weights,
        double logMarginalLikelihood, GaussianProcessCondition condition, double[] targets, double halfQuadratic)
        : base(featureCount)
    {
        Kernel = estimator.Kernel;
        NoiseVariance = estimator.NoiseVariance;
        _training = training;
        _covariances = covariances;
        _factor = factor;
        _weights = weights;
        _targets = targets;
        _targetNormPower = halfQuadratic == 0 ? -1074 : Math.ILogB(halfQuadratic) + 1;
        _refinementThreshold = condition.RefinementThreshold;
        _minimumCrossMagnitude = condition.MinimumCrossMagnitude;
        if (condition.RequiresRefinement)
        {
            // Poor conditioning affects both the weights and the bound
            // used to screen queries. A mean exceeding that bound can itself
            // be a symptom of the error.
            _forceMeanRefinement = TensorPrimitives.MaxMagnitude<double>(targets) != 0;
        }
        else if (factor.Order > 1 && (halfQuadratic > 0 || TensorPrimitives.MaxMagnitude<double>(targets) != 0))
        {
            // The norm of L⁻¹y is sqrt(2 * halfQuadratic). Take square roots
            // before multiplying to keep the bound finite at extreme scales.
            _meanThreshold = Math.Sqrt(Math.Max(halfQuadratic, double.Epsilon)) * Math.Sqrt(2) * _refinementThreshold;
        }

        LogMarginalLikelihood = logMarginalLikelihood;
        if (Kernel.TryGetAffineParameters(out var linear, out var constant))
        {
            _constant = linear == 0;
            if (!_constant)
            {
                _affine = new AffinePosterior(training, featureCount, factor, linear, constant, NoiseVariance);
            }
        }
    }

    /// <summary>Latent covariance function used for the fit.</summary>
    public Kernel Kernel { get; }

    /// <summary>Variance of independent noise in each observation.</summary>
    public double NoiseVariance { get; }

    /// <summary>Natural log probability density of the training responses under the fixed parameters.</summary>
    public double LogMarginalLikelihood { get; }

    internal TrainingCovariances Covariances => _covariances;

    /// <summary>Returns the mean and variance of the latent function at each query row.</summary>
    public GaussianMarginals PredictLatent(Tensor<double> features) => PredictMarginals(features, 0);

    /// <summary>Returns the mean and variance for a new noisy observation at each query row.</summary>
    public GaussianMarginals PredictObservations(Tensor<double> features) => PredictMarginals(features, NoiseVariance);

    /// <summary>
    /// Returns latent means and their full symmetric covariance in query order.
    /// The covariance may be singular, for example when query rows repeat.
    /// </summary>
    public JointGaussianPrediction PredictJointLatent(Tensor<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        var queries = features.AsReadOnlyTensorSpan();
        var count = ValidateFeatures(queries);
        var n = _factor.Order;
        var square = checked(count * count);
        var rectangle = checked(count * n);
        if (square > Array.MaxLength || rectangle > Array.MaxLength)
        {
            throw new OverflowException("A joint prediction matrix exceeds the maximum array length.");
        }

        var means = new double[count];
        var covariance = new double[square];
        Kernel.Symmetric(queries, covariance);
        var solved = new double[rectangle];
        Span<CrossRefinement> refine = count <= 64 ? stackalloc CrossRefinement[count] : new CrossRefinement[count];
        PredictBlock(queries, means, solved, refine, covariance, count + 1);
        var clamped = 0;
        // Cache only within this prediction. A query can occur in many pairs.
        var projections = _affine is null
            ? new ProjectionCache(null, new KernelProjection[count])
            : new ProjectionCache(new ExactProductSum[count][], null);
        var projectionNorms = new double[count];
        for (var i = 0; i < count; i++)
        {
            var row = solved.AsSpan(i * n, n);
            var diagonal = i * count + i;
            covariance[diagonal] = LatentVariance(queries, i, covariance[diagonal], row,
                refine[i] == CrossRefinement.Projection, ref clamped, out var reduction, projections);
            projectionNorms[i] = ProjectionNorm(row, reduction);
        }

        for (var i = 0; i < count; i++)
        {
            var row = solved.AsSpan(i * n, n);
            for (var j = i + 1; j < count; j++)
            {
                // A function value with zero posterior variance is deterministic.
                var value = covariance[i * count + i] == 0 || covariance[j * count + j] == 0
                    ? 0 : PosteriorCovariance(queries, i, j, covariance[i * count + j],
                        TensorPrimitives.Dot(row, solved.AsSpan(j * n, n)), projections,
                        refine[i] == CrossRefinement.Projection || refine[j] == CrossRefinement.Projection,
                        projectionNorms[i] * projectionNorms[j],
                        Math.Sqrt(covariance[i * count + i]) * Math.Sqrt(covariance[j * count + j]));
                covariance[i * count + j] = covariance[j * count + i] = value;
            }
        }

        return new JointGaussianPrediction(means, covariance, clamped);
    }

    /// <inheritdoc/>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        PredictBlocks(features, destination, default, 0);
    }

    private GaussianMarginals PredictMarginals(Tensor<double> features, double queryNoise)
    {
        ArgumentNullException.ThrowIfNull(features);
        var queries = features.AsReadOnlyTensorSpan();
        var count = ValidateFeatures(queries);
        var means = new double[count];
        var variances = new double[count];
        Kernel.Diagonal(queries, variances);
        var clamped = PredictBlocks(queries, means, variances, queryNoise);
        return new GaussianMarginals(means, variances, clamped);
    }

    private int PredictBlocks(in ReadOnlyTensorSpan<double> queries, Span<double> means,
        Span<double> variances, double queryNoise)
    {
        var n = _factor.Order;
        var blockSize = Math.Min(64, means.Length);
        Span<CrossRefinement> refine = stackalloc CrossRefinement[blockSize];
        var workspace = ArrayPool<double>.Shared.Rent(checked(n * blockSize));
        var clamped = 0;
        try
        {
            for (var start = 0; start < means.Length;)
            {
                var count = Math.Min(blockSize, means.Length - start);
                var block = queries.Slice([start..(start + count), 0..]);
                PredictBlock(block, means.Slice(start, count), workspace.AsSpan(0, count * n), refine[..count],
                    variances.IsEmpty ? default : variances.Slice(start, count));
                if (!variances.IsEmpty)
                {
                    for (var i = 0; i < count; i++)
                    {
                        var row = workspace.AsSpan(i * n, n);
                        var variance = LatentVariance(block, i, variances[start + i], row,
                            refine[i] == CrossRefinement.Projection, ref clamped, out _);
                        var total = variance + queryNoise;
                        if (queryNoise > 0 && total >= double.MaxValue / 2)
                        {
                            // Rounding the latent variance before adding noise can
                            // move the observation to either side of overflow.
                            total = KernelProjection.RefineCovariance(Kernel, new(_training, [n, FeatureCount]),
                                _covariances, _factor, NoiseVariance, block, i, i, queryNoise);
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

        return clamped;
    }

    // Store K(query, training) so each right-hand side is contiguous and can be solved in place.
    private void PredictBlock(in ReadOnlyTensorSpan<double> queries, Span<double> means, Span<double> cross,
        Span<CrossRefinement> refine, ReadOnlySpan<double> prior, int diagonalStride = 1)
    {
        var n = _factor.Order;
        var training = new ReadOnlyTensorSpan<double>(_training, [n, FeatureCount]);
        Kernel.CrossForPrediction(queries, training, _weights, cross, means, refine, prior.IsEmpty, _minimumCrossMagnitude);
        if (!prior.IsEmpty)
        {
            ProjectBlock(cross, refine);
        }

        for (var i = 0; i < means.Length; i++)
        {
            var row = cross.Slice(i * n, n);
            if (refine[i] != CrossRefinement.None || NeedsMeanRefinement(queries, i, means[i], prior, diagonalStride, row))
            {
                // Rebuild the cross terms from the original features. A flagged
                // mean-only row can contain an unrepresentable covariance.
                means[i] = CheckResult(KernelProjection.RefineMean(Kernel, training, _covariances, _factor,
                    NoiseVariance, queries, i, _targets, _targetNormPower));
            }
        }
    }

    private void ProjectBlock(Span<double> cross, Span<CrossRefinement> refine)
    {
        var n = _factor.Order;
        var count = refine.Length;
        Span<bool> underflowed = count <= 64 ? stackalloc bool[count] : new bool[count];
        if (count == 1)
        {
            // This solve sums in the same order as the batched one.
            _factor.SolveLower(cross, cross, out underflowed[0]);
        }
        else
        {
            // View the contiguous query rows as columns without copying or transposing them.
            // With one training point this is already a dense row of query values.
            var columns = n == 1
                ? new TensorSpan<double>(cross, [1, count])
                : new TensorSpan<double>(cross, [n, count], [1, n]);
            _factor.SolveLowerMany(columns, underflowed);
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
        return Math.Abs(TensorPrimitives.MaxMagnitude(row)) < GaussianProcessCondition.MinimumProjectionMagnitude;
    }

    private bool NeedsMeanRefinement(in ReadOnlyTensorSpan<double> queries, int row, double mean,
        ReadOnlySpan<double> prior, int diagonalStride, Span<double> workspace)
    {
        // Even an exact dot product uses rounded training weights. Close to
        // overflow, let the original observations decide whether the mean fits.
        if (Math.Abs(mean) >= double.MaxValue / 2)
        {
            return true;
        }

        if (_meanThreshold == 0)
        {
            return _forceMeanRefinement;
        }

        // The dot product alone cannot detect a weight rounded away from zero.
        // Bound |bᵀA⁻¹y| by sqrt(k(q,q)) ||L⁻¹y||, independently of the weights.
        // For mean-only queries an overflowing prior need not imply an infinite mean.
        var variance = prior.IsEmpty ? Kernel.Evaluate(queries, row, queries, row) : prior[row * diagonalStride];
        if (!double.IsFinite(variance))
        {
            return true;
        }

        if (Math.Abs(mean) > _meanThreshold * Math.Sqrt(Math.Max(variance, double.Epsilon)))
        {
            return false;
        }

        // The query may simply be far from all training points. Tighten the
        // bound to ||L⁻¹b|| ||L⁻¹y|| before paying for exact kernel evaluations.
        // Marginal and joint predictions already have this projection.
        if (prior.IsEmpty)
        {
            _factor.SolveLower(workspace, workspace, out var underflowed);
            if (underflowed && NeedsProjectionRefinement(workspace))
            {
                return true;
            }
        }

        var norm = ProjectionNorm(workspace, TensorPrimitives.Dot(workspace, workspace));
        return norm > 0 && Math.Abs(mean) <= _meanThreshold * norm;
    }

    private static double ProjectionNorm(ReadOnlySpan<double> row, double squaredNorm)
    {
        if (double.IsNormal(squaredNorm))
        {
            return Math.Sqrt(squaredNorm);
        }

        // The norm itself may be representable even when its square is not.
        var largest = Math.Abs(TensorPrimitives.MaxMagnitude(row));
        if (largest == 0)
        {
            return 0;
        }

        double sum = 0;
        foreach (var value in row)
        {
            var scaled = value / largest;
            sum = Math.FusedMultiplyAdd(scaled, scaled, sum);
        }

        return largest * Math.Sqrt(sum);
    }

    private double PosteriorCovariance(in ReadOnlyTensorSpan<double> queries, int i, int j, double prior,
        double reduction, ProjectionCache projections, bool refine, double projectionBound = 0, double posteriorBound = 0)
    {
        var residual = prior - reduction;
        // Errors in the triangular solves can rotate nearly orthogonal projections.
        // Even the sum of absolute pairwise products can then be misleadingly small.
        var magnitude = Math.Max(projectionBound, Math.Max(Math.Abs(prior), Math.Abs(reduction)));
        // The training condition determines how much cancellation we can afford.
        // A small pivot or correlation eigenvalue can affect even a large residual.
        if (!refine && _refinementThreshold < 1 && double.IsFinite(residual) && !double.IsSubnormal(prior)
            && (magnitude == 0 || Math.Abs(residual) > magnitude * _refinementThreshold))
        {
            return residual;
        }

        double refined;
        if (_affine is not null)
        {
            refined = _affine.Covariance(queries, i, j, projections.Affine);
        }
        else
        {
            var first = Project(queries, i, projections.General);
            var second = i == j ? first : Project(queries, j, projections.General);
            var exactPrior = Kernel.ExactCovariance(queries, i, queries, j);
            refined = first.InnerProduct(exactPrior, second).GetSum();
        }

        // The remaining features can themselves be nearly orthogonal. Only
        // after projection can we compare this term to their joint scale.
        if (i != j && Math.Abs(refined) <= Math.ScaleB(posteriorBound, -26))
        {
            refined = KernelProjection.RefineCovariance(Kernel, new(_training, [_factor.Order, FeatureCount]),
                _covariances, _factor, NoiseVariance, queries, i, j);
        }

        return CheckResult(refined);
    }

    private KernelProjection Project(in ReadOnlyTensorSpan<double> queries, int row, KernelProjection?[]? cache)
    {
        if (cache?[row] is { } cached)
        {
            return cached;
        }

        var projection = new KernelProjection(Kernel, new(_training, [_factor.Order, FeatureCount]), _covariances,
            _factor, NoiseVariance, queries, row);
        if (cache is not null)
        {
            cache[row] = projection;
        }

        return projection;
    }

    private double LatentVariance(in ReadOnlyTensorSpan<double> queries, int index, double prior,
        ReadOnlySpan<double> solved, bool refine, ref int clamped, out double reduction, ProjectionCache projections = default)
    {
        reduction = TensorPrimitives.Dot(solved, solved);
        if (NoiseVariance == 0)
        {
            if (_constant)
            {
                // A single observation determines the function everywhere.
                // Preserve the diagnostic for a negative rounded residual.
                if (Kernel.CovarianceResidual(queries, index, index, solved, solved) < 0)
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

        var variance = PosteriorCovariance(queries, index, index, prior, reduction, projections, refine);
        if (variance >= 0)
        {
            return variance;
        }

        // The prior remains finite even when the squared norm rounds to infinity.
        // A subnormal prior (including one rounded to zero) has spacing double.Epsilon.
        var tolerance = prior == 0
            ? 32.0 * solved.Length * double.Epsilon
            : GaussianProcess.RelativeTolerance(solved.Length, prior) * prior;
        if (-variance > tolerance)
        {
            throw new InvalidOperationException("The posterior variance is significantly negative.");
        }

        clamped++;
        return 0;
    }

    private bool IsTrainingRow(in ReadOnlyTensorSpan<double> queries, int row)
    {
        for (var i = 0; i < _training.Length; i += FeatureCount)
        {
            var j = 0;
            while (j < FeatureCount && _training[i + j] == queries[row, j])
            {
                j++;
            }

            if (j == FeatureCount)
            {
                return true;
            }
        }

        return false;
    }

    private static double CheckResult(double value) => double.IsFinite(value)
        ? value : throw new OverflowException("The prediction exceeded the range of double precision.");
}

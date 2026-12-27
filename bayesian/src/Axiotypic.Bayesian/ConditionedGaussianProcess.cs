// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Bayesian;

/// <summary>Exact Gaussian conditioning with a cached training factor and residual solution.</summary>
/// <remarks>Rasmussen and Williams (2006), Gaussian Processes for Machine Learning, algorithm 2.1.</remarks>
public sealed class ConditionedGaussianProcess
{
    private readonly double[] _inputs;
    private readonly double[] _lower;
    private readonly double[] _alpha;
    private readonly double _mean;

    internal ConditionedGaussianProcess(ReadOnlySpan<double> inputs, ReadOnlySpan<double> residual,
        StationaryCovariance covariance, double noiseVariance, double jitter, double mean)
    {
        if (inputs.IsEmpty || inputs.Length != residual.Length || !VectorKernels.AllFinite(inputs) ||
            !VectorKernels.AllFinite(residual))
        {
            throw new ArgumentException("Supply finite inputs and residuals with one value per training row.");
        }

        if (!(noiseVariance >= 0) || !double.IsFinite(noiseVariance))
        {
            throw new ArgumentOutOfRangeException(nameof(noiseVariance));
        }

        if (!(jitter >= 0) || !double.IsFinite(jitter))
        {
            throw new ArgumentOutOfRangeException(nameof(jitter));
        }

        _inputs = inputs.ToArray();
        _mean = mean;
        NoiseVariance = noiseVariance;
        Jitter = jitter;
        Covariance = covariance;
        var n = inputs.Length;
        if (noiseVariance + jitter == 0 && CurveInputs.HasRepeats(_inputs))
        {
            throw new ArgumentException("Repeated training inputs require observation noise or explicit jitter.", nameof(inputs));
        }

        _lower = new double[checked(n * n)];
        if (!GaussianProcessFactor.TryFactor(inputs, covariance.Kernel, covariance.LengthScale,
            covariance.Variance, noiseVariance + jitter, _lower))
        {
            throw new InvalidOperationException("The training covariance is not positive definite. Check the kernel or supply jitter.");
        }

        _alpha = new double[n];
        GaussianProcessFactor.SolveLower(_lower, residual, _alpha);
        LogMarginalLikelihood = GaussianProcessFactor.LogLikelihood(_lower, _alpha);
        GaussianProcessFactor.SolveTranspose(_lower, _alpha);
        if (!double.IsFinite(LogMarginalLikelihood) || !VectorKernels.AllFinite(_alpha))
        {
            throw new ArithmeticException("The Gaussian process training solution is not finite.");
        }
    }

    /// <summary>Gets the latent kernel, excluding observation noise and jitter.</summary>
    public StationaryCovariance Covariance { get; }
    /// <summary>Gets the independent observation variance.</summary>
    public double NoiseVariance { get; }
    /// <summary>Gets the fixed training diagonal adjustment.</summary>
    public double Jitter { get; }
    /// <summary>Gets the joint log density including the Gaussian normalization.</summary>
    public double LogMarginalLikelihood { get; }

    /// <summary>Computes only conditional means, without a covariance solve.</summary>
    public double[] Predict(ReadOnlySpan<double> query)
    {
        CheckQuery(query);
        var means = new double[query.Length];
        var cross = new double[_inputs.Length];
        for (var j = 0; j < query.Length; j++)
        {
            means[j] = MeanAt(query[j], _mean, cross);
        }

        return means;
    }

    /// <summary>Computes latent means and marginal variances in query order.</summary>
    public GaussianProcessPrediction PredictLatent(ReadOnlySpan<double> query) => PredictCore(query, false, false);

    /// <summary>Computes marginal moments of future noisy observations.</summary>
    public GaussianProcessPrediction PredictObservations(ReadOnlySpan<double> query) => PredictCore(query, false, true);

    /// <summary>Computes the joint covariance of the latent curve at all query points.</summary>
    public GaussianProcessPrediction PredictJointLatent(ReadOnlySpan<double> query) => PredictCore(query, true, false);

    /// <summary>Computes the joint covariance including independent noise on the diagonal.</summary>
    public GaussianProcessPrediction PredictJointObservations(ReadOnlySpan<double> query) => PredictCore(query, true, true);

    /// <summary>Computes conditional means at query points of any number type.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">A value is missing, not finite or out of range for a double.</exception>
    [OverloadResolutionPriority(-1)]
    public double[] Predict<T>(ReadOnlySpan<T> query) where T : struct, INumberBase<T> =>
        Predict(NumericValues.Query(query));

    /// <summary>Computes latent means and marginal variances at query points of any number type.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">A value is missing, not finite or out of range for a double.</exception>
    [OverloadResolutionPriority(-1)]
    public GaussianProcessPrediction PredictLatent<T>(ReadOnlySpan<T> query) where T : struct, INumberBase<T> =>
        PredictLatent(NumericValues.Query(query));

    /// <summary>Computes marginal moments of future noisy observations at query points of any number type.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">A value is missing, not finite or out of range for a double.</exception>
    [OverloadResolutionPriority(-1)]
    public GaussianProcessPrediction PredictObservations<T>(ReadOnlySpan<T> query) where T : struct, INumberBase<T> =>
        PredictObservations(NumericValues.Query(query));

    /// <summary>Computes the joint covariance of the latent curve at query points of any number type.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">A value is missing, not finite or out of range for a double.</exception>
    [OverloadResolutionPriority(-1)]
    public GaussianProcessPrediction PredictJointLatent<T>(ReadOnlySpan<T> query) where T : struct, INumberBase<T> =>
        PredictJointLatent(NumericValues.Query(query));

    /// <summary>Computes the joint covariance including independent noise at query points of any number type.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">A value is missing, not finite or out of range for a double.</exception>
    [OverloadResolutionPriority(-1)]
    public GaussianProcessPrediction PredictJointObservations<T>(ReadOnlySpan<T> query) where T : struct, INumberBase<T> =>
        PredictJointObservations(NumericValues.Query(query));

    internal GaussianProcessPrediction PredictCore(ReadOnlySpan<double> query, bool joint, bool observations,
        ReadOnlySpan<double> queryMean = default)
    {
        CheckQuery(query);
        var n = _inputs.Length;
        var q = query.Length;
        var matrix = joint ? new double[checked(q * q)] : null;
        var means = new double[q];
        var variances = new double[q];
        var known = new bool[joint ? q : 0];
        var columns = new double[joint ? checked(n * q) : n];
        var rounding = n * (Math.BitIncrement(1.0) - 1) * Covariance.Variance;
        var baseTolerance = 32 * rounding;
        var jointTolerance = 0.0;
        var adjustment = NoiseVariance + Jitter;
        var root = Math.Sqrt(adjustment);
        var useTraining = adjustment > 0 && adjustment < Covariance.Variance;
        int[]? training = null;

        bool[]? matching = null;
        double[]? weights = null;
        var clamped = 0;
        for (var i = 0; i < q; i++)
        {
            var column = columns.AsSpan(joint ? i * n : 0, n);
            var mean = queryMean.IsEmpty ? _mean : queryMean[queryMean.Length == 1 ? 0 : i];
            means[i] = MeanAt(query[i], mean, column);
            var row = useTraining ? _inputs.AsSpan().IndexOf(query[i]) : -1;
            var share = 1.0;
            bool[]? group = null;
            double variance;
            if (row >= 0)
            {
                // With A = K + dI = LL' and b averaging all rows at this input, k = Ab - db.
                // Store u = sqrt(d) L^-1 b. The variance d (b'b - u'u) avoids subtracting two
                // numbers close to the kernel variance, even when V + d rounds to V.
                if (column.Count(Covariance.Variance) > 1)
                {
                    group = matching ??= new bool[n];
                    (row, share) = MatchingRows(query[i], column, group);
                }

                SolveTrainingColumn(row, group, root * share, column);
                var weight = share - TensorPrimitives.Dot<double>(column[row..], column[row..]);
                variance = adjustment * weight;
                // At most n measurements of this value contribute precision n / d. If cancellation
                // violates that bound, evaluate the equivalent sqrt(d) u' L^-1 k directly.
                if (weight < 1 / (n + adjustment / Covariance.Variance))
                {
                    weights ??= new double[n];
                    FillCross(query[i], weights);
                    GaussianProcessFactor.SolveLower(_lower, weights, weights);
                    variance = root * TensorPrimitives.Dot<double>(column, weights);
                }
            }
            else
            {
                GaussianProcessFactor.SolveLower(_lower, column, column);
                variance = Covariance.Variance - TensorPrimitives.Dot<double>(column, column);
            }

            var tolerance = baseTolerance;
            if (joint || variance < -tolerance)
            {
                // The conditional covariance is a Schur complement. A perturbation E to
                // the joint kernel contributes [-w, 1]' E [-w, 1] to first order, where
                // w = A^-1 k. Bound it using the actual interpolation weights at this query.
                weights ??= new double[n];
                column.CopyTo(weights);
                GaussianProcessFactor.SolveTranspose(_lower, weights);
                var sensitivity = 1.0;
                if (row < 0)
                {
                    foreach (var weight in weights)
                    {
                        sensitivity += Math.Abs(weight);
                    }
                }
                else
                {
                    // For a training column w = b - sqrt(d) L^-T u.
                    for (var j = 0; j < weights.Length; j++)
                    {
                        var weight = (j == row || group?[j] == true ? share : 0) - root * weights[j];
                        sensitivity += Math.Abs(weight);
                    }
                }

                tolerance = Math.Max(tolerance, rounding * sensitivity * sensitivity);
                if (!double.IsFinite(tolerance))
                {
                    throw new ArithmeticException("The interpolation weights are ill-conditioned. Supply explicit jitter.");
                }

                jointTolerance = Math.Max(jointTolerance, tolerance);
            }

            if (!(variance >= -tolerance))
            {
                throw new ArithmeticException("The conditional variance is negative beyond rounding precision.");
            }

            if (variance < 0)
            {
                variance = 0;
                clamped++;
            }

            if (NoiseVariance == 0 && Jitter == 0 && _inputs.AsSpan().Contains(query[i]))
            {
                variance = 0;
            }

            if (joint)
            {
                // Independent observation noise never contributes to an off-diagonal covariance.
                known[i] = variance == 0;
            }

            variances[i] = variance + (observations ? NoiseVariance : 0);
            if (!double.IsFinite(variances[i]))
            {
                throw new OverflowException("The predictive variance is not finite.");
            }

            if (matrix is not null)
            {
                // Only mixed or training queries need row indices. Zero denotes an ordinary column.
                if (row >= 0)
                {
                    training ??= new int[q];
                    training[i] = row + 1;
                }

                matrix[i * q + i] = variances[i];
                for (var j = 0; j < i; j++)
                {
                    double value;
                    var other = training is null ? -1 : training[j] - 1;
                    if (query[i] == query[j] || (row >= 0 && row == other))
                    {
                        value = variance;
                    }
                    else if (known[i] || known[j])
                    {
                        value = 0;
                    }
                    else
                    {
                        // Distinct training points have disjoint b vectors. The mixed case pairs
                        // one training column u with an ordinary column L^-1 k.
                        var dot = TensorPrimitives.Dot<double>(column, columns.AsSpan(j * n, n));
                        value = row >= 0 && other >= 0 ? -adjustment * dot
                            : row >= 0 || other >= 0 ? root * dot
                            : Covariance.EvaluateFinite(query[i], query[j]) - dot;
                    }

                    matrix[i * q + j] = matrix[j * q + i] = value;
                }
            }
        }

        return new GaussianProcessPrediction(means, variances, matrix, clamped, jointTolerance);
    }

    private (int First, double Share) MatchingRows(double input, ReadOnlySpan<double> cross, Span<bool> group)
    {
        // Nearby inputs can have correlation one after rounding. Average their rows only
        // if the entire kernel columns agree, so K b still equals the query column.
        for (var i = 0; i < group.Length; i++)
        {
            group[i] = _inputs[i] == input;
            if (!group[i] && cross[i] == Covariance.Variance)
            {
                var j = 0;
                while (j < cross.Length && Covariance.EvaluateFinite(_inputs[i], _inputs[j]) == cross[j])
                {
                    j++;
                }

                group[i] = j == cross.Length;
            }
        }

        return (group.IndexOf(true), 1.0 / group.Count(true));
    }

    private void SolveTrainingColumn(int row, bool[]? group, double entry, Span<double> column)
    {
        // The first nonzero of b is at row, so only the trailing triangle needs a solve.
        var n = _inputs.Length;
        column[..row].Clear();
        for (var i = row; i < n; i++)
        {
            var right = i == row || group?[i] == true ? entry : 0;
            var product = TensorPrimitives.Dot<double>(_lower.AsSpan(i * n + row, i - row), column[row..i]);
            column[i] = (right - product) / _lower[i * n + i];
        }
    }

    private void FillCross(double input, Span<double> cross)
    {
        for (var i = 0; i < _inputs.Length; i++)
        {
            cross[i] = Covariance.EvaluateFinite(input, _inputs[i]);
        }
    }

    private double MeanAt(double input, double mean, Span<double> cross)
    {
        FillCross(input, cross);
        var prediction = mean + TensorPrimitives.Dot<double>(cross, _alpha);
        return double.IsFinite(prediction) ? prediction : throw new OverflowException("The predictive mean is not finite.");
    }

    private static void CheckQuery(ReadOnlySpan<double> query)
    {
        if (query.IsEmpty || !VectorKernels.AllFinite(query))
        {
            throw new ArgumentException("Supply one or more finite query points.", nameof(query));
        }
    }
}

/// <summary>Conditional moments in query order, optionally including the full joint covariance.</summary>
public sealed class GaussianProcessPrediction
{
    private readonly double[] _mean;
    private readonly double[] _variance;
    private readonly double[]? _covariance;
    private readonly double _negativeTolerance;

    internal GaussianProcessPrediction(double[] mean, double[] variance, double[]? covariance, int clamped, double tolerance)
        => (_mean, _variance, _covariance, ClampedVariances, _negativeTolerance) = (mean, variance, covariance, clamped, tolerance);

    /// <summary>Gets the conditional mean at each point.</summary>
    public ReadOnlySpan<double> Mean => _mean;
    /// <summary>Gets the marginal variance at each point.</summary>
    public ReadOnlySpan<double> Variance => _variance;
    /// <summary>Gets the number of small negative marginal variances rounded to zero.</summary>
    public int ClampedVariances { get; }
    /// <summary>True for a joint prediction, which supports both <see cref="Covariance"/> and <see cref="Sample"/>.</summary>
    /// <remarks>Request <c>PredictJointLatent</c> or <c>PredictJointObservations</c> for a joint prediction.</remarks>
    public bool HasCovariance => _covariance is not null;
    /// <summary>Gets the symmetric [query, query] covariance for a joint request.</summary>
    /// <exception cref="InvalidOperationException"><see cref="HasCovariance"/> is false.</exception>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance ??
        throw new InvalidOperationException("Request joint predictions to obtain a covariance."), [_mean.Length, _mean.Length]);

    /// <summary>Samples one correlated curve or observation vector from a joint prediction.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="HasCovariance"/> is false.</exception>
    /// <exception cref="ArithmeticException">The predictive covariance is indefinite beyond rounding error.</exception>
    public double[] Sample(IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (_covariance is null)
        {
            throw new InvalidOperationException("Request joint predictions to draw a correlated sample.");
        }

        // Pivoted Cholesky handles repeated queries and noiseless interpolation.
        // The training error bound applies only to negative roundoff. Compare each positive pivot with
        // its own original variance, so a distant query cannot suppress variation near the training data.
        var n = _mean.Length;
        var relativeCutoff = 32 * n * (Math.BitIncrement(1.0) - 1);
        var result = (double[])_mean.Clone();
        var residual = (double[])_covariance.Clone();
        var column = new double[n];
        var active = new bool[n];
        for (var k = 0; k < n; k++)
        {
            var pivot = -1;
            var diagonal = 0.0;
            for (var i = 0; i < n; i++)
            {
                var remaining = residual[i * n + i];
                if (!double.IsFinite(remaining) || remaining < -_negativeTolerance)
                {
                    throw new ArithmeticException("The predictive covariance is indefinite.");
                }

                if (remaining > diagonal && remaining > relativeCutoff * _variance[i])
                {
                    pivot = i;
                    diagonal = remaining;
                }
            }

            if (pivot < 0)
            {
                break;
            }

            var root = Math.Sqrt(diagonal);
            var innovation = NormalDistribution.Standard.Sample(rng);
            for (var i = 0; i < n; i++)
            {
                column[i] = active[i] ? 0 : residual[i * n + pivot] / root;
                result[i] += column[i] * innovation;
            }

            // The matrix stays symmetric, so each row takes its own multiple of the column. A finished point has zeros
            // in its row and its column, and they stay zero.
            active[pivot] = true;
            for (var i = 0; i < n; i++)
            {
                var row = residual.AsSpan(i * n, n);
                if (active[i])
                {
                    row.Clear();
                    continue;
                }

                var factor = -column[i];
                VectorKernels.AccumulateProduct(row, column, new ReadOnlySpan<double>(in factor));
                row[pivot] = 0;
            }
        }

        return result;
    }
}

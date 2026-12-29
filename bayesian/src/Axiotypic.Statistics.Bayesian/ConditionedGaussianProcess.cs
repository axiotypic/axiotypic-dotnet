// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A Gaussian process updated with measurements, ready to predict at new inputs.</summary>
/// <remarks>
/// A latent prediction describes the underlying curve. An observation prediction has the same mean and adds
/// <see cref="NoiseVariance"/> to the variance at each point. <see cref="Jitter"/> applies only during training.
/// Choose a joint prediction to find how values at different inputs vary together or to sample a whole curve.
/// The training matrix is factored once and reused for every prediction. See Rasmussen and Williams (2006),
/// Gaussian Processes for Machine Learning, algorithm 2.1.
/// </remarks>
public sealed class ConditionedGaussianProcess
{
    private readonly double[] _inputs;
    private readonly double[] _lower;
    private readonly double[] _alpha;
    private readonly double _mean;

    internal ConditionedGaussianProcess(ReadOnlySpan<double> inputs, ReadOnlySpan<double> residual,
        StationaryCovariance covariance, double noiseVariance, double jitter, double mean)
    {
        if (inputs.IsEmpty || inputs.Length != residual.Length || !Numerics.VectorKernels.AllFinite(inputs) ||
            !Numerics.VectorKernels.AllFinite(residual))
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
        if (!double.IsFinite(LogMarginalLikelihood) || !Numerics.VectorKernels.AllFinite(_alpha))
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
    /// <summary>Gets the log density of the training observations after averaging over the unknown curve.</summary>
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
                var weight = share - PinnedPrimitives.Dot(column[row..], column[row..]);
                variance = adjustment * weight;
                // At most n measurements of this value contribute precision n / d. If cancellation
                // violates that bound, evaluate the equivalent sqrt(d) u' L^-1 k directly.
                if (weight < 1 / (n + adjustment / Covariance.Variance))
                {
                    weights ??= new double[n];
                    FillCross(query[i], weights);
                    GaussianProcessFactor.SolveLower(_lower, weights, weights);
                    variance = root * PinnedPrimitives.Dot(column, weights);
                }
            }
            else
            {
                GaussianProcessFactor.SolveLower(_lower, column, column);
                variance = Covariance.Variance - PinnedPrimitives.Dot(column, column);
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
                        var dot = PinnedPrimitives.Dot(column, columns.AsSpan(j * n, n));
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
            var product = PinnedPrimitives.Dot(_lower.AsSpan(i * n + row, i - row), column[row..i]);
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
        var prediction = mean + PinnedPrimitives.Dot(cross, _alpha);
        return double.IsFinite(prediction) ? prediction : throw new OverflowException("The predictive mean is not finite.");
    }

    private static void CheckQuery(ReadOnlySpan<double> query)
    {
        if (query.IsEmpty || !Numerics.VectorKernels.AllFinite(query))
        {
            throw new ArgumentException("Supply one or more finite query points.", nameof(query));
        }
    }
}

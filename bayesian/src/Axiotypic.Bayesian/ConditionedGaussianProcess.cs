// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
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
        var jointTolerance = 0.0;
        var adjustment = NoiseVariance + Jitter;
        int[]? training = null;
        var useWeights = adjustment > 0 && adjustment < Covariance.Variance;
        if (joint && useWeights)
        {
            training = new int[q];
            for (var i = 0; i < q; i++)
            {
                training[i] = _inputs.AsSpan().IndexOf(query[i]);
            }
        }

        double[]? weights = null;
        var clamped = 0;
        for (var i = 0; i < q; i++)
        {
            var column = columns.AsSpan(joint ? i * n : 0, n);
            var mean = queryMean.IsEmpty ? _mean : queryMean[queryMean.Length == 1 ? 0 : i];
            means[i] = MeanAt(query[i], mean, column);
            GaussianProcessFactor.SolveLower(_lower, column, column);
            var variance = Covariance.Variance - TensorPrimitives.Dot<double>(column, column);
            var tolerance = 32 * rounding;
            var row = useWeights ? training?[i] ?? _inputs.AsSpan().IndexOf(query[i]) : -1;
            if (joint || row >= 0 || variance < -tolerance)
            {
                // The conditional covariance is a Schur complement. A perturbation E to
                // the joint kernel contributes [-w, 1]' E [-w, 1] to first order, where
                // w = K^-1 k. Bound it using the actual interpolation weights at this query.
                weights ??= new double[n];
                column.CopyTo(weights);
                GaussianProcessFactor.SolveTranspose(_lower, weights);

                // At a training point the subtraction above can lose the entire variance. With A = K + dI and
                // w = A^-1 k, the conditional covariances with all training points are k - K w = d w.
                if (row >= 0)
                {
                    variance = adjustment * weights[row];
                }

                if (matrix is not null && training is not null)
                {
                    // Keep the entries for later queries while this column's weights are available.
                    for (var j = i + 1; j < q; j++)
                    {
                        if (training[j] >= 0)
                        {
                            matrix[j * q + i] = adjustment * weights[training[j]];
                        }
                    }
                }

                var sensitivity = 1.0;
                foreach (var weight in weights)
                {
                    sensitivity += Math.Abs(weight);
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
                // Noise makes the reported variance positive, so test the latent variance before adding it.
                known[i] = variance == 0;
            }

            variances[i] = variance + (observations ? NoiseVariance : 0);
            if (!double.IsFinite(variances[i]))
            {
                throw new OverflowException("The predictive variance is not finite.");
            }

            if (matrix is not null)
            {
                matrix[i * q + i] = variances[i];
                for (var j = 0; j < i; j++)
                {
                    var otherRow = training?[j] ?? -1;
                    double value;
                    if (query[i] == query[j])
                    {
                        value = variance;
                    }
                    else if (known[i] || known[j])
                    {
                        value = 0;
                    }
                    // When both points are in the training data, always use the same row of K. The
                    // two transpose solves can round differently, and repeated queries must agree.
                    else if (row >= 0 && (otherRow < 0 || row < otherRow))
                    {
                        value = matrix[i * q + j];
                    }
                    else if (otherRow >= 0)
                    {
                        value = adjustment * weights![otherRow];
                    }
                    else
                    {
                        value = Covariance.Evaluate(query[i], query[j]) -
                            TensorPrimitives.Dot<double>(column, columns.AsSpan(j * n, n));
                    }

                    matrix[i * q + j] = matrix[j * q + i] = value;
                }
            }
        }

        return new GaussianProcessPrediction(means, variances, matrix, clamped, jointTolerance);
    }

    private double MeanAt(double input, double mean, Span<double> cross)
    {
        for (var i = 0; i < _inputs.Length; i++)
        {
            cross[i] = Covariance.Evaluate(input, _inputs[i]);
        }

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
    /// <summary>Gets the symmetric [query, query] covariance for a joint request.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance ??
        throw new InvalidOperationException("Request joint predictions to obtain a covariance."), [_mean.Length, _mean.Length]);

    /// <summary>Samples one correlated curve or observation vector from a joint prediction.</summary>
    public double[] Sample(IRandomSource random)
    {
        ArgumentNullException.ThrowIfNull(random);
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
            var innovation = NormalDistribution.Standard.Sample(random);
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

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Conditional moments in query order, optionally including the full joint covariance.</summary>
/// <remarks>
/// The mean describes the center of the prediction at each input. Take the square
/// root of each variance for the standard deviation in the original units. To predict
/// a difference between two points, use a joint prediction. Its variance is the sum
/// of the two pointwise variances minus twice the covariance between them.
/// </remarks>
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

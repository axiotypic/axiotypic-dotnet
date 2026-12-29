// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>
/// A joint distribution over all query rows. It is a mixture of multivariate Student t distributions with the same degrees
/// of freedom, one per kernel.
/// </summary>
public sealed class JointStudentTPrediction
{
    private readonly KernelCandidate[] _candidates;
    private readonly double[][] _means;
    private readonly double[][] _covariances;
    private readonly double[] _mean;
    private readonly double[] _covariance;
    private readonly Lazy<double[]>[] _factors;

    // The means and covariances are those of each kernel, for a common variance of one.
    internal JointStudentTPrediction(double degreesOfFreedom, KernelCandidate[] candidates, double[][] means,
        double[][] covariances, int clampedVarianceCount, Action<JointPredictionStep, int>? completed,
        CancellationToken cancellationToken)
    {
        DegreesOfFreedom = degreesOfFreedom;
        ClampedVarianceCount = clampedVarianceCount;
        _candidates = candidates;
        _means = means;
        _covariances = covariances;
        _factors = Array.ConvertAll(covariances,
            covariance => new Lazy<double[]>(() => Factor(covariance, _means[0].Length)));
        cancellationToken.ThrowIfCancellationRequested();
        _mean = new double[means[0].Length];
        for (var q = 0; q < _mean.Length; q++)
        {
            if (q % UnknownScaleGaussianProcessModel.CancellationInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            _mean[q] = UnknownScaleGaussianProcessModel.Average(candidates, means, q);
            completed?.Invoke(JointPredictionStep.Mean, q + 1);
        }

        _covariance = degreesOfFreedom > 2 ? MixtureCovariance(completed, cancellationToken) : [];
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Degrees of freedom of each Student t distribution.</summary>
    public double DegreesOfFreedom { get; }

    /// <summary>Mean at each query row, averaged over the kernels.</summary>
    public ReadOnlySpan<double> Mean => _mean;

    /// <summary>Symmetric covariance indexed by pairs of query rows.</summary>
    /// <remarks>It covers the unknown variance scale and the differences between the kernels.</remarks>
    /// <exception cref="InvalidOperationException">There are two degrees of freedom or fewer, so the distribution has no
    /// covariance. Its draws and marginal quantiles remain defined.</exception>
    public ReadOnlyTensorSpan<double> Covariance => DegreesOfFreedom > 2
        ? new(_covariance, [_mean.Length, _mean.Length])
        : throw new InvalidOperationException(
            "A Student t distribution has a covariance only above two degrees of freedom.");

    /// <summary>Number of latent variances, over all kernels, rounded up to zero after a small negative round-off
    /// error.</summary>
    public int ClampedVarianceCount { get; }

    /// <summary>Draws all query rows together, any number of times.</summary>
    /// <remarks>
    /// Each draw first picks a kernel by its probability, then a common variance scale, then one normal value for each
    /// independent direction of the covariance. Queries that the covariance ties together, such as a repeated row, stay
    /// tied within rounding. The same source and state give the same draws.
    /// </remarks>
    /// <param name="count">Number of draws, at least one.</param>
    /// <param name="random">Source of random numbers. The call advances it.</param>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The count is not positive.</exception>
    /// <exception cref="OverflowException">A value is outside the range of a double, or the draws are too many for one
    /// array.</exception>
    public JointPredictionDraws Sample(int count, IRandomSource random)
    {
        ArgumentNullException.ThrowIfNull(random);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        var width = _mean.Length;
        var values = new double[checked(count * width)];
        var candidates = new int[count];
        var scales = new double[count];
        var normals = new double[width];
        var chiSquared = new ChiSquaredDistribution(DegreesOfFreedom);
        for (var draw = 0; draw < count; draw++)
        {
            var candidate = candidates[draw] = Pick(random.NextDouble());
            scales[draw] = _candidates[candidate].VarianceScale / (chiSquared.Sample(random) / DegreesOfFreedom);
            NormalDistribution.Standard.Sample(normals, random);
            var deviation = Math.Sqrt(scales[draw]);
            var factor = _factors[candidate].Value;
            for (var i = 0; i < width; i++)
            {
                var value = _means[candidate][i]
                    + deviation * PinnedPrimitives.Dot<double>(factor.AsSpan(i * width, width), normals);
                values[draw * width + i] = double.IsFinite(value) ? value
                    : throw new OverflowException("A draw exceeded the range of double precision.");
            }
        }

        return new JointPredictionDraws(values, candidates, scales);
    }

    // Skips a kernel whose probability rounded to zero.
    private int Pick(double uniform)
    {
        var last = 0;
        var cumulative = 0.0;
        for (var i = 0; i < _candidates.Length; i++)
        {
            if (_candidates[i].PosteriorMass == 0)
            {
                continue;
            }

            last = i;
            cumulative += _candidates[i].PosteriorMass;
            if (uniform < cumulative)
            {
                break;
            }
        }

        return last;
    }

    private double[] MixtureCovariance(Action<JointPredictionStep, int>? completed, CancellationToken cancellationToken)
    {
        var n = _mean.Length;
        cancellationToken.ThrowIfCancellationRequested();
        var result = new double[checked(n * n)];
        // Count the lower triangle continuously. One row can span many checks.
        var pairs = 0;
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                if (pairs % UnknownScaleGaussianProcessModel.CancellationInterval == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                result[i * n + j] = result[j * n + i] = UnknownScaleGaussianProcessModel.Covariance(DegreesOfFreedom,
                    _candidates, _means, _covariances, i * n + j, (i, _mean[i]), (j, _mean[j]));
                pairs++;
                completed?.Invoke(JointPredictionStep.Pair, pairs);
            }
        }

        return result;
    }

    // Returns F with F Fᵀ equal to the covariance, by Cholesky factorization with diagonal pivoting. The rows keep their
    // order and column k belongs to the k-th pivot. A covariance of queries can be singular, for example when rows repeat.
    // Stop when every variance that remains is within rounding of zero relative to its original value.
    private static double[] Factor(double[] covariance, int n)
    {
        var factor = new double[covariance.Length];
        var remaining = new double[n];
        for (var i = 0; i < n; i++)
        {
            remaining[i] = covariance[i * (n + 1)] > 0 ? 1 : 0;
        }

        // Works on correlations, so that queries with very different variances are treated alike.
        var deviations = new double[n];
        for (var i = 0; i < n; i++)
        {
            deviations[i] = Math.Sqrt(covariance[i * (n + 1)]);
        }

        for (var k = 0; k < n; k++)
        {
            var pivot = 0;
            for (var i = 1; i < n; i++)
            {
                pivot = remaining[i] > remaining[pivot] ? i : pivot;
            }

            if (remaining[pivot] <= GaussianProcessRegressors.RelativeTolerance(n, 1))
            {
                break;
            }

            var root = Math.Sqrt(remaining[pivot]);
            var row = factor.AsSpan(pivot * n, k);
            for (var i = 0; i < n; i++)
            {
                if (remaining[i] == 0)
                {
                    continue;
                }

                var correlation = covariance[i * n + pivot] / deviations[i] / deviations[pivot];
                var entry = i == pivot ? root
                    : (correlation - PinnedPrimitives.Dot<double>(factor.AsSpan(i * n, k), row)) / root;
                factor[i * n + k] = entry;
                remaining[i] = i == pivot ? 0 : Math.Max(0, remaining[i] - entry * entry);
            }
        }

        for (var i = 0; i < n; i++)
        {
            var line = factor.AsSpan(i * n, n);
            PinnedPrimitives.Multiply(line, deviations[i], line);
        }

        return factor;
    }
}

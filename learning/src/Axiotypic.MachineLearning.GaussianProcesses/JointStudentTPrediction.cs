// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>
/// The predictive distribution of all query rows together, with a multivariate Student t
/// component for each kernel.
/// </summary>
/// <remarks>Use a joint prediction when the answer depends on several values at once, such as
/// their difference or their maximum. Each draw uses the same kernel and variance scale for
/// every query. Separate draws for different rows would lose that dependence.</remarks>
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
        var moments = new KernelMoments(candidates, means, degreesOfFreedom);
        var averages = new KernelMoments.Mean[_mean.Length];
        for (var q = 0; q < _mean.Length; q++)
        {
            if (q % UnknownScaleGaussianProcessModel.CancellationInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            averages[q] = moments.Average(q);
            _mean[q] = averages[q].Value;
            completed?.Invoke(JointPredictionStep.Mean, q + 1);
        }

        _covariance = HasCovariance ? MixtureCovariance(moments, averages, completed, cancellationToken) : [];
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Degrees of freedom of each Student t distribution.</summary>
    public double DegreesOfFreedom { get; }

    /// <summary>Mean at each query row, averaged over the kernels.</summary>
    public ReadOnlySpan<double> Mean => _mean;

    /// <summary>True above two degrees of freedom, where <see cref="Covariance"/> is available.</summary>
    /// <remarks>Reading this property copies nothing and never throws. False does not mean that the
    /// covariance is zero. A zero in an available <see cref="Covariance"/> is a calculated value, for
    /// example for a function value that is known exactly. When this property is false, describe one
    /// query with <see cref="StudentTMarginals.Quantile"/> or <see cref="StudentTMarginals.GetInterval"/>,
    /// and several together with <see cref="Sample"/>. Use quantiles or shares of the draws. Their sample
    /// covariance need not settle as you draw more.</remarks>
    public bool HasCovariance => DegreesOfFreedom > 2;

    /// <summary>Symmetric covariance indexed by pairs of query rows.</summary>
    /// <remarks>For q queries, this q × q matrix has each query's variance on the diagonal.
    /// Entry [i, j] measures how values at queries i and j vary together. The variance of
    /// their difference is <c>C[i, i] + C[j, j] − 2 × C[i, j]</c>. These entries include
    /// uncertainty within kernels and variation between their predictions.</remarks>
    /// <exception cref="InvalidOperationException"><see cref="HasCovariance"/> is false, because the
    /// degrees of freedom are at most two.
    /// This property is unavailable even if some values are known exactly. You can still
    /// draw samples and request quantiles from <see cref="StudentTMarginals"/>.</exception>
    public ReadOnlyTensorSpan<double> Covariance => HasCovariance
        ? new(_covariance, [_mean.Length, _mean.Length])
        : throw new InvalidOperationException(
            "A Student t distribution has a covariance only above two degrees of freedom.");

    /// <summary>Number of latent variances, over all kernels, rounded up to zero after a small negative round-off
    /// error.</summary>
    public int ClampedVarianceCount { get; }

    /// <summary>Draws all query rows together, any number of times.</summary>
    /// <remarks>
    /// Each draw selects a kernel by its posterior probability, samples a common variance for
    /// that kernel and draws the query values together. Repeated inputs give the same latent
    /// value within rounding. For new measurements, positive noise variance lets their readings
    /// differ. The first draw from a kernel computes a matrix factor that later draws reuse.
    /// </remarks>
    /// <param name="count">Number of draws, at least one.</param>
    /// <param name="random">Source of random numbers. The call advances it.</param>
    /// <returns>One value per query in each draw, with the sampled kernel index and variance.</returns>
    /// <example>
    /// Estimate the probability that a second new reading exceeds the first at the same
    /// input. Both readings share a function value. Their noise is independent given the
    /// variance, so by symmetry either reading is larger about half the time.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.GaussianProcesses;
    /// using Axiotypic.Numerics.RandomNumbers;
    /// using Axiotypic.Statistics.GaussianProcesses;
    ///
    /// var x = Tensor.Create&lt;double&gt;([0], [1, 1]);
    /// var kernel = Kernels.Exponential(variance: 1, lengthScale: 1);
    /// var prior = new VarianceScalePrior(degreesOfFreedom: 4, scale: 1);
    /// var model = GaussianProcessRegressors.UnknownScale([kernel], [1], relativeNoiseVariance: 1, scale: prior)
    ///     .Fit(x, [2.0]);
    /// var queries = Tensor.Create&lt;double&gt;([0, 0], [2, 1]);
    /// var readings = model.PredictJointObservations(queries);
    /// var draws = readings.Sample(10_000, new Philox(42));
    /// int larger = 0;
    /// for (int i = 0; i &lt; draws.Count; i++)
    /// {
    ///     var pair = draws.Draw(i);
    ///     if (pair[1] &gt; pair[0])
    ///     {
    ///         larger++;
    ///     }
    /// }
    ///
    /// Console.WriteLine((double)larger / draws.Count); // About 0.5
    /// </code>
    /// </example>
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

    private double[] MixtureCovariance(in KernelMoments moments, KernelMoments.Mean[] averages,
        Action<JointPredictionStep, int>? completed, CancellationToken cancellationToken)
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

                result[i * n + j] = result[j * n + i] = moments.Covariance(_covariances, i * n + j, averages[i], averages[j]);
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

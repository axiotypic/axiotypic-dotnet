// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>
/// One predictive distribution per query row. Each kernel contributes a Student t distribution
/// or, at an exactly known value, a point mass. The weights are the posterior kernel probabilities.
/// </summary>
/// <remarks>
/// Each distribution describes one value on its own. A mixture can be asymmetric and its
/// mean can differ from its median. A fixed number of standard deviations around the mean can
/// give more or less probability than requested. Use <see cref="GetInterval"/> or <see cref="Quantile"/>
/// to find limits from the distribution itself.
/// </remarks>
public sealed class StudentTMarginals
{
    private readonly KernelCandidate[] _candidates;
    private readonly double[][] _means;
    private readonly double[][] _scales;
    private readonly double[] _mean;
    private readonly double[] _variance;
    private readonly StudentTDistribution _standard;

    // The means and variances are those of each kernel, for a common variance of one.
    internal StudentTMarginals(double degreesOfFreedom, KernelCandidate[] candidates, double[][] means,
        double[][] variances, int clampedVarianceCount)
    {
        _candidates = candidates;
        _means = means;
        _standard = new StudentTDistribution(degreesOfFreedom);
        ClampedVarianceCount = clampedVarianceCount;
        _mean = new double[means[0].Length];
        _variance = new double[_mean.Length];
        _scales = new double[means.Length][];
        for (var i = 0; i < means.Length; i++)
        {
            _scales[i] = new double[_mean.Length];
            for (var q = 0; q < _mean.Length; q++)
            {
                // The product of the two variances could leave the range of a double.
                _scales[i][q] = Math.Sqrt(candidates[i].VarianceScale) * Math.Sqrt(variances[i][q]);
            }
        }

        for (var q = 0; q < _mean.Length; q++)
        {
            _mean[q] = UnknownScaleGaussianProcessModel.Average(candidates, means, q);
            _variance[q] = degreesOfFreedom > 2
                ? UnknownScaleGaussianProcessModel.Covariance(degreesOfFreedom, candidates, means, variances, q,
                    (q, _mean[q]), (q, _mean[q]))
                : VarianceAtLowDegreesOfFreedom(q);
        }
    }

    /// <summary>Number of query rows.</summary>
    public int Count => _mean.Length;

    /// <summary>Degrees of freedom of each Student t distribution.</summary>
    public double DegreesOfFreedom => _standard.DegreesOfFreedom;

    /// <summary>Mean at each query row, averaged over the kernels.</summary>
    public ReadOnlySpan<double> Mean => _mean;

    /// <summary>Variance at each query row, including noise only for observation predictions.</summary>
    /// <remarks>
    /// Above two degrees of freedom, take the weighted average of the variances within kernels and
    /// add the weighted variance of their means. For example, two equally likely kernels with means
    /// 2 and 4 and variances 1 and 1 give mean 3 and variance 1 + 1 = 2.
    /// <para>
    /// With two degrees of freedom or fewer, the variance is positive infinity if any kernel
    /// with positive posterior probability gives positive spread. Otherwise each such kernel
    /// predicts a single value. The variance is the weighted variance of those values.
    /// For example, equal probabilities at 2 and 4 give mean 3 and variance 1.
    /// </para>
    /// </remarks>
    public ReadOnlySpan<double> Variance => _variance;

    /// <summary>Number of latent variances, over all kernels, rounded up to zero after a small negative round-off
    /// error.</summary>
    public int ClampedVarianceCount { get; }

    /// <summary>Returns the probability that the value at a query row is at most <paramref name="value"/>.</summary>
    /// <param name="query">Zero-based row index in the query matrix.</param>
    /// <param name="value">Threshold in response units. Either infinity is allowed.</param>
    /// <returns>The weighted average of the probabilities from each kernel.</returns>
    /// <remarks>Use <see cref="UpperProbability"/> for the probability of strictly exceeding the threshold.
    /// If the value is known to be 2, the cumulative probability at 2 is one.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such query row.</exception>
    /// <exception cref="ArgumentException">The value is not a number.</exception>
    public double CumulativeProbability(int query, double value)
    {
        CheckQuery(query);
        CheckNumber(value);
        return Tail(query, value, upper: false);
    }

    /// <summary>Returns the probability that the value at a query row is strictly above <paramref name="value"/>.</summary>
    /// <param name="query">Zero-based row index in the query matrix.</param>
    /// <param name="value">Threshold in response units. Either infinity is allowed.</param>
    /// <returns>The weighted average of the probabilities from each kernel.</returns>
    /// <remarks>
    /// This calculates the upper tail directly. Subtracting <see cref="CumulativeProbability"/> from one loses digits when the
    /// tail is small, and can give zero. If the value is known to be 2, the probability of exceeding 2 is zero.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such query row.</exception>
    /// <exception cref="ArgumentException">The value is not a number.</exception>
    public double UpperProbability(int query, double value)
    {
        CheckQuery(query);
        CheckNumber(value);
        return Tail(query, value, upper: true);
    }

    /// <summary>Finds a quantile of the predictive distribution at one query.</summary>
    /// <param name="query">Zero-based row index in the query matrix.</param>
    /// <param name="probability">A probability strictly between 0 and 1. Use 0.5 for the median.</param>
    /// <returns>An estimate of the smallest threshold where the cumulative probability reaches
    /// or exceeds <paramref name="probability"/>.</returns>
    /// <remarks>Find the quantile of the mixture as a whole. A weighted average of kernel
    /// quantiles generally gives a different value. The cumulative probability can jump at
    /// a value that one kernel predicts exactly.</remarks>
    /// <exception cref="OverflowException">A component quantile is outside the finite double range.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There is no such query row, or the probability is not between 0 and
    /// 1.</exception>
    public double Quantile(int query, double probability)
    {
        CheckQuery(query);
        CheckProbability(probability, nameof(probability));
        return probability > 0.5 ? Find(query, 1 - probability, upper: true) : Find(query, probability, upper: false);
    }

    /// <summary>Finds a central predictive interval for one query row.</summary>
    /// <param name="query">Zero-based row index in the query matrix.</param>
    /// <param name="level">A probability strictly between 0 and 1. Use 0.9 for a 90% interval.</param>
    /// <returns>The lower and upper quantiles. For 90% these are the 5th and 95th percentiles.</returns>
    /// <remarks>For a continuous distribution the two tails have equal probability. If a kernel
    /// puts all its probability at a single point, the interval can contain more than the requested
    /// probability. Separate 90% intervals do not guarantee 90% probability of covering every query
    /// at once.</remarks>
    /// <example>
    /// The function and the measurement error have equal prior variances. After one reading
    /// of 2 at this input, the function has mean 1. Its distribution is symmetric about 1.
    /// The updated five degrees of freedom give heavier tails than a normal distribution.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.GaussianProcesses;
    /// using Axiotypic.Statistics.GaussianProcesses;
    ///
    /// var x = Tensor.Create&lt;double&gt;([0], [1, 1]);
    /// var kernel = Kernels.Exponential(variance: 1, lengthScale: 1);
    /// var prior = new VarianceScalePrior(degreesOfFreedom: 4, scale: 1);
    /// var model = GaussianProcessRegressors.UnknownScale([kernel], [1], relativeNoiseVariance: 1, scale: prior)
    ///     .Fit(x, [2.0]);
    /// var curve = model.PredictLatent(x);
    /// double above = curve.UpperProbability(query: 0, value: 1);
    /// double median = curve.Quantile(query: 0, probability: 0.5);
    /// var (lower, upper) = curve.GetInterval(query: 0, level: 0.9);
    /// Console.WriteLine($"{above:P0} above {median:F1}"); // 50% above 1.0
    /// Console.WriteLine($"{lower:F2} to {upper:F2}"); // About -0.56 to 2.56
    /// </code>
    /// </example>
    /// <exception cref="OverflowException">A component quantile is outside the finite double range.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There is no such query row, or the level is not between 0 and
    /// 1.</exception>
    public (double Lower, double Upper) GetInterval(int query, double level)
    {
        CheckQuery(query);
        CheckProbability(level, nameof(level));
        var tail = 0.5 * (1 - level);
        return (Find(query, tail, upper: false), Find(query, tail, upper: true));
    }

    // With at most two degrees of freedom, any Student t component with positive weight
    // and positive spread gives the mixture an infinite variance.
    private double VarianceAtLowDegreesOfFreedom(int query)
    {
        var allMeansEqual = true;
        for (var i = 0; i < _candidates.Length; i++)
        {
            if (_candidates[i].PosteriorMass > 0 && _scales[i][query] > 0)
            {
                return double.PositiveInfinity;
            }

            allMeansEqual &= _means[i][query] == _means[0][query];
        }

        return allMeansEqual ? 0 : PointMassVariance(query);
    }

    // For point masses x with weights w and total weight W, the variance is
    // (W Σwx² − (Σwx)²) / W². Keep the products exact until the division.
    // Rounding the mean first can double the variance of two adjacent doubles.
    private double PointMassVariance(int query)
    {
        var total = new ExactProductSum();
        var sum = new ExactProductSum();
        var squares = new ExactProductSum();
        for (var i = 0; i < _candidates.Length; i++)
        {
            var weight = _candidates[i].PosteriorMass;
            var value = _means[i][query];
            total.AddProduct(weight, 1);
            var term = new ExactProductSum();
            term.AddProduct(weight, value);
            sum.Add(term);
            term.Multiply(value);
            squares.Add(term);
        }

        squares.Multiply(total);
        sum.Multiply(sum);
        sum.Multiply(-1);
        squares.Add(sum);
        total.Multiply(total);
        var variance = squares.GetSum(total);
        return double.IsFinite(variance) ? variance
            : throw new OverflowException("A predictive variance exceeded the range of double precision.");
    }

    // The probability of a value at most the limit, or above it.
    private double Tail(int query, double value, bool upper)
    {
        var sum = 0.0;
        for (var i = 0; i < _candidates.Length; i++)
        {
            if (_candidates[i].PosteriorMass == 0)
            {
                continue;
            }

            var (mean, scale) = (_means[i][query], _scales[i][query]);
            double tail;
            if (scale == 0)
            {
                tail = value >= mean != upper ? 1 : 0;
            }
            else
            {
                var distance = (value - mean) / scale;
                tail = upper ? _standard.UpperProbability(distance) : _standard.CumulativeProbability(distance);
            }

            sum += _candidates[i].PosteriorMass * tail;
        }

        return Math.Min(1, sum);
    }

    // The quantile of the mixture lies between those of its parts. Bisection also handles a part without uncertainty,
    // where the probability jumps. Trying those values first returns one of them exactly when it is the quantile.
    private double Find(int query, double tail, bool upper)
    {
        var distance = upper ? _standard.UpperQuantile(tail) : _standard.Quantile(tail);
        var (lower, higher) = (double.PositiveInfinity, double.NegativeInfinity);
        for (var i = 0; i < _candidates.Length; i++)
        {
            if (_candidates[i].PosteriorMass == 0)
            {
                continue;
            }

            var end = _means[i][query] + distance * _scales[i][query];
            (lower, higher) = (Math.Min(lower, end), Math.Max(higher, end));
        }

        if (!double.IsFinite(lower) || !double.IsFinite(higher))
        {
            throw new OverflowException("The quantile exceeded the range of double precision.");
        }

        for (var i = 0; i < _candidates.Length; i++)
        {
            if (_candidates[i].PosteriorMass > 0 && _scales[i][query] == 0 && _means[i][query] is var known
                && known >= lower && known < higher)
            {
                Narrow(known);
            }
        }

        // Halve the number of representable values, so even widely separated components reach
        // neighboring doubles in at most 64 steps. On each side of zero the magnitude bits are ordered.
        while (lower < higher)
        {
            if (lower < 0 && higher > 0)
            {
                Narrow(0);
                continue;
            }

            var a = BitConverter.DoubleToInt64Bits(Math.Abs(lower));
            var b = BitConverter.DoubleToInt64Bits(Math.Abs(higher));
            var magnitude = BitConverter.Int64BitsToDouble(a + (b - a) / 2);
            var middle = lower < 0 ? -magnitude : magnitude;
            if (!(middle > lower && middle < higher))
            {
                break;
            }

            Narrow(middle);
        }

        return higher;

        void Narrow(double value)
        {
            if (upper ? Tail(query, value, upper) <= tail : Tail(query, value, upper) >= tail)
            {
                higher = value;
            }
            else
            {
                lower = value;
            }
        }
    }

    private void CheckQuery(int query)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(query);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(query, _mean.Length);
    }

    private static void CheckNumber(double value)
    {
        if (double.IsNaN(value))
        {
            throw new ArgumentException("The value must be a number.", nameof(value));
        }
    }

    private static void CheckProbability(double value, string name)
    {
        if (!(value > 0 && value < 1))
        {
            throw new ArgumentOutOfRangeException(name, value, "The probability must be above 0 and below 1.");
        }
    }
}

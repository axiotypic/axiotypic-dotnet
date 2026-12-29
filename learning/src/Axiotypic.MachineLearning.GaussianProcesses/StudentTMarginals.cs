// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>
/// Univariate predictive distributions in query order. Each is a mixture of Student t distributions with the same degrees
/// of freedom, one per kernel. With one kernel it is a single Student t distribution.
/// </summary>
/// <remarks>
/// Use <see cref="GetInterval"/> or <see cref="Quantile"/> for limits. A number of standard deviations that suits a normal
/// distribution gives an interval that is too narrow.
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
                : IsKnown(q) ? 0 : double.PositiveInfinity;
        }
    }

    /// <summary>Number of query rows.</summary>
    public int Count => _mean.Length;

    /// <summary>Degrees of freedom of each Student t distribution.</summary>
    public double DegreesOfFreedom => _standard.DegreesOfFreedom;

    /// <summary>Mean at each query row, averaged over the kernels.</summary>
    public ReadOnlySpan<double> Mean => _mean;

    /// <summary>Variance at each query row, including noise only for observation predictions.</summary>
    /// <remarks>It covers the unknown variance scale and the differences between the kernels. For two degrees of freedom or
    /// fewer it is infinite, unless the value is known exactly.</remarks>
    public ReadOnlySpan<double> Variance => _variance;

    /// <summary>Number of latent variances, over all kernels, rounded up to zero after a small negative round-off
    /// error.</summary>
    public int ClampedVarianceCount { get; }

    /// <summary>Returns the probability that the value at a query row is at most <paramref name="value"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such query row.</exception>
    /// <exception cref="ArgumentException">The value is not a number.</exception>
    public double CumulativeProbability(int query, double value)
    {
        CheckQuery(query);
        if (double.IsNaN(value))
        {
            throw new ArgumentException("The value must be a number.", nameof(value));
        }

        return Tail(query, value, upper: false);
    }

    /// <summary>Returns the value that the quantity at a query row is at most with this probability.</summary>
    /// <param name="query">The query row.</param>
    /// <param name="probability">A probability above 0 and below 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such query row, or the probability is not between 0 and
    /// 1.</exception>
    public double Quantile(int query, double probability)
    {
        CheckQuery(query);
        CheckProbability(probability, nameof(probability));
        return probability > 0.5 ? Find(query, 1 - probability, upper: true) : Find(query, probability, upper: false);
    }

    /// <summary>Returns the range that holds the value at a query row with probability <paramref name="level"/>, with the
    /// same probability on each side.</summary>
    /// <param name="query">The query row.</param>
    /// <param name="level">A probability such as 0.9.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such query row, or the level is not between 0 and
    /// 1.</exception>
    public (double Lower, double Upper) GetInterval(int query, double level)
    {
        CheckQuery(query);
        CheckProbability(level, nameof(level));
        var tail = 0.5 * (1 - level);
        return (Find(query, tail, upper: false), Find(query, tail, upper: true));
    }

    // Whether every kernel gives the same value without uncertainty.
    private bool IsKnown(int query) => Array.TrueForAll(_scales, scales => scales[query] == 0);

    // The probability of a value at most the limit, or above it.
    private double Tail(int query, double value, bool upper)
    {
        var sum = 0.0;
        for (var i = 0; i < _candidates.Length; i++)
        {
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
            var end = _means[i][query] + distance * _scales[i][query];
            (lower, higher) = (Math.Min(lower, end), Math.Max(higher, end));
        }

        if (!double.IsFinite(lower) || !double.IsFinite(higher))
        {
            throw new OverflowException("The quantile exceeded the range of double precision.");
        }

        for (var i = 0; i < _candidates.Length; i++)
        {
            if (_scales[i][query] == 0 && _means[i][query] is var known && known >= lower && known < higher)
            {
                Narrow(known);
            }
        }

        // Each step halves the range. This stops at neighboring doubles, or for a quantile near zero at a tiny part of
        // the first range.
        for (var step = 0; step < 128; step++)
        {
            var middle = 0.5 * lower + 0.5 * higher;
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

    private static void CheckProbability(double value, string name)
    {
        if (!(value > 0 && value < 1))
        {
            throw new ArgumentOutOfRangeException(name, value, "The probability must be above 0 and below 1.");
        }
    }
}

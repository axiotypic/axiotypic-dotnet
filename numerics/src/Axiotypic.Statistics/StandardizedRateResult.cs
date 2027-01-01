// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>A rate from <see cref="StandardizedRate"/> and its uncertainty.</summary>
public sealed class StandardizedRateResult
{
    // The events weighted by what each adds to the rate, relative to the largest such addition of a group with an event.
    private readonly double _sum;
    private readonly double _squares;
    private readonly double _largestSeen;

    // What one event adds to the rate in the group where that is largest, with or without an event.
    private readonly double _largest;

    internal StandardizedRateResult(double sum, double squares, double largestSeen, double largest)
    {
        _sum = sum;
        _squares = squares;
        _largestSeen = largestSeen;
        _largest = largest;
    }

    /// <summary>Gets the standardized rate, per unit of population. It is 0 if no group has an event.</summary>
    public double Rate => _sum * _largestSeen;

    /// <summary>Gets the estimated standard error of the rate. It is 0 if no group has an event.</summary>
    /// <remarks>
    /// With few events, do not build an interval from this. <see cref="GetConfidenceInterval"/> allows for a distribution
    /// that is not symmetric.
    /// </remarks>
    public double StandardError => Math.Sqrt(_squares) * _largestSeen;

    /// <summary>Returns the gamma confidence interval of Fay and Feuer (1997) for the standardized rate.</summary>
    /// <remarks>
    /// With one group, this is the exact interval from <see cref="RateInterval.Exact"/>. With more, no exact interval is
    /// known. In the simulations of Fay and Feuer, this one contained the true rate at least as often as the level
    /// said. It can be much wider than necessary if the weight of a group is large for its population. For the method,
    /// see https://pubmed.ncbi.nlm.nih.gov/9131766/.
    /// With no events the lower limit is 0, and the upper limit is above 0. A limit too large for a
    /// <see cref="double"/> is infinite.
    /// To compare two standardized rates, do not rely on whether their intervals overlap. Two rates can differ clearly
    /// even if the intervals overlap a little.
    /// </remarks>
    /// <param name="level">The confidence level, such as 0.95, strictly between 0 and 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
    {
        StudentTInference.ValidateLevel(level);
        var tail = 0.5 * (1 - level);

        // Each limit is a quantile of the gamma distribution with this mean and variance. The upper one adds an event
        // in the group where that changes the rate most.
        var lower = _sum == 0 ? 0 : GetQuantile(_sum, _squares, tail, upper: false) * _largestSeen;
        var ratio = _largestSeen / _largest;
        var upper = GetQuantile((_sum * ratio) + 1, (_squares * ratio * ratio) + 1, tail, upper: true) * _largest;
        return (lower, upper);
    }

    private static double GetQuantile(double mean, double variance, double tail, bool upper)
    {
        // The counts are whole and the weights at most one, so the shape is between one and the total count plus one.
        var scale = variance / mean;
        var distribution = new GammaDistribution(mean / scale, rate: 1);
        return scale * (upper ? distribution.UpperQuantile(tail) : distribution.Quantile(tail));
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// Estimates a two-sided confidence interval for the rate of events that happen independently, from their count and a
/// known exposure. The exposure is the amount of time, people or births in which the events could happen.
/// </summary>
/// <remarks>
/// The count is assumed to have a Poisson distribution whose mean is the rate times the exposure. If the rate varies
/// between people or periods, or if one event makes another more likely, counts usually vary more than this and the
/// interval is too narrow. <see cref="CountMoments.PoissonDispersion"/> can check several counts for that.
/// If the events are successes in a fixed number of trials and are not rare, use <see cref="ProportionInterval"/>.
/// </remarks>
public static class RateInterval
{
    /// <summary>
    /// Returns the exact interval of Garwood (1936), the set of rates that neither of two one-sided Poisson tests
    /// rejects. Each test uses half of <c>1 - level</c>.
    /// </summary>
    /// <remarks>
    /// The interval contains the true rate at least as often as the level says, whatever that rate is. A count can take
    /// only whole values, so coverage cannot equal the level everywhere. It is usually higher, and the interval is then
    /// wider than it needs to be, most of all for a small count.
    /// With no events the lower limit is 0. A limit too large for a <see cref="double"/> is infinite. For the original
    /// method, see https://doi.org/10.1093/biomet/28.3-4.437.
    /// </remarks>
    /// <param name="count">The number of events.</param>
    /// <param name="exposure">
    /// The exposure, in the unit that the rate should be per. For a rate per 1,000 births, divide the births by 1,000.
    /// For limits on the expected count itself, use 1.
    /// </param>
    /// <param name="level">The confidence level, such as 0.95, strictly between 0 and 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The count is negative, the exposure is not positive and finite, or
    /// the level is not between 0 and 1.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// var interval = RateInterval.Exact(count: 3, exposure: 2000);
    /// // Three cases in 2,000 births agree with rates from about 0.31 to 4.4 per 1,000.
    /// </code>
    /// </example>
    public static (double Lower, double Upper) Exact(int count, double exposure, double level = 0.95)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (!(exposure > 0 && double.IsFinite(exposure)))
            throw new ArgumentOutOfRangeException(nameof(exposure), exposure, "The exposure must be positive and finite.");
        StudentTInference.ValidateLevel(level);

        // Poisson tail probabilities are gamma probabilities, so each limit is a quantile.
        var tail = 0.5 * (1 - level);
        var lower = count == 0 ? 0 : new GammaDistribution(count, rate: 1).Quantile(tail) / exposure;
        var upper = new GammaDistribution(count + 1.0, rate: 1).UpperQuantile(tail) / exposure;
        return (lower, upper);
    }
}

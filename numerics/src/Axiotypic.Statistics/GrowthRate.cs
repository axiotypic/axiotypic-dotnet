// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Estimates how fast a running total grows, such as the number of words that a child knows, from the gains between visits.
/// </summary>
/// <remarks>
/// <para>
/// A gain is a total less the one before it. The first total is a starting point and not a gain, because it holds
/// everything that came before the first visit. Leave it out.
/// </para>
/// <para>
/// Do not fit a line through the totals instead. Each total contains all the earlier ones, so the points are not
/// independent. The interval for the slope is then far too narrow, and more visits make it worse.
/// </para>
/// </remarks>
public static class GrowthRate
{
    /// <summary>Estimates the average gain in one unit of time.</summary>
    /// <remarks>
    /// <para>
    /// The rate is the sum of the gains divided by the sum of the times. It is an average over the whole period, so it does
    /// not show whether the growth speeds up or slows down.
    /// </para>
    /// <para>
    /// The method assumes that the gains are independent, that the rate stays the same, and that the variance of a gain is a
    /// fixed multiple of its mean. That multiple is the dispersion. For n gains k in times t and a rate r, it is the sum of
    /// (k − r t)² / (r t), divided by n − 1. It is held at 1 or more, because a few gains can look steadier than they are
    /// by chance. A Poisson count has a dispersion of 1, because its variance equals its mean.
    /// </para>
    /// <para>
    /// Apart from the lower limit on the dispersion, this is a Poisson regression with only an intercept, the log of time as
    /// an offset and an estimated dispersion. R calls it <c>glm</c> with the <c>quasipoisson</c> family. See
    /// <see href="https://doi.org/10.1007/978-1-4899-3242-6">McCullagh and Nelder (1989)</see>.
    /// </para>
    /// </remarks>
    /// <param name="gains">The gain in each period, at least two. If a total can fall, this method does not suit it.</param>
    /// <param name="times">The length of each period, in any unit. The periods must not overlap.</param>
    /// <returns>
    /// The rate for the same unit of time, and its uncertainty. If every gain is zero, the rate is zero and its uncertainty is
    /// not known, so the dispersion, the standard error and the confidence limits are NaN.
    /// </returns>
    /// <exception cref="NumericsArgumentException">The lengths differ, or there are fewer than two gains.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A gain is negative, or a time is not positive and finite.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// int[] gains = [4, 11, 2, 13, 8, 5];
    /// double[] months = [1, 1.5, 0.5, 2, 1, 1.5];
    /// var growth = GrowthRate.Estimate(gains, months);
    /// double rate = growth.Rate; // 5.73 new words a month
    /// var (lower, upper) = growth.GetConfidenceInterval();
    /// </code>
    /// </example>
    public static GrowthRateResult Estimate(ReadOnlySpan<int> gains, ReadOnlySpan<double> times)
    {
        if (gains.Length != times.Length)
        {
            throw new NumericsArgumentException("Each gain needs one time.", nameof(times));
        }

        if (gains.Length < 2)
        {
            throw new NumericsArgumentException("A growth rate needs at least two gains.", nameof(gains));
        }

        var total = 0L;
        foreach (var gain in gains)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(gain, nameof(gains));
            total += gain;
        }

        var longest = 0.0;
        foreach (var time in times)
        {
            if (!(time > 0.0 && double.IsFinite(time)))
            {
                throw new ArgumentOutOfRangeException(nameof(times), time, "Each time must be positive and finite.");
            }

            longest = Math.Max(longest, time);
        }

        // Dividing by a power of two brings the longest time close to one without rounding it, so the sum cannot overflow.
        var exponent = Math.ILogB(longest);
        var durations = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        foreach (var time in times)
        {
            durations.Add(Math.ScaleB(time, -exponent));
        }

        var scaledRate = total / durations.GetSum();
        var spread = total == 0 ? new Scaled(double.NaN, 0) : GetSpread(gains, times, exponent, scaledRate);

        return new GrowthRateResult
        {
            Rate = Math.ScaleB(scaledRate, -exponent),
            // This is √(dispersion × rate / time). The dispersion and its root can be too large for a double when the standard
            // error is not, so restore the power of two last.
            StandardError = new Scaled(
                scaledRate * spread.Value / Math.Sqrt(total), spread.Exponent - exponent).Restore(),
            Dispersion = new Scaled(spread.Value * spread.Value, 2 * spread.Exponent).Restore(),
            DegreesOfFreedom = gains.Length - 1,
        };
    }

    /// <summary>Gets the square root of the dispersion, which is at least one.</summary>
    private static Scaled GetSpread(ReadOnlySpan<int> gains, ReadOnlySpan<double> times, int exponent, double scaledRate)
    {
        var norm = new ScaledNorm();
        for (var i = 0; i < gains.Length; i++)
        {
            // The expected gain can be too small for a double, but its root cannot. An even power of two can be halved.
            var time = new Scaled(times[i], -exponent).Normalize();
            var odd = time.Exponent & 1;
            var root = new Scaled(Math.Sqrt(scaledRate * Math.ScaleB(time.Value, odd)), (time.Exponent - odd) / 2);

            // Without a gain, the residual is the root of the expected gain.
            norm.Add(gains[i] == 0
                ? root
                : new Scaled((gains[i] - scaledRate * time.Restore()) / root.Value, -root.Exponent));
        }

        var spread = new Scaled(norm.Length.Value / Math.Sqrt(gains.Length - 1), norm.Length.Exponent);
        return spread.Restore() < 1.0 ? new Scaled(1.0, 0) : spread;
    }
}

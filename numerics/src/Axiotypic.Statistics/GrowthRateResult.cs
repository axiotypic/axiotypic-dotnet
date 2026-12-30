// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The estimated growth rate of a running total and its uncertainty, from <see cref="GrowthRate"/>.</summary>
public readonly record struct GrowthRateResult
{
    /// <summary>Gets the average gain in one unit of time.</summary>
    public required double Rate { get; init; }

    /// <summary>
    /// Gets the estimated standard deviation of <see cref="Rate"/> across repeated samples with the same times. It is NaN if
    /// every gain is zero.
    /// </summary>
    public required double StandardError { get; init; }

    /// <summary>
    /// Gets the estimated ratio of the variance of a gain to its mean, and no less than 1. It is NaN if every gain is zero.
    /// </summary>
    /// <remarks>
    /// A value of 1 means that the observed spread was at or below that of Poisson counts, whose variance equals their mean. It
    /// does not show that the gains are independent or that the rate is constant, which the method assumes. A value of 3 makes
    /// the standard error √3 times as large. A value that is too large for a <see cref="double"/> is infinite, but the standard
    /// error can still be finite.
    /// </remarks>
    public required double Dispersion { get; init; }

    /// <summary>Gets the number of gains less one.</summary>
    public required int DegreesOfFreedom { get; init; }

    /// <summary>Returns a confidence interval for the true rate, from Student's t distribution.</summary>
    /// <remarks>
    /// The interval is approximate. It can be too narrow if the gains are uneven and add up to only a few, and it then tends
    /// to lie below the true rate.
    /// </remarks>
    /// <param name="level">The confidence level, such as 0.95, strictly between 0 and 1.</param>
    /// <returns>
    /// The ends of the interval. A total that never falls cannot have a negative rate, so a lower end below zero becomes zero.
    /// Both ends are NaN if every gain is zero. If the rate is too large for a <see cref="double"/>, an end that may still fit
    /// is NaN.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
    {
        var (lower, upper) = StudentTInference.GetConfidenceInterval(
            level, Rate, StandardError, DegreesOfFreedom, AlternativeHypothesis.TwoSided);
        return (Math.Max(0.0, lower), upper);
    }
}

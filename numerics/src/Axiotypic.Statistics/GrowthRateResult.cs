// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>The estimated growth rate of a running total and its uncertainty, from <see cref="GrowthRate"/>.</summary>
public readonly record struct GrowthRateResult
{
    // A limit can fit in a double when the standard error does not, so its power of two stays apart.
    private readonly Scaled _standardError;

    [SetsRequiredMembers]
    internal GrowthRateResult(double rate, Scaled standardError, double dispersion, int degreesOfFreedom)
    {
        Rate = rate;
        _standardError = Normalize(standardError);
        Dispersion = dispersion;
        DegreesOfFreedom = degreesOfFreedom;
    }

    /// <summary>Gets the average gain in one unit of time.</summary>
    public required double Rate { get; init; }

    /// <summary>
    /// Gets the estimated standard deviation of <see cref="Rate"/> across repeated samples with the same times. It is NaN if
    /// every gain is zero.
    /// </summary>
    /// <remarks>
    /// A value that is too large for a <see cref="double"/> is infinite, but the limits of a confidence interval can still be
    /// finite.
    /// </remarks>
    public required double StandardError
    {
        get => _standardError.Restore();
        init => _standardError = Normalize(new Scaled(value, 0));
    }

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
    /// The interval is approximate. If the gains are expected to add up to only a few, it can miss the true rate too often,
    /// even when growth is steady. Uneven gains make this worse. Most of the intervals that miss then lie below the true rate.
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
        StudentTInference.ValidateLevel(level);
        if (double.IsNaN(Rate) || double.IsNaN(_standardError.Value))
        {
            return (double.NaN, double.NaN);
        }

        // Give the power of two to the critical value, which can bring a standard error that is too large back into range.
        var critical = StudentTInference.GetCentralQuantile(new StudentTDistribution(DegreesOfFreedom), level);
        var (lower, upper) = StudentTInference.GetCentralInterval(Rate, _standardError.Value,
            critical with { Value = Math.ScaleB(critical.Value, _standardError.Exponent) });
        return (Math.Max(0.0, lower), upper);
    }

    // Equal standard errors need equal parts. Infinity and NaN have no power of two to take out.
    private static Scaled Normalize(Scaled value) =>
        double.IsFinite(value.Value) ? value.Normalize() : new Scaled(value.Value, 0);
}

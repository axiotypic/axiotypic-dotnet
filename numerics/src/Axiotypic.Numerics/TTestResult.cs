// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>The result of a <see cref="TTest"/>.</summary>
/// <remarks>If a value of a sample is missing or infinite, the statistic and the p-value are NaN.</remarks>
public readonly record struct TTestResult
{
    /// <summary>
    /// Gets the t statistic: the estimate less the value tested, in standard errors. It is infinite if the samples
    /// have no spread, or NaN if the estimate is also equal to the value tested.
    /// </summary>
    public required double Statistic { get; init; }

    /// <summary>Gets the degrees of freedom, which are a fraction for Welch's test.</summary>
    public required double DegreesOfFreedom { get; init; }

    /// <summary>
    /// Gets the probability of a statistic at least as extreme as this one, in the direction of
    /// <see cref="Alternative"/>, if the value tested is the true one.
    /// </summary>
    public required double PValue { get; init; }

    /// <summary>Gets the alternative hypothesis.</summary>
    public required AlternativeHypothesis Alternative { get; init; }

    /// <summary>
    /// Gets the mean of one sample, the mean difference of pairs, or the mean of the first of two samples less the
    /// mean of the second.
    /// </summary>
    public required double Estimate { get; init; }

    /// <summary>Gets the standard error of <see cref="Estimate"/>.</summary>
    public required double StandardError { get; init; }

    /// <summary>
    /// Gets the confidence interval of <see cref="Estimate"/>. For a one-sided test, one end is infinite.
    /// </summary>
    /// <param name="level">The confidence level, such as 0.95, between 0 and 1.</param>
    /// <returns>The ends of the interval, which are NaN if the standard error is.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
    {
        return GetConfidenceInterval(level, Estimate, StandardError, DegreesOfFreedom, Alternative);
    }

    internal static (double Lower, double Upper) GetConfidenceInterval(
        double level, double estimate, double standardError, double degreesOfFreedom, AlternativeHypothesis alternative)
    {
        if (level is not (> 0.0 and < 1.0))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The level must be between 0 and 1.");
        }

        if (double.IsNaN(standardError) || double.IsNaN(degreesOfFreedom))
        {
            return (double.NaN, double.NaN);
        }

        var distribution = new StudentTDistribution(degreesOfFreedom);
        var errors = alternative == AlternativeHypothesis.TwoSided
            ? distribution.UpperQuantile(0.5 * (1.0 - level))
            : distribution.Quantile(level);

        // The product alone can overflow when the end of the interval does not.
        return (
            alternative == AlternativeHypothesis.Less
                ? double.NegativeInfinity
                : Math.FusedMultiplyAdd(-errors, standardError, estimate),
            alternative == AlternativeHypothesis.Greater
                ? double.PositiveInfinity
                : Math.FusedMultiplyAdd(errors, standardError, estimate));
    }
}

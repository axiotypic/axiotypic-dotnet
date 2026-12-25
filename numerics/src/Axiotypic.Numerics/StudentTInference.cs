// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>The p-values and confidence intervals that t-tests and regressions share.</summary>
internal static class StudentTInference
{
    /// <exception cref="ArgumentOutOfRangeException">The alternative is not one of the known values.</exception>
    public static void Validate(AlternativeHypothesis alternative)
    {
        if (alternative is not
            (AlternativeHypothesis.TwoSided or AlternativeHypothesis.Greater or AlternativeHypothesis.Less))
        {
            throw new ArgumentOutOfRangeException(nameof(alternative), alternative, "The alternative is not known.");
        }
    }

    /// <summary>
    /// Checks the level of a confidence interval. The exception names the parameter <c>level</c>, so callers must too.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public static void ValidateLevel(double level)
    {
        if (level is not (> 0.0 and < 1.0))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The level must be between 0 and 1.");
        }
    }

    /// <summary>Gets the p-value of a t statistic, which is NaN if the statistic is.</summary>
    public static double GetPValue(double statistic, double degreesOfFreedom, AlternativeHypothesis alternative)
    {
        if (double.IsNaN(statistic))
        {
            return double.NaN;
        }

        var distribution = new StudentTDistribution(degreesOfFreedom);
        return alternative == AlternativeHypothesis.Greater ? distribution.UpperProbability(statistic)
            : alternative == AlternativeHypothesis.Less ? distribution.CumulativeProbability(statistic)
            : 2.0 * distribution.UpperProbability(Math.Abs(statistic));
    }

    /// <summary>
    /// Gets the confidence interval of an estimate. For a one-sided alternative, one end is infinite. Both ends are NaN
    /// if the estimate, the standard error or the degrees of freedom are. If the estimate is infinite, because it is
    /// too large for a <see cref="double"/>, an end nearer zero is NaN unless it is certainly too large as well.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public static (double Lower, double Upper) GetConfidenceInterval(
        double level, double estimate, double standardError, double degreesOfFreedom, AlternativeHypothesis alternative)
    {
        ValidateLevel(level);

        if (double.IsNaN(estimate) || double.IsNaN(standardError) || double.IsNaN(degreesOfFreedom))
        {
            return (double.NaN, double.NaN);
        }

        var distribution = new StudentTDistribution(degreesOfFreedom);
        var errors = alternative == AlternativeHypothesis.TwoSided
            ? distribution.UpperQuantile(0.5 * (1.0 - level))
            : distribution.Quantile(level);

        return (
            alternative == AlternativeHypothesis.Less
                ? double.NegativeInfinity
                : GetEnd(estimate, -errors, standardError),
            alternative == AlternativeHypothesis.Greater
                ? double.PositiveInfinity
                : GetEnd(estimate, errors, standardError));
    }

    private static double GetEnd(double estimate, double errors, double standardError)
    {
        if (double.IsInfinity(estimate))
        {
            // Nothing here tells how far the estimate lies beyond the range of a double. An end nearer zero can still
            // fit, unless the distance to it is lost in rounding.
            var sign = Math.Sign(estimate);
            var nearest = Math.FusedMultiplyAdd(sign * errors, standardError, double.MaxValue);
            return nearest >= double.MaxValue ? estimate : double.NaN;
        }

        // The product alone can overflow when the end of the interval does not.
        return Math.FusedMultiplyAdd(errors, standardError, estimate);
    }
}

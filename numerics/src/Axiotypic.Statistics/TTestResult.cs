// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>
/// The estimated mean or mean difference, its uncertainty and a test of the proposed population value.
/// </summary>
/// <remarks>If a value of a sample is missing or infinite, the statistic and the p-value are NaN.</remarks>
public readonly record struct TTestResult
{
    /// <summary>
    /// Gets the t statistic: the estimate less the value tested, in standard errors. It is infinite if the samples
    /// have no spread, or NaN if the estimate is also equal to the value tested.
    /// </summary>
    public required double Statistic { get; init; }

    /// <summary>Gets the degrees of freedom, which can be fractional for Welch's test.</summary>
    public required double DegreesOfFreedom { get; init; }

    /// <summary>
    /// Gets the probability of a statistic at least as extreme as this one, in the direction of
    /// <see cref="Alternative"/>, if the value tested is the true one.
    /// </summary>
    /// <remarks>
    /// A small p-value is evidence against the tested value under the test assumptions. It does not give the
    /// probability that the tested value is true. Use the estimate and confidence interval to assess the size of the
    /// difference.
    /// </remarks>
    public required double PValue { get; init; }

    /// <summary>Gets the alternative hypothesis.</summary>
    public required AlternativeHypothesis Alternative { get; init; }

    /// <summary>
    /// Gets the mean of one sample, the mean difference of pairs, or the mean of the first of two samples less the
    /// mean of the second.
    /// </summary>
    public required double Estimate { get; init; }

    /// <summary>
    /// Gets the estimated standard deviation of <see cref="Estimate"/> across repeated samples of the same size.
    /// </summary>
    public required double StandardError { get; init; }

    /// <summary>
    /// Returns a confidence interval for the population mean or mean difference. A one-sided test gives a lower bound
    /// for <c>Greater</c> or an upper bound for <c>Less</c>, with the other end infinite.
    /// </summary>
    /// <param name="level">The confidence level, such as 0.95, strictly between 0 and 1.</param>
    /// <returns>The ends of the interval. They are NaN if the estimate or its standard error is. If the estimate is too
    /// large for a <see cref="double"/>, an end that may still fit is NaN.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
    {
        return StudentTInference.GetConfidenceInterval(level, Estimate, StandardError, DegreesOfFreedom, Alternative);
    }
}

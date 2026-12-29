// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A two-sided test of one linear function of the coefficients, with the method that gave its error.</summary>
/// <remarks>
/// The method changes the estimated uncertainty. The test compares the estimate with its target, while
/// the confidence interval describes the estimated quantity itself. Its reference distribution is Student's
/// t when degrees of freedom are available and standard normal otherwise.
/// </remarks>
public sealed record RobustTest
{
    internal RobustTest(string label, double estimate, double standardError, double target, int? degreesOfFreedom, string method)
    {
        Label = label;
        Estimate = estimate;
        StandardError = standardError;
        Statistic = MarginalEstimate.GetStatistic(estimate, target, standardError);
        DegreesOfFreedom = degreesOfFreedom;
        PValue = 2 * MarginalEstimate.Reference(degreesOfFreedom).UpperProbability(Math.Abs(Statistic));
        Method = method;
    }

    /// <summary>Gets the name of the coefficient or the label of the contrast.</summary>
    public string Label { get; }
    /// <summary>Gets the estimate, which does not depend on the method.</summary>
    public double Estimate { get; }
    /// <summary>Gets the standard error of the estimate.</summary>
    public double StandardError { get; }
    /// <summary>Gets the estimate less the value tested, in standard errors.</summary>
    public double Statistic { get; }
    /// <summary>Gets the degrees of freedom of the t distribution, or null for a normal distribution.</summary>
    public int? DegreesOfFreedom { get; }
    /// <summary>Gets the chance of a statistic at least this far from zero, if the value tested is the true one.</summary>
    public double PValue { get; }
    /// <summary>Gets the name of the method that gave the standard error and the degrees of freedom.</summary>
    public string Method { get; }

    /// <summary>Gets a two-sided interval around the estimate, on the scale of the coefficients.</summary>
    /// <param name="level">The confidence level, between 0 and 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95) =>
        new MarginalEstimate(Estimate, StandardError, Statistic, DegreesOfFreedom, PValue).GetConfidenceInterval(level);
}

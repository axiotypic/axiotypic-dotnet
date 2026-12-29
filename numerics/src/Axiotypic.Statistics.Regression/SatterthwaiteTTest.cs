// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A two-sided population contrast test with approximate fractional degrees of freedom.</summary>
/// <remarks>
/// See appendix A of <see href="https://doi.org/10.18637/jss.v082.i13">Kuznetsova, Brockhoff and Christensen (2017)</see>.
/// </remarks>
/// <param name="Estimate">Estimated weighted sum of the population coefficients.</param>
/// <param name="StandardError">Standard error from the fitted population coefficient covariance.</param>
/// <param name="Statistic">Estimate minus the target, divided by the standard error.</param>
/// <param name="DegreesOfFreedom">Approximate degrees of freedom for this contrast. They can be fractional.</param>
/// <param name="PValue">Two-sided tail probability under the approximate t distribution if the target holds.</param>
public readonly record struct SatterthwaiteTTest(double Estimate, double StandardError, double Statistic,
    double DegreesOfFreedom, double PValue)
{
    /// <summary>Gets the two-sided interval for the contrast, centered on its estimate.</summary>
    /// <param name="level">Coverage strictly between zero and one. The default is 0.95.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside the open interval (0, 1).</exception>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
        => MixedModelFit.ConfidenceInterval(Estimate, StandardError, DegreesOfFreedom, level);
}

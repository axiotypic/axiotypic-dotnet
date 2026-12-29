// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A two-sided population t test using the Kenward-Roger adjusted standard error.</summary>
/// <remarks>
/// This is the test of one restriction in appendix A.1 of
/// <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see>, where the scaling is one.
/// </remarks>
/// <param name="Estimate">Estimated weighted sum of the population coefficients.</param>
/// <param name="StandardError">Adjusted standard error accounting for estimated variances.</param>
/// <param name="Statistic">Estimate minus the target, divided by the standard error.</param>
/// <param name="DegreesOfFreedom">Approximate degrees of freedom for this contrast. They can be fractional.</param>
/// <param name="PValue">Two-sided tail probability under the approximate t distribution if the target holds.</param>
public readonly record struct KenwardRogerTTest(double Estimate, double StandardError, double Statistic,
    double DegreesOfFreedom, double PValue)
{
    /// <summary>Gets whether the fit has a group variance near zero, or group effects that are perfectly correlated.</summary>
    /// <remarks>
    /// The test still counts that variance or correlation as uncertain, but the method has no firm theory for such a fit. See
    /// section 7 of <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see>.
    /// </remarks>
    public bool IsFitSingular { get; init; }

    /// <summary>Gets the two-sided interval centered on the population contrast estimate.</summary>
    /// <param name="level">Coverage strictly between zero and one. The default is 0.95.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside the open interval (0, 1).</exception>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
        => MixedModelFit.ConfidenceInterval(Estimate, StandardError, DegreesOfFreedom, level);
}

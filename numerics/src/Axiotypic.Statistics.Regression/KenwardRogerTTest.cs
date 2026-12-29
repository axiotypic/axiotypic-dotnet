// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A two-sided population t test using the Kenward-Roger adjusted standard error.</summary>
/// <remarks>
/// This is the test of one restriction in appendix A.1 of
/// <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see>, where the scaling is one.
/// </remarks>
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
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
        => MixedModelFit.ConfidenceInterval(Estimate, StandardError, DegreesOfFreedom, level);
}

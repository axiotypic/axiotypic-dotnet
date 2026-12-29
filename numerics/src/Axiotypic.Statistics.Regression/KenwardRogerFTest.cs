// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A Kenward-Roger F test. Statistic includes the multiplicative Scaling adjustment.</summary>
/// <remarks>
/// See appendix A.1 of
/// <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see> for the method, and equation 12 of
/// <see href="https://ph02.tci-thaijo.org/index.php/thaistat/article/view/264632">Alnosaier and Birkes (2026)</see>
/// for the constants.
/// </remarks>
/// <param name="Statistic">Adjusted F statistic. The scaling has already been applied.</param>
/// <param name="NumeratorDegreesOfFreedom">Number of independent restrictions on population coefficients.</param>
/// <param name="DenominatorDegreesOfFreedom">Approximate denominator degrees of freedom for these restrictions.</param>
/// <param name="PValue">Approximate upper-tail probability when all restrictions hold.</param>
/// <param name="Scaling">Multiplier applied to the F statistic. It is one for a single restriction.</param>
public readonly record struct KenwardRogerFTest(double Statistic, int NumeratorDegreesOfFreedom,
    double DenominatorDegreesOfFreedom, double PValue, double Scaling)
{
    /// <summary>Gets whether the fit has a group variance near zero, or group effects that are perfectly correlated.</summary>
    /// <remarks>
    /// The test still counts that variance or correlation as uncertain, but the method has no firm theory for such a fit. See
    /// section 7 of <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see>.
    /// </remarks>
    public bool IsFitSingular { get; init; }
}

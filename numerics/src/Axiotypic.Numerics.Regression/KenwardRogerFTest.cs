// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

/// <summary>A Kenward-Roger F test. Statistic includes the multiplicative Scaling adjustment.</summary>
/// <remarks>
/// See appendix A.1 of
/// <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see> for the method, and equation 12 of
/// <see href="https://ph02.tci-thaijo.org/index.php/thaistat/article/view/264632">Alnosaier and Birkes (2026)</see>
/// for the constants.
/// </remarks>
public readonly record struct KenwardRogerFTest(double Statistic, int NumeratorDegreesOfFreedom,
    double DenominatorDegreesOfFreedom, double PValue, double Scaling);

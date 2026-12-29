// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A joint population F test with a Satterthwaite denominator.</summary>
/// <remarks>
/// See appendix A of <see href="https://doi.org/10.18637/jss.v082.i13">Kuznetsova, Brockhoff and Christensen (2017)</see>.
/// </remarks>
/// <param name="Statistic">F statistic for testing all restrictions together.</param>
/// <param name="NumeratorDegreesOfFreedom">Number of independent restrictions on population coefficients.</param>
/// <param name="DenominatorDegreesOfFreedom">Approximate denominator degrees of freedom for these restrictions.</param>
/// <param name="PValue">Approximate upper-tail probability when all restrictions hold.</param>
public readonly record struct SatterthwaiteFTest(double Statistic, int NumeratorDegreesOfFreedom,
    double DenominatorDegreesOfFreedom, double PValue);

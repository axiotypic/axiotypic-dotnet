// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>An upper-tail F test, with the restriction and residual degrees of freedom.</summary>
/// <param name="Statistic">The mean square for the restrictions divided by the residual mean square.</param>
/// <param name="NumeratorDegreesOfFreedom">Number of independent restrictions tested together.</param>
/// <param name="DenominatorDegreesOfFreedom">Number of rows minus the full model's rank.</param>
/// <param name="PValue">Probability under the null hypothesis of an F statistic at least this large.</param>
public readonly record struct FTestResult(double Statistic, int NumeratorDegreesOfFreedom,
    int DenominatorDegreesOfFreedom, double PValue);

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>An upper-tail F test, with the restriction and residual degrees of freedom.</summary>
public readonly record struct FTestResult(double Statistic, int NumeratorDegreesOfFreedom,
    int DenominatorDegreesOfFreedom, double PValue);

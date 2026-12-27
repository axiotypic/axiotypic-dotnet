// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

/// <summary>A joint Wald test. A null denominator denotes the asymptotic chi-squared reference.</summary>
public readonly record struct WaldTestResult(double Statistic, int NumeratorDegreesOfFreedom,
    int? DenominatorDegreesOfFreedom, double PValue);

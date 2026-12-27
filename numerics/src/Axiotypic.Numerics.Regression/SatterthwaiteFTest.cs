// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

/// <summary>A joint population F test with a Satterthwaite denominator.</summary>
public readonly record struct SatterthwaiteFTest(double Statistic, int NumeratorDegreesOfFreedom,
    double DenominatorDegreesOfFreedom, double PValue);

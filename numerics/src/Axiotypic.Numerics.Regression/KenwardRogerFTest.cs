// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

/// <summary>A Kenward-Roger F test. Statistic includes the multiplicative Scaling adjustment.</summary>
public readonly record struct KenwardRogerFTest(double Statistic, int NumeratorDegreesOfFreedom,
    double DenominatorDegreesOfFreedom, double PValue, double Scaling);

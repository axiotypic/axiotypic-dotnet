// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A test of nested models that divides the change in deviance by a dispersion.</summary>
/// <remarks>
/// An estimated dispersion gives an F test. It is exact for a Gaussian model and an approximation for any other. A known
/// dispersion gives a chi-squared test. See <see href="https://doi.org/10.1214/aos/1176346056">McCullagh (1983)</see> for
/// models that specify only a mean and a variance.
/// </remarks>
/// <param name="DevianceDifference">The deviance of the reduced model less that of the full model.</param>
/// <param name="Dispersion">The dispersion of the full model, which the statistic uses for both.</param>
/// <param name="Statistic">The difference divided by the dispersion, and for an F test also by
/// <paramref name="NumeratorDegreesOfFreedom"/>.</param>
/// <param name="NumeratorDegreesOfFreedom">The number of columns that the reduced model lacks.</param>
/// <param name="DenominatorDegreesOfFreedom">The degrees of freedom of the estimated dispersion, or null for a chi-squared
/// test.</param>
/// <param name="PValue">The probability of a statistic at least this large if the reduced model is right.</param>
public readonly record struct ScaledDevianceTest(double DevianceDifference, double Dispersion, double Statistic,
    int NumeratorDegreesOfFreedom, int? DenominatorDegreesOfFreedom, double PValue);

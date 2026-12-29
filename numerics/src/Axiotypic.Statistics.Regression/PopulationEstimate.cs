// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A prediction for a fixed reference population, with sampling uncertainty on the same scale.</summary>
/// <param name="Estimate">The probability per trial or the expected number of successes.</param>
/// <param name="StandardError">The delta-method standard error of the estimate.</param>
public readonly record struct PopulationEstimate(double Estimate, double StandardError);

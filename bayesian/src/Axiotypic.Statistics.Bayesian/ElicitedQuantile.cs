// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One stated quantile, with what the fitted distribution gives in its place.</summary>
/// <param name="Level">The stated probability at or below <paramref name="Value"/>.</param>
/// <param name="Value">The stated value.</param>
/// <param name="FittedLevel">The fitted probability at or below the stated value.</param>
/// <param name="FittedValue">The value that the fitted distribution has at the stated level.</param>
public readonly record struct ElicitedQuantile(double Level, double Value, double FittedLevel, double FittedValue);

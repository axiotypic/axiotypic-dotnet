// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A prediction for a fixed reference population, with sampling uncertainty on the same scale.</summary>
/// <remarks>
/// <para>
/// The standard error measures uncertainty in the fitted probability or expected total. Realized counts
/// also vary from one set of trials to the next. This additional variation is outside the standard error.
/// </para>
/// See <see href="https://doi.org/10.1111/1475-6773.12122">Dowd, Greene and Norton (2014)</see>, "The Delta Method", for the
/// standard error.
/// </remarks>
/// <param name="Estimate">The probability per trial or the expected number of successes.</param>
/// <param name="StandardError">The delta-method standard error of the estimate.</param>
public readonly record struct PopulationEstimate(double Estimate, double StandardError);

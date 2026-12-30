// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A prediction for an individual or a group.</summary>
/// <param name="Probability">Probability of success per trial.</param>
/// <param name="Expected">Expected number of successes.</param>
/// <param name="Extrapolated">At least one encoded column is outside its training range. This check does not detect
/// new combinations of values within their ranges.</param>
public readonly record struct LogitPrediction(double Probability, double Expected, bool Extrapolated);

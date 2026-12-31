// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples.Launches;

/// <summary>Averages over one posterior.</summary>
/// <param name="LogEvidence">The log chance of the observed results, averaged over the prior.</param>
/// <param name="Slope">The mean slope per °F, on the scale of the link.</param>
/// <param name="Chances">The mean chance of trouble at the temperature of every original flight.</param>
/// <param name="LogChances">The mean log chance of what happened on every original flight.</param>
public sealed record FlightPosterior(double LogEvidence, double Slope, IReadOnlyList<double> Chances,
    IReadOnlyList<double> LogChances);

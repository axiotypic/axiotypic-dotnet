// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A closed interval and the fraction of the sample it contains.</summary>
/// <param name="Lower">The inclusive lower endpoint.</param>
/// <param name="Upper">The inclusive upper endpoint.</param>
/// <param name="CoveredMass">The probability of all draws between the endpoints, including ties.</param>
public readonly record struct CredibleInterval(double Lower, double Upper, double CoveredMass);

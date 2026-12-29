// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>An interval including both endpoints and the share of the draws it contains.</summary>
/// <remarks>
/// For posterior parameter draws, the interval describes uncertainty about that parameter given the data
/// and model. For simulated observations it also reflects variation between observations. With weighted
/// draws, each draw contributes its normalized weight.
/// </remarks>
/// <param name="Lower">The inclusive lower endpoint.</param>
/// <param name="Upper">The inclusive upper endpoint.</param>
/// <param name="CoveredMass">The probability of all draws between the endpoints, including ties.</param>
public readonly record struct CredibleInterval(double Lower, double Upper, double CoveredMass);

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>An interval including both endpoints and the share of the draws it contains.</summary>
/// <remarks>
/// For posterior parameter draws, the interval describes uncertainty about that parameter given the data
/// and model. For simulated observations it also reflects variation between observations. With weighted
/// draws, each draw contributes its normalized weight.
/// <para>
/// <see cref="Level"/>, <see cref="Kind"/> and <see cref="QuantileMethod"/> say how the endpoints were chosen. They are
/// null in an interval that you create yourself, unless you set them. Two intervals are equal only if these agree too.
/// </para>
/// </remarks>
/// <param name="Lower">The inclusive lower endpoint.</param>
/// <param name="Upper">The inclusive upper endpoint.</param>
/// <param name="CoveredMass">The probability of all draws between the endpoints, including ties.</param>
public readonly record struct CredibleInterval(double Lower, double Upper, double CoveredMass)
{
    /// <summary>Gets the requested probability, such as 0.9 for 90%, or null if it is unknown.</summary>
    /// <remarks>Tied draws can make <see cref="CoveredMass"/> larger.</remarks>
    public double? Level { get; init; }

    /// <summary>Gets the rule for choosing the endpoints, or null if it is unknown.</summary>
    public SummaryInterval? Kind { get; init; }

    /// <summary>Gets how the endpoints of a central interval were estimated from the draws.</summary>
    /// <remarks>
    /// Null for a shortest interval. Its endpoints are two of the draws, chosen for the distance between them, so neither
    /// one estimates a given percentile. Also null if the method is unknown.
    /// </remarks>
    public QuantileMethod? QuantileMethod { get; init; }
}

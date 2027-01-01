// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>How to choose the endpoints of a summary interval.</summary>
/// <remarks>
/// For a 90% central interval the endpoints are the 5th and 95th percentiles. A shortest interval can
/// put more than 5% in one tail, for example when a distribution has a long right tail.
/// </remarks>
public enum SummaryInterval
{
    /// <summary>Use matching percentile cutoffs in the two tails. Ties can give unequal tail probabilities.</summary>
    /// <remarks>A <see cref="QuantileMethod"/> says how to estimate each percentile from the draws.</remarks>
    Central,

    /// <summary>Find the shortest contiguous interval containing at least the requested probability.</summary>
    /// <remarks>
    /// Both endpoints are draws. They depend on the distance between draws and not on a percentile, so no
    /// <see cref="QuantileMethod"/> applies.
    /// </remarks>
    Shortest,
}

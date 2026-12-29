// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>How to choose the endpoints of a summary interval.</summary>
public enum SummaryInterval
{
    /// <summary>Leave equal probabilities in the two tails.</summary>
    Central,

    /// <summary>Find the shortest contiguous interval containing at least the requested probability.</summary>
    Shortest,
}

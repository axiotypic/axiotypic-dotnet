// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>How to compute confidence limits from bootstrap replicates.</summary>
public enum BootstrapIntervalMethod
{
    /// <summary>Use the central quantiles of the bootstrap distribution.</summary>
    Percentile = 0,

    /// <summary>Reflect those quantiles about the original estimate.</summary>
    Basic = 1,

    /// <summary>Adjust the probabilities for bias and for acceleration estimated by the jackknife (BCa).</summary>
    BiasCorrectedAndAccelerated = 2,
}

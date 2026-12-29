// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>How to compute confidence limits from bootstrap replicates.</summary>
public enum BootstrapIntervalMethod
{
    /// <summary>
    /// Take quantiles of the replicate estimates. A two-sided 95% interval uses the 2.5th and 97.5th percentiles.
    /// </summary>
    Percentile = 0,

    /// <summary>
    /// Reflect the percentile limits about the original estimate. If the estimate is 10 and the percentile limits are
    /// 8 and 13, the basic interval runs from 7 to 12.
    /// </summary>
    Basic = 1,

    /// <summary>
    /// Adjust the percentile levels for bias and for how the standard error changes with the parameter. This
    /// bias-corrected and accelerated (BCa) method uses leave-one-out estimates to measure the second effect.
    /// </summary>
    BiasCorrectedAndAccelerated = 2,
}

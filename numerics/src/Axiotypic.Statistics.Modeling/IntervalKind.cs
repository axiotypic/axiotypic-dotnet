// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>What the level of an interval for a mean says.</summary>
/// <remarks>The two kinds answer different questions, even if their limits are nearly equal.</remarks>
public enum IntervalKind
{
    /// <summary>An interval from one fit, by a method that contains the true mean at the given rate over repeated samples.</summary>
    /// <remarks>
    /// Suppose that you could collect the data again many times and fit the same model to each sample. About 90% of the 90%
    /// intervals would contain the true mean. The level describes this method. It is not the probability that one interval
    /// contains the mean.
    /// </remarks>
    Confidence,

    /// <summary>An interval from a posterior, which contains the mean with the given probability.</summary>
    /// <remarks>
    /// Given the model, its priors and the data, the mean has a probability of 90% of being in a 90% interval, and 5% of being
    /// beyond each end. Other priors give another interval.
    /// </remarks>
    Credible,
}

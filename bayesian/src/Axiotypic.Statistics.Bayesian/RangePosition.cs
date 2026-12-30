// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Where a best-fit estimate lies in the range of its parameter.</summary>
public enum RangePosition
{
    /// <summary>The usual 95% interval, which is the estimate plus or minus 1.96 standard errors, stays within the range.</summary>
    Inside,
    /// <summary>The usual 95% interval leaves the range, so the standard error can mislead.</summary>
    /// <remarks>
    /// A standard error assumes that the log likelihood falls equally fast on both sides of the estimate. Near an edge that is
    /// often wrong. The mark means that you should check the standard error, not that it is wrong.
    /// </remarks>
    NearEdge,
    /// <summary>The estimate is the edge itself, such as a probability of 1. It has no standard error.</summary>
    /// <remarks>
    /// This includes an estimate so close to the edge that the log likelihood is the same there, to within 0.00001.
    /// </remarks>
    AtEdge,
}

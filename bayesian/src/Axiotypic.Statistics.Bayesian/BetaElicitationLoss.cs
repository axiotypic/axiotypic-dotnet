// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What a fit to three quantiles makes small. Two shapes cannot match three quantiles in general.</summary>
/// <remarks>
/// Suppose that someone puts the median of a probability at 0.3 and the fitted distribution has 48% below 0.3 and a
/// median of 0.31. The level misses by −0.02 and the value by 0.01.
/// </remarks>
public enum BetaElicitationLoss
{
    /// <summary>
    /// The sum of the squared differences between the fitted and the stated levels. A level is the probability at or
    /// below a stated value.
    /// </summary>
    Levels,

    /// <summary>The sum of the squared differences between the fitted and the stated values, at the stated levels.</summary>
    Values,
}

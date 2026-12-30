// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The values that the sampler moves to fit the effects of groups.</summary>
/// <remarks>
/// The choice does not change the model or its posterior. It changes how easily the sampler can move. With few rows per
/// group, <see cref="StandardNormal"/> usually samples better. With many, <see cref="GroupMeans"/> does. If a fit with one
/// form fails its checks, try the other.
/// </remarks>
public enum GroupCoordinates
{
    /// <summary>One standard normal value per group and column, which the scales turn into deviations.</summary>
    /// <remarks>This is also called the non-centered form.</remarks>
    StandardNormal,
    /// <summary>The coefficient of each group itself, which is the population coefficient plus the deviation.</summary>
    /// <remarks>
    /// Some texts call this the centered form. Others use that name for a model that samples the deviations, which is a
    /// different choice.
    /// </remarks>
    GroupMeans,
}

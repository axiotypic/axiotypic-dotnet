// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The shape that a fit assumes for the spread of ability.</summary>
public enum AbilityShape
{
    /// <summary>A normal curve.</summary>
    Normal = 0,

    /// <summary>
    /// A normal curve that two numbers bend, which the fit estimates. One number moves people from one side of the average to
    /// the other. The second moves them away from the middle, or toward it. The curve can lean to one side, have flat or
    /// heavy tails, or have two humps.
    /// </summary>
    Estimated = 1,
}

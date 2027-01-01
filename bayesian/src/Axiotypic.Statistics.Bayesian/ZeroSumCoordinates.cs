// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The values that the sampler moves to fit effects that add up to zero.</summary>
/// <remarks>
/// The choice does not change the model or its posterior. It changes how easily the sampler can move. If the model
/// estimates the scale, <see cref="StandardNormal"/> usually samples better with few rows per group, and
/// <see cref="EffectScale"/> with many rows in nearly every group. For a table the number of rows per cell decides. If a
/// fit with one form fails its checks, try the other.
/// </remarks>
public enum ZeroSumCoordinates
{
    /// <summary>Standard normal values, which the model multiplies by the scale to get the effects.</summary>
    /// <remarks>This is also called the non-centered form.</remarks>
    StandardNormal,
    /// <summary>Values on the scale of the effects, from a normal distribution whose standard deviation is the scale.</summary>
    /// <remarks>This is also called the centered form.</remarks>
    EffectScale,
}

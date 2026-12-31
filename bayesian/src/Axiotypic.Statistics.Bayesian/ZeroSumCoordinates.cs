// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The values that the sampler moves to fit effects that add up to zero.</summary>
/// <remarks>
/// The choice does not change the model or its posterior. It changes how easily the sampler can move. With few rows per
/// group, <see cref="StandardNormal"/> usually samples better. With many, <see cref="Scaled"/> does. If a fit with one form
/// fails its checks, try the other.
/// </remarks>
public enum ZeroSumCoordinates
{
    /// <summary>Standard normal values. The model multiplies them by the scale and calculates the effects from the result.</summary>
    /// <remarks>The name of the values is the name of the effects and <c>.z</c>.</remarks>
    StandardNormal,
    /// <summary>Normal values that already have the scale as their standard deviation. The model calculates the effects from them.</summary>
    /// <remarks>The name of the values is the name of the effects and <c>.scaled</c>.</remarks>
    Scaled,
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The values that the sampler moves to fit a parameter with a location and a scale.</summary>
/// <remarks>
/// The choice does not change the model or its posterior. It changes how easily the sampler can move. It matters if the
/// location or the scale is itself a parameter. If the data say little about each value, <see cref="Standardized"/> usually
/// samples better. If they fix each value closely, <see cref="Values"/> does. If a fit with one form fails its checks, try
/// the other.
/// </remarks>
public enum ParameterCoordinates
{
    /// <summary>The values themselves.</summary>
    /// <remarks>This is also called the centered form.</remarks>
    Values,
    /// <summary>The distance of each value from the location, divided by the scale.</summary>
    /// <remarks>This is also called the non-centered form.</remarks>
    Standardized,
}

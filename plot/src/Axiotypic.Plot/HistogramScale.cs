// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>How high to draw a histogram bar.</summary>
public enum HistogramScale
{
    /// <summary>Number of observations in the interval.</summary>
    Count,

    /// <summary>Count divided by the number inside the edges and by the width of the interval.</summary>
    Density,
}

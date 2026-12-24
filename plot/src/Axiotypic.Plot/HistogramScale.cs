// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Says what the height of a histogram bar means.</summary>
public enum HistogramScale
{
    /// <summary>The number of values in the bin.</summary>
    Count,

    /// <summary>
    /// The number of values in the bin, divided by the number in all bins and by the width of the bin. The areas of the bars add
    /// up to one.
    /// </summary>
    /// <remarks>Values outside the edges are not part of the total.</remarks>
    Density,
}

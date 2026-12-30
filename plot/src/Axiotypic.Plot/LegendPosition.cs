// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Where a figure puts its legends. Set it with <see cref="Figure.WithLegendPosition"/>.</summary>
public enum LegendPosition
{
    /// <summary>Below the plot area, or below the grid if the panels share a legend.</summary>
    Bottom,

    /// <summary>To the right of the plot area, or to the right of the grid if the panels share a legend.</summary>
    Right,
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Where a legend goes. See <see cref="Figure.WithLegendPlacement"/>.</summary>
public enum LegendPlacement
{
    /// <summary>Below the plot area of its panel, or below the grid when the panels share one legend.</summary>
    Below,

    /// <summary>To the right of the plot area of its panel, or to the right of the grid when the panels share one legend.</summary>
    Right,
}

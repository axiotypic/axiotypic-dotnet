// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The caller's choices for the look of a whole figure. The default is the light theme on its own page, with legends below.</summary>
/// <param name="Theme">Chooses the ink and the series colors, and the page color if the caller names none.</param>
/// <param name="Background">The page color that the caller named, or null.</param>
/// <param name="HidesLegend">Whether titled layers have no legend, in a panel or outside a grid.</param>
/// <param name="LegendPlacement">The side of the plot area or the grid for each legend.</param>
internal readonly record struct FigureStyle(PlotTheme Theme, (byte R, byte G, byte B, byte A)? Background, bool HidesLegend, LegendPlacement LegendPlacement);

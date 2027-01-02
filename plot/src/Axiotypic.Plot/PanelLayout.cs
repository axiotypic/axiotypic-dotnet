// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>Where a panel is on the page. Get one from <see cref="PlotLayout.Panels"/>.</summary>
public sealed class PanelLayout
{
    internal PanelLayout(string key, RectD bounds, RectD plotArea, PlotScale? x, PlotScale? y)
    {
        Key = key;
        Bounds = bounds;
        PlotArea = plotArea;
        X = x;
        Y = y;
    }

    /// <summary>Gets the key of the panel. The first cell is <c>panel-1</c>, even when blank cells follow.</summary>
    public string Key { get; }

    /// <summary>Gets the cell on the page, including margins, axis labels, the legend and the color bar. The grid clips the panel here.</summary>
    public RectD Bounds { get; }

    /// <summary>Gets the rectangle that the two axes span. Titles and tick labels are outside it.</summary>
    public RectD PlotArea { get; }

    /// <summary>Gets the horizontal scale, or null when the axis has no limits because there are no data.</summary>
    public PlotScale? X { get; }

    /// <summary>Gets the vertical scale, or null when the axis has no limits because there are no data.</summary>
    public PlotScale? Y { get; }
}

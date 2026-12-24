// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>A figure at one size, ready to write. Make one with <see cref="PreparedFigure.Layout"/>.</summary>
/// <remarks>
/// It never changes, and threads can share one. Another size needs another layout, because the size decides the ticks and the
/// margins. A viewer that only enlarges the picture does not.
/// </remarks>
public sealed class PlotLayout
{
    internal PlotLayout(Picture picture, ImmutableArray<PanelLayout> panels, ImmutableArray<PlacedLabel> labels)
    {
        Picture = picture;
        Panels = panels;
        Labels = labels;
    }

    /// <summary>Gets the drawing. It has room for the titles and the tick labels, but does not show them yet.</summary>
    public Picture Picture { get; }

    /// <summary>Gets where each panel of the figure is on the page, in the order of <see cref="Figure.Panels"/>.</summary>
    public ImmutableArray<PanelLayout> Panels { get; }

    /// <summary>Gets the problems that did not stop the layout. There is no such problem yet, so it is empty.</summary>
    public ImmutableArray<PlotDiagnostic> Diagnostics { get; } = [];

    /// <summary>Gets the room that the layout keeps for each text.</summary>
    internal ImmutableArray<PlacedLabel> Labels { get; }
}

/// <summary>Where a panel is on the page. Get one from <see cref="PlotLayout.Panels"/>.</summary>
public sealed class PanelLayout
{
    internal PanelLayout(
        string key, RectD plotArea, PlotScale? x, PlotScale? y, CategoryScale? xCategories, CategoryScale? yCategories)
    {
        Key = key;
        PlotArea = plotArea;
        X = x;
        Y = y;
        XCategories = xCategories;
        YCategories = yCategories;
    }

    /// <summary>Gets the key of the panel. The first panel of a figure is <c>panel-1</c>.</summary>
    public string Key { get; }

    /// <summary>Gets the rectangle that the two axes span. Titles and tick labels are outside it.</summary>
    public RectD PlotArea { get; }

    /// <summary>
    /// Gets the horizontal scale, or null when the axis has categories, or has no limits because there are no data.
    /// </summary>
    public PlotScale? X { get; }

    /// <summary>Gets the vertical scale, or null when the axis has categories, or has no limits because there are no data.</summary>
    public PlotScale? Y { get; }

    /// <summary>Gets the horizontal scale of a category axis, or null when the axis is linear or has no categories.</summary>
    public CategoryScale? XCategories { get; }

    /// <summary>Gets the vertical scale of a category axis, or null when the axis is linear or has no categories.</summary>
    public CategoryScale? YCategories { get; }
}

/// <summary>What a text on the page is for.</summary>
internal enum LabelRole
{
    FigureTitle,
    XTitle,
    YTitle,
    XTick,
    YTick,
}

/// <summary>The room for one text.</summary>
/// <param name="Role">What the text is for. A title of the vertical axis is turned to read upward. The others are level.</param>
/// <param name="Text">The text.</param>
/// <param name="Baseline">Where the baseline starts.</param>
/// <param name="Box">The rectangle that the line fills. No two boxes overlap.</param>
internal sealed record PlacedLabel(LabelRole Role, string Text, PointD Baseline, RectD Box);

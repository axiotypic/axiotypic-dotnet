// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>A figure at one size, ready to write. Make one with <see cref="PreparedFigure.Layout(SizeD, Typography.TextStyle)"/>.</summary>
/// <remarks>
/// It never changes, and threads can share one. Another size needs another layout, because the size decides the ticks and the
/// margins. A viewer that only enlarges the picture does not.
/// </remarks>
public sealed class PlotLayout
{
    internal PlotLayout(Picture picture, ImmutableArray<PanelLayout> panels, ImmutableArray<PlacedLabel> labels, ImmutableArray<PlotDiagnostic> diagnostics)
    {
        Picture = picture;
        Panels = panels;
        Labels = labels;
        Diagnostics = diagnostics;
    }

    /// <summary>Gets the drawing. It includes the labels as outlines.</summary>
    public Picture Picture { get; }

    /// <summary>Gets where each panel of the figure is on the page, in the order of <see cref="Figure.Panels"/>.</summary>
    public ImmutableArray<PanelLayout> Panels { get; }

    /// <summary>Gets the problems that did not stop the layout.</summary>
    public ImmutableArray<PlotDiagnostic> Diagnostics { get; }

    /// <summary>Gets the room that the layout keeps for each text.</summary>
    internal ImmutableArray<PlacedLabel> Labels { get; }
}

/// <summary>What a text on the page is for.</summary>
internal enum LabelRole
{
    FigureTitle,
    XTitle,
    YTitle,
    XTick,
    YTick,
    Legend,
}

/// <summary>The room for one text.</summary>
/// <param name="Role">What the text is for. A title of the vertical axis is turned to read upward. The others are level.</param>
/// <param name="Text">The text.</param>
/// <param name="Baseline">Where the baseline starts.</param>
/// <param name="Box">The rectangle that the line fills. No two boxes overlap.</param>
internal sealed record PlacedLabel(LabelRole Role, string Text, PointD Baseline, RectD Box);

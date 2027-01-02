// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Plot;

namespace StudyDesigner.Core.Charts;

/// <summary>Text inside a chart. Plot has no mark for text, so <see cref="StudyChart"/> draws it over the layout.</summary>
/// <param name="Text">The text.</param>
/// <param name="Anchor">The point that the label names, on the page.</param>
/// <param name="Places">Where the label can go, best first.</param>
/// <param name="Gap">The space between the point and the text.</param>
internal sealed record ChartLabel(string Text, Func<PanelLayout, PointD> Anchor, ImmutableArray<LabelPlace> Places, double Gap = 4)
{
    /// <summary>Whether the text is quieter than the others.</summary>
    public bool IsQuiet { get; init; }

    /// <summary>Whether the label hides what is behind it, such as a grid line.</summary>
    public bool IsOpaque { get; init; }

    /// <summary>The space that a label keeps from a marker of <see cref="ChartMarks.Marker"/>.</summary>
    public const double MarkerGap = 9;

    /// <summary>Names a point of the data.</summary>
    public static Func<PanelLayout, PointD> At(double x, double y) =>
        panel => new(panel.X!.ToPosition(x), panel.Y!.ToPosition(y));

    /// <summary>Names a vertical line at its top.</summary>
    public static Func<PanelLayout, PointD> AtTop(double x) => panel => new(panel.X!.ToPosition(x), panel.PlotArea.Y);

    /// <summary>Names a horizontal line, just above its left end. The label hides the grid lines behind it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="y">The height of the line.</param>
    /// <param name="isBelow">Whether the label goes below the line if it can, because another line is close above.</param>
    public static ChartLabel ForLine(string text, double y, bool isBelow = false) =>
        new(text, panel => new(panel.PlotArea.X, panel.Y!.ToPosition(y)),
            isBelow ? [LabelPlace.BelowRight, LabelPlace.AboveRight] : [LabelPlace.AboveRight, LabelPlace.BelowRight], 3)
        {
            IsOpaque = true,
        };
}

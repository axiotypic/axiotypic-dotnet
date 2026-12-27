// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>A labeled variable on the page.</summary>
public sealed class DiagramNode
{
    internal DiagramNode(Variable variable, string label, PointD center, SizeD size)
    {
        Variable = variable;
        Label = label;
        Center = center;
        Bounds = new(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);
    }

    /// <summary>Gets the original declaration.</summary>
    public Variable Variable { get; }

    /// <summary>Gets the text shown inside the outline.</summary>
    public string Label { get; }

    /// <summary>Gets the center in page coordinates.</summary>
    public PointD Center { get; }

    /// <summary>Gets the rectangle along the center of the outline stroke.</summary>
    public RectD Bounds { get; }
}

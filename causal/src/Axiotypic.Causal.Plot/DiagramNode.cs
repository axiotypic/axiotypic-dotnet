// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>A labeled variable on the page.</summary>
public sealed class DiagramNode
{
    internal DiagramNode(DagVariable variable, string label, PointD center, SizeD size, DiagramView view)
    {
        Variable = variable;
        Label = label;
        Center = center;
        Bounds = new(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);
        IsTreatment = variable == view.Treatment;
        IsOutcome = variable == view.Outcome;
        IsAdjusted = view.Adjusted.Contains(variable);
    }

    /// <summary>Gets the original declaration.</summary>
    public DagVariable Variable { get; }

    /// <summary>Gets the original label with its line breaks, before wrapping.</summary>
    public string Label { get; }

    /// <summary>Gets whether this variable carries the treatment label.</summary>
    public bool IsTreatment { get; }

    /// <summary>Gets whether this variable carries the outcome label.</summary>
    public bool IsOutcome { get; }

    /// <summary>Gets whether this variable has a second outline as a member of the checked adjustment set.</summary>
    public bool IsAdjusted { get; }

    /// <summary>Gets the center in page coordinates.</summary>
    public PointD Center { get; }

    /// <summary>Gets the rectangle along the center of the outline stroke.</summary>
    public RectD Bounds { get; }
}

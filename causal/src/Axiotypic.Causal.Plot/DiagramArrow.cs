// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>A directed arrow between two node boundaries.</summary>
public sealed class DiagramArrow
{
    internal DiagramArrow(DagVariable from, DagVariable to, ImmutableArray<PointD> points, bool isHighlighted)
    {
        From = from;
        To = to;
        Points = points;
        IsHighlighted = isHighlighted;
    }

    /// <summary>Gets the cause.</summary>
    public DagVariable From { get; }

    /// <summary>Gets the effect.</summary>
    public DagVariable To { get; }

    /// <summary>Gets the route from the cause's outline to the arrow tip on the effect's outline.</summary>
    public ImmutableArray<PointD> Points { get; }

    /// <summary>Gets whether the arrow lies on the highlighted trail.</summary>
    public bool IsHighlighted { get; }
}

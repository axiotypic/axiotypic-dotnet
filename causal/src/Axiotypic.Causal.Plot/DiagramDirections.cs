// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>Converts between the page and a layout that always runs from top to bottom. Each method is its own inverse.</summary>
internal static class DiagramDirections
{
    internal static PointD Turn(this DiagramDirection direction, PointD point) =>
        direction == DiagramDirection.LeftToRight ? new(point.Y, point.X) : point;

    internal static SizeD Turn(this DiagramDirection direction, SizeD size) =>
        direction == DiagramDirection.LeftToRight ? new(size.Height, size.Width) : size;
}

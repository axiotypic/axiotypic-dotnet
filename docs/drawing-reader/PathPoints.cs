// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>Stands in for the internal helper that <c>SvgTrack</c> calls. <see cref="Path2D.EnumerateSegments"/> is public.</summary>
internal static class PathPoints
{
    internal static int PointCount(this PathCommand command) => command switch
    {
        PathCommand.Move or PathCommand.Line => 1,
        PathCommand.Quadratic => 2,
        PathCommand.Cubic => 3,
        PathCommand.Close => 0,
        _ => throw new NotSupportedException($"Unknown path command {command}."),
    };
}

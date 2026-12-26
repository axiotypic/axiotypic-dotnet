// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>One step of a <see cref="Path2D"/>. Each step uses the next few points of the path.</summary>
public enum PathCommand : byte
{
    /// <summary>Starts a contour. Uses one point.</summary>
    Move,

    /// <summary>Draws a straight line. Uses one point, the end.</summary>
    Line,

    /// <summary>Draws a curve with one control point. Uses two points, the control point and the end.</summary>
    Quadratic,

    /// <summary>Draws a curve with two control points. Uses three points, the control points and the end.</summary>
    Cubic,

    /// <summary>Joins the contour back to its start. Uses no points.</summary>
    Close,
}

internal static class PathCommandExtensions
{
    internal static int PointCount(this PathCommand command)
    {
        return command switch
        {
            PathCommand.Move or PathCommand.Line => 1,
            PathCommand.Quadratic => 2,
            PathCommand.Cubic => 3,
            PathCommand.Close => 0,
            _ => throw new InvalidOperationException($"Unknown path command {command}."),
        };
    }
}

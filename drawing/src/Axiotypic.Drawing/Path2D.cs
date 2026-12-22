// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>An immutable shape made of contours. Make one with a <see cref="PathBuilder"/>.</summary>
/// <remarks>
/// <para>
/// Every contour starts with <see cref="PathCommand.Move"/> and has at least one more command. Curves stay curves
/// until a renderer needs straight edges.
/// </para>
/// <para>
/// A contour is open unless it ends with <see cref="PathCommand.Close"/>. A fill treats an open contour as if a line
/// joined its ends. A stroke does not draw that line. Threads can share a path.
/// </para>
/// </remarks>
public sealed class Path2D
{
    private readonly PathCommand[] _commands;
    private readonly PointD[] _points;

    internal Path2D(PathCommand[] commands, PointD[] points, FillRule fillRule)
    {
        _commands = commands;
        _points = points;
        FillRule = fillRule;
        Bounds = PathBounds.Measure(commands, points);
    }

    /// <summary>Gets the rule that decides which points are inside.</summary>
    public FillRule FillRule { get; }

    /// <summary>Gets the commands in drawing order.</summary>
    public ReadOnlySpan<PathCommand> Commands => _commands;

    /// <summary>Gets the points that the commands use, in the same order.</summary>
    public ReadOnlySpan<PointD> Points => _points;

    /// <summary>Gets the smallest level rectangle around the shape, or no value for an empty path.</summary>
    /// <remarks>
    /// This measures the curves themselves, so a control point outside the shape does not enlarge it. It does not
    /// include the width of a stroke. It is accurate to the rounding of a double.
    /// </remarks>
    public RectD? Bounds { get; }
}

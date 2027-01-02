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
/// <para>
/// To read a path, use <see cref="EnumerateSegments"/>, which gives each command with its points. Each command uses zero
/// to three points. Even when the spans have the same length, <c>Points[i]</c> may belong to a different command than
/// <c>Commands[i]</c>.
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
    /// <remarks>
    /// The span is a view of the path and copies nothing. It never changes, and it stays valid for as long as you can
    /// hold it. Call <see cref="ReadOnlySpan{T}.ToArray"/> to keep the commands in a field or a collection.
    /// </remarks>
    public ReadOnlySpan<PathCommand> Commands => _commands;

    /// <summary>Gets the points that the commands use, in the same order.</summary>
    /// <remarks>
    /// <para>
    /// Each command uses zero to three points, as <see cref="PathCommand"/> describes. Even when the spans have the same
    /// length, <c>Points[i]</c> may belong to a different command than <c>Commands[i]</c>. <see cref="EnumerateSegments"/>
    /// pairs them.
    /// </para>
    /// <para>The span is a view of the path, and lasts as long as the one from <see cref="Commands"/>.</para>
    /// </remarks>
    public ReadOnlySpan<PointD> Points => _points;

    /// <summary>Gets the bounds of the shape along each axis, or no value for an empty path.</summary>
    /// <remarks>
    /// The bounds measure the curves themselves and exclude the stroke. A control point outside the shape does
    /// not enlarge the bounds. An edge that a double cannot hold exactly rounds outward, so the bounds never stop
    /// short of a curve.
    /// </remarks>
    public RectD? Bounds { get; }

    /// <summary>Goes through the commands in drawing order, each with the points it uses.</summary>
    /// <remarks>
    /// A segment leaves out the point where its line or curve starts, which is the last point of the segment before.
    /// The points of all the segments, one after another, are exactly <see cref="Points"/>. An empty path has no
    /// segments.
    /// </remarks>
    /// <returns>An enumerator for a <see langword="foreach"/> loop, which allocates nothing.</returns>
    public PathSegmentEnumerator EnumerateSegments()
    {
        return new(_commands, _points);
    }
}

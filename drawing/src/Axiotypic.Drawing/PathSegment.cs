// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>One command of a <see cref="Path2D"/> with the points it uses.</summary>
/// <remarks>
/// <para>
/// A segment is a view of the path and copies no points. You can keep one for as long as you like. It never changes,
/// and it keeps the points of its path in memory. Two segments are equal if they are the same step of the same path.
/// </para>
/// <para>
/// Get segments from <see cref="Path2D.EnumerateSegments"/>. The default value, which LINQ's <c>FirstOrDefault</c> returns
/// for an empty path, has the command <see cref="PathCommand.Move"/> but no points.
/// </para>
/// </remarks>
public readonly record struct PathSegment
{
    private readonly PointD[]? _points;
    private readonly int _start;
    private readonly int _count;

    internal PathSegment(PathCommand command, PointD[] points, int start, int count)
    {
        Command = command;
        _points = points;
        _start = start;
        _count = count;
    }

    /// <summary>Gets the command.</summary>
    public PathCommand Command { get; }

    /// <summary>Gets the points that the command uses, in drawing order.</summary>
    /// <remarks>
    /// <para>
    /// In a segment from <see cref="Path2D.EnumerateSegments"/>, <see cref="PathCommand.Move"/> and
    /// <see cref="PathCommand.Line"/> have one point, <see cref="PathCommand.Quadratic"/> has two and
    /// <see cref="PathCommand.Cubic"/> has three. Control points come first and the end comes last.
    /// <see cref="PathCommand.Close"/> has none. The default segment has none either, although its command is
    /// <see cref="PathCommand.Move"/>.
    /// </para>
    /// <para>
    /// The point where a line or curve starts is not included. It is the last point of the segment before. A close
    /// draws a line from there to the point of the latest move.
    /// </para>
    /// </remarks>
    public ReadOnlySpan<PointD> Points => new(_points, _start, _count);
}

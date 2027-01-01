// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.Drawing;

/// <summary>Goes through the commands of a <see cref="Path2D"/>, each with the points it uses.</summary>
/// <remarks>
/// Get one from <see cref="Path2D.EnumerateSegments"/>. A loop over it allocates nothing. Using it as an
/// <see cref="IEnumerable{T}"/>, as LINQ and the F# <c>Seq</c> functions do, allocates a few small objects for the whole
/// path and none for each segment. The default value has no segments.
/// </remarks>
public struct PathSegmentEnumerator : IEnumerable<PathSegment>, IEnumerator<PathSegment>
{
    private readonly PathCommand[]? _commands;
    private readonly PointD[] _points;
    private int _nextCommand;
    private int _nextPoint;

    internal PathSegmentEnumerator(PathCommand[] commands, PointD[] points)
    {
        _commands = commands;
        _points = points;
    }

    /// <summary>Gets the segment that the last call to <see cref="MoveNext"/> reached.</summary>
    /// <remarks>Do not use it before the first call, or after a call that returned <see langword="false"/>.</remarks>
    public PathSegment Current { get; private set; }

    readonly object IEnumerator.Current => Current;

    /// <summary>Moves to the next segment.</summary>
    /// <returns><see langword="false"/> if there are no more.</returns>
    public bool MoveNext()
    {
        if (_commands is null || _nextCommand == _commands.Length)
        {
            Current = default;
            return false;
        }

        var command = _commands[_nextCommand++];
        var count = command.PointCount();
        Current = new(command, _points, _nextPoint, count);
        _nextPoint += count;
        return true;
    }

    /// <summary>Returns a copy of this enumerator, so that a loop can use it.</summary>
    /// <remarks>The copy continues from the same position. Moving one does not move the other.</remarks>
    public readonly PathSegmentEnumerator GetEnumerator()
    {
        return this;
    }

    readonly IEnumerator<PathSegment> IEnumerable<PathSegment>.GetEnumerator()
    {
        return this;
    }

    readonly IEnumerator IEnumerable.GetEnumerator()
    {
        return this;
    }

    void IEnumerator.Reset()
    {
        Current = default;
        _nextCommand = 0;
        _nextPoint = 0;
    }

    readonly void IDisposable.Dispose()
    {
    }
}

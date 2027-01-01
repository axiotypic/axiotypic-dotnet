// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>A line on the page that can have a gap for one label.</summary>
/// <remarks>Places along the line are lengths from its first point.</remarks>
internal sealed class LabeledLine
{
    private readonly PointD[] _points;

    // The length of the line up to each point.
    private readonly double[] _lengths;

    /// <summary>Creates a line from at least two points. A closed line gives its first point again at the end.</summary>
    public LabeledLine(PointD[] points, bool isClosed)
    {
        _points = points;
        _lengths = new double[points.Length];
        for (var i = 1; i < points.Length; i++)
        {
            _lengths[i] = _lengths[i - 1] + double.Hypot(points[i].X - points[i - 1].X, points[i].Y - points[i - 1].Y);
        }

        IsClosed = isClosed;
    }

    public bool IsClosed { get; }

    public double Length => _lengths[^1];

    public ReadOnlySpan<PointD> Points => _points;

    /// <summary>Gets where to try a label first: the middle of an open line, or the highest point of a closed one.</summary>
    /// <remarks>
    /// The first point of a closed line says nothing to a reader. At the highest point the line is level, like its label, and the
    /// labels of lines around each other are one above the other.
    /// </remarks>
    public double FindFirstPlace()
    {
        if (!IsClosed)
        {
            return Length / 2;
        }

        var highest = 0;
        for (var i = 1; i < _points.Length; i++)
        {
            // The page counts down from the top.
            if (_points[i].Y < _points[highest].Y)
            {
                highest = i;
            }
        }

        return _lengths[highest];
    }

    /// <summary>Returns the point at a place from zero to the length of the line.</summary>
    public PointD PointAt(double place) => PointAt(SegmentAt(place), place);

    /// <summary>Finds the part of the line around a place that is inside a box.</summary>
    /// <param name="place">A place whose point is inside the box.</param>
    /// <param name="box">The box.</param>
    /// <returns>
    /// The part, or null if the line does not leave the box at both ends. On a closed line the part can start below zero or end above
    /// the length.
    /// </returns>
    public HiddenPart? FindInside(double place, RectD box)
    {
        var segment = SegmentAt(place);
        return Leave(1) is { } end && Leave(-1) is { } start
            ? new(start.Place, end.Place, start.Segment, end.Segment)
            : null;

        (double Place, int Segment)? Leave(int direction)
        {
            var from = PointAt(segment, place);
            var (at, turns) = (segment, 0.0);
            for (var count = 0; count < _points.Length; count++)
            {
                var next = direction > 0 ? at + 1 : at;
                var to = _points[next];
                if (!Contains(box, to))
                {
                    var (_, share) = Clip(from, to, box) ?? (0, 0);
                    var start = count == 0 ? place : _lengths[direction > 0 ? at : at + 1];
                    return (start + (share * (_lengths[next] - start)) + turns, at);
                }

                from = to;
                at += direction;
                if (at < 0 || at == _points.Length - 1)
                {
                    if (!IsClosed)
                    {
                        return null;
                    }

                    at = direction > 0 ? 0 : _points.Length - 2;
                    turns += direction * Length;
                }
            }

            return null;
        }
    }

    /// <summary>Adds the line to a path, without the part that a label hides.</summary>
    public void AddTo(PathBuilder path, HiddenPart? hidden)
    {
        if (hidden is not { } part)
        {
            // Do not use the length, which overflows on the largest pages.
            path.MoveTo(_points[0]);
            foreach (var point in Points[1..])
            {
                path.LineTo(point);
            }
        }
        else if (!IsClosed)
        {
            Add(0, part.Start, isNew: true);
            Add(part.End, Length, isNew: true);
        }
        else if (part.Start < 0)
        {
            Add(part.End, part.Start + Length, isNew: true);
        }
        else if (part.End > Length)
        {
            Add(part.End - Length, part.Start, isNew: true);
        }
        else
        {
            // Go on through the first point, which is not an end.
            Add(part.End, Length, isNew: true);
            Add(0, part.Start, isNew: false);
        }

        void Add(double from, double to, bool isNew)
        {
            var (first, last) = (SegmentAt(from), SegmentAt(to));
            if (isNew)
            {
                path.MoveTo(PointAt(first, from));
            }

            for (var i = first + 1; i <= last; i++)
            {
                path.LineTo(_points[i]);
            }

            path.LineTo(PointAt(last, to));
        }
    }

    /// <summary>Says whether any part of a straight line is inside a box.</summary>
    public static bool Meets(PointD from, PointD to, RectD box) => Clip(from, to, box) is not null;

    private static bool Contains(RectD box, PointD point) =>
        point.X >= box.X && point.X <= box.Right && point.Y >= box.Y && point.Y <= box.Bottom;

    /// <summary>Finds the part of a straight line that is inside a box, as two shares of the line.</summary>
    /// <remarks>Follows Liang and Barsky, https://doi.org/10.1145/357332.357333.</remarks>
    private static (double Start, double End)? Clip(PointD from, PointD to, RectD box)
    {
        var (start, end) = (0.0, 1.0);
        return Narrow(from.X, to.X, box.X, box.Right) && Narrow(from.Y, to.Y, box.Y, box.Bottom) ? (start, end) : null;

        bool Narrow(double first, double second, double low, double high)
        {
            var change = second - first;
            if (change == 0)
            {
                return first >= low && first <= high;
            }

            var (enter, leave) = ((low - first) / change, (high - first) / change);
            if (change < 0)
            {
                (enter, leave) = (leave, enter);
            }

            (start, end) = (Math.Max(start, enter), Math.Min(end, leave));
            return start <= end;
        }
    }

    private int SegmentAt(double place)
    {
        var index = Array.BinarySearch(_lengths, place);
        return Math.Clamp(index < 0 ? ~index - 1 : index, 0, _points.Length - 2);
    }

    private PointD PointAt(int segment, double place)
    {
        var (from, to) = (_points[segment], _points[segment + 1]);
        var length = _lengths[segment + 1] - _lengths[segment];
        var share = length == 0 ? 0 : (place - _lengths[segment]) / length;

        // Measure from the nearer end, so that each end gives its own point.
        return share <= 0.5
            ? new(from.X + (share * (to.X - from.X)), from.Y + (share * (to.Y - from.Y)))
            : new(to.X - ((1 - share) * (to.X - from.X)), to.Y - ((1 - share) * (to.Y - from.Y)));
    }
}

/// <summary>The part of a line that its label hides.</summary>
/// <param name="Start">Where it starts.</param>
/// <param name="End">Where it ends.</param>
/// <param name="First">The segment that it starts in, which is the index of the point before.</param>
/// <param name="Last">The segment that it ends in. On a closed line it can be before the first.</param>
internal readonly record struct HiddenPart(double Start, double End, int First, int Last)
{
    public double Length => End - Start;

    /// <summary>Says whether the part goes through a segment.</summary>
    public bool Includes(int segment) =>
        First <= Last ? segment >= First && segment <= Last : segment >= First || segment <= Last;
}

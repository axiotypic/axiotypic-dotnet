// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>Follows the points of a stroke and treats points that nearly touch as one.</summary>
/// <remarks>
/// A pen turns with every segment, however short. Two points that nearly touch can round to different numbers, and the
/// tiny segment between them can then point anywhere. It would cut a corner off or turn an end around.
/// </remarks>
/// <param name="nearby">How close two points must be to count as one.</param>
internal struct SvgTrack(double nearby)
{
    private PointD _start;
    private PointD _last;

    /// <summary>Moves a point onto the one before it, or onto the start of its contour, if it nearly touches that.</summary>
    internal PointD Next(PointD point, bool startsContour)
    {
        if (startsContour)
        {
            _start = point;
        }
        else if (Distance(point, _last) < nearby)
        {
            point = _last;
        }
        else if (Distance(point, _start) < nearby)
        {
            point = _start;
        }

        _last = point;
        return point;
    }

    /// <summary>Finds the shortest distance between neighboring points that the file keeps apart.</summary>
    /// <returns>Infinity if there are none.</returns>
    internal readonly double Shortest(Path2D path)
    {
        var track = new SvgTrack(nearby);
        var shortest = double.PositiveInfinity;
        var points = path.Points;
        foreach (var command in path.Commands)
        {
            var count = command switch
            {
                PathCommand.Move or PathCommand.Line => 1,
                PathCommand.Quadratic => 2,
                PathCommand.Cubic => 3,
                PathCommand.Close or _ => 0,
            };
            if (count == 0)
            {
                Measure(track._last, track._start);
            }

            foreach (var point in points[..count])
            {
                var last = track._last;
                var next = track.Next(point, command == PathCommand.Move);
                if (command != PathCommand.Move)
                {
                    Measure(last, next);
                }
            }

            points = points[count..];
        }

        return shortest;

        void Measure(PointD from, PointD to)
        {
            if (Distance(from, to) is > 0 and var distance)
            {
                shortest = Math.Min(shortest, distance);
            }
        }
    }

    private static double Distance(PointD a, PointD b)
    {
        return double.Hypot(a.X - b.X, a.Y - b.Y);
    }
}

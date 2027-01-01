// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>One cell of a surface, cut at the sides of the box and seen from one direction.</summary>
/// <remarks>
/// Four corners seldom lie in one plane, so a cell is four triangles that meet at the mean of its corners. Edge k runs from corner k to
/// the next corner, and triangle k stands on it. The corners are at the lower x and y, the higher x, the higher x and y, and the
/// higher y.
/// </remarks>
internal sealed class SurfaceCell
{
    public const int LowerYEdge = 0;
    public const int HigherXEdge = 1;
    public const int HigherYEdge = 2;
    public const int LowerXEdge = 3;
    public const int Edges = 4;

    // Shares of the width of the box, far below what a page can show and far above the error of a projection.
    private const double DepthSlack = 1e-9;
    private const double LeastArea = 1e-12;

    private readonly BoxPoint[] _corners;
    private readonly SeenPoint[] _seen;
    private readonly SurfaceView _view;

    // The part of each triangle inside the box, or null when the outline of the cell is enough to paint it. Only these are safe for a
    // calculation with areas and depths, because a corner can be too far outside the box for one.
    private readonly SeenPoint[][]? _pieces;

    public SurfaceCell(BoxPoint[] corners, SurfaceView view)
    {
        _corners = corners;
        _view = view;
        _seen = Array.ConvertAll(corners, view.See);
        var middle = new BoxPoint(
            corners.Sum(corner => corner.U / Edges), corners.Sum(corner => corner.V / Edges), corners.Sum(corner => corner.W / Edges));

        bool turnsRight = false, turnsLeft = false;
        for (var i = 0; i < Edges; i++)
        {
            var turn = SeenPoint.Cross(_seen[i], _seen[Next(i)], _seen[Next(Next(i))]);
            turnsRight |= turn > 0;
            turnsLeft |= turn < 0;
        }

        // Without both turns the outline is convex on the page, and the triangles fill it exactly. With both the cell is folded.
        if ((turnsRight && turnsLeft) || !corners.All(corner => corner.IsInside))
        {
            _pieces = new SeenPoint[Edges][];
            for (var i = 0; i < Edges; i++)
            {
                _pieces[i] = [.. Cut([corners[i], corners[Next(i)], middle]).Select(view.See)];
            }
        }
    }

    /// <summary>Returns the area to paint, or null when none is inside the box.</summary>
    public Path2D? Outline(SurfaceProjection projection)
    {
        var path = new PathBuilder();
        if (_pieces is null)
        {
            Add(_seen);
            return path.Build();
        }

        var isEmpty = true;
        foreach (var piece in _pieces)
        {
            var area = 0.0;
            for (var i = 2; i < piece.Length; i++)
            {
                area += SeenPoint.Cross(piece[0], piece[i - 1], piece[i]);
            }

            if (area != 0)
            {
                // Each piece must run the same way around. Otherwise two that overlap would cancel.
                Add(area > 0 ? piece : [.. piece.Reverse()]);
                isEmpty = false;
            }
        }

        return isEmpty ? null : path.Build();

        void Add(SeenPoint[] points)
        {
            path.MoveTo(projection.ToPage(points[0]));
            foreach (var point in points.Skip(1))
            {
                path.LineTo(projection.ToPage(point));
            }

            path.Close();
        }
    }

    /// <summary>Returns the parts of some edges that are inside the box, or null when there are none.</summary>
    /// <param name="projection">Where the box is on the page.</param>
    /// <param name="chosen">Whether to draw each edge.</param>
    /// <param name="hide">Whether to leave out the parts that this cell itself hides.</param>
    public Path2D? Trace(SurfaceProjection projection, ReadOnlySpan<bool> chosen, bool hide)
    {
        // Start after an edge that is left out, so that neighboring edges make one line.
        var first = 0;
        while (first < Edges - 1 && chosen[(first + Edges - 1) % Edges])
        {
            first++;
        }

        var path = new PathBuilder();
        var (isEmpty, goesOn) = (true, false);
        for (var i = first; i < first + Edges; i++)
        {
            var edge = i % Edges;
            if (!chosen[edge] || CutEdge(edge) is not { } line)
            {
                goesOn = false;
                continue;
            }

            foreach (var (start, end) in hide ? FindVisible(line, edge) : [(0, 1)])
            {
                if (!goesOn || start > 0 || !line.StartsAtCorner)
                {
                    path.MoveTo(projection.ToPage(BoxPoint.Between(line.From, line.To, start)));
                }

                path.LineTo(projection.ToPage(BoxPoint.Between(line.From, line.To, end)));
                isEmpty = false;
                goesOn = end >= 1 && line.EndsAtCorner;
            }
        }

        return isEmpty ? null : path.Build();
    }

    private static int Next(int corner) => (corner + 1) % Edges;

    /// <summary>Returns the part of an edge inside the box, or null when there is none.</summary>
    private EdgePart? CutEdge(int edge)
    {
        var (from, to) = (_corners[edge], _corners[Next(edge)]);
        var (start, end) = (0.0, 1.0);
        for (var axis = 0; axis < BoxPoint.Axes; axis++)
        {
            var (first, last) = (from.Coordinate(axis), to.Coordinate(axis));
            Narrow(BoxPoint.Limit + first, BoxPoint.Limit + last, ref start, ref end);
            Narrow(BoxPoint.Limit - first, BoxPoint.Limit - last, ref start, ref end);
        }

        return start < end
            ? new(BoxPoint.Between(from, to, start), BoxPoint.Between(from, to, end), start == 0, end == 1)
            : null;
    }

    /// <summary>Finds the parts of an edge that the cell itself does not hide, as shares of its length in increasing order.</summary>
    private List<(double Start, double End)> FindVisible(EdgePart line, int edge)
    {
        // A cell with a convex outline has its edges around it, and hides none of them.
        List<(double Start, double End)> parts = [(0, 1)];
        for (var triangle = 0; _pieces is not null && triangle < Edges; triangle++)
        {
            if (triangle != edge && FindHidden(_view.See(line.From), _view.See(line.To), _pieces[triangle]) is { } hidden)
            {
                parts = [.. parts.SelectMany(part => Without(part, hidden))];
            }
        }

        return parts;

        static IEnumerable<(double Start, double End)> Without((double Start, double End) part, (double Start, double End) hidden)
        {
            if (hidden.Start >= part.End || hidden.End <= part.Start)
            {
                yield return part;
                yield break;
            }

            if (hidden.Start > part.Start)
            {
                yield return (part.Start, hidden.Start);
            }

            if (hidden.End < part.End)
            {
                yield return (hidden.End, part.End);
            }
        }
    }

    /// <summary>Finds the part of a line that a flat, convex piece covers, or null.</summary>
    private static (double Start, double End)? FindHidden(SeenPoint from, SeenPoint to, SeenPoint[] piece)
    {
        // Take the depth from the largest triangle in the piece, where rounding matters least.
        var (a, largest, widest) = (piece.Length > 0 ? piece[0] : default, 0.0, 0);
        for (var i = 2; i < piece.Length; i++)
        {
            var size = SeenPoint.Cross(a, piece[i - 1], piece[i]);
            (largest, widest) = Math.Abs(size) > Math.Abs(largest) ? (size, i) : (largest, widest);
        }

        if (Math.Abs(largest) < LeastArea)
        {
            // It is empty or seen end on, so it covers nothing.
            return null;
        }

        var (start, end) = (0.0, 1.0);
        for (var i = 0; i < piece.Length; i++)
        {
            var (p, q) = (piece[i], piece[(i + 1) % piece.Length]);
            Narrow(SeenPoint.Cross(p, q, from) / largest, SeenPoint.Cross(p, q, to) / largest, ref start, ref end);
        }

        // Both the line and the piece are flat, so the distance between them changes evenly along the line.
        var (b, c) = (piece[widest - 1], piece[widest]);
        Narrow(from.Depth - DepthAt(from) - DepthSlack, to.Depth - DepthAt(to) - DepthSlack, ref start, ref end);
        return start < end ? (start, end) : null;

        double DepthAt(SeenPoint point)
        {
            var second = SeenPoint.Cross(a, point, c) / largest;
            var third = SeenPoint.Cross(a, b, point) / largest;
            return a.Depth + (second * (b.Depth - a.Depth)) + (third * (c.Depth - a.Depth));
        }
    }

    /// <summary>Keeps the part of a line where an amount that changes evenly along it is not negative.</summary>
    /// <param name="from">The amount at the start of the line.</param>
    /// <param name="to">The amount at its end.</param>
    /// <param name="start">Where the part starts, as a share of the line. It can only grow.</param>
    /// <param name="end">Where the part ends. It can only shrink, and ends up before the start when nothing is left.</param>
    private static void Narrow(double from, double to, ref double start, ref double end)
    {
        if (from < 0 && to < 0)
        {
            (start, end) = (1, 0);
        }
        else if (from < 0)
        {
            start = Math.Max(start, from / (from - to));
        }
        else if (to < 0)
        {
            end = Math.Min(end, from / (from - to));
        }
    }

    /// <summary>Returns the part of a flat shape inside the box, going around it in the same direction.</summary>
    private static List<BoxPoint> Cut(List<BoxPoint> shape)
    {
        for (var axis = 0; axis < BoxPoint.Axes; axis++)
        {
            shape = CutSide(CutSide(shape, axis, 1), axis, -1);
        }

        return shape;

        // See Sutherland and Hodgman, "Reentrant polygon clipping", https://doi.org/10.1145/360767.360802.
        static List<BoxPoint> CutSide(List<BoxPoint> shape, int axis, int side)
        {
            if (shape.All(IsInside))
            {
                return shape;
            }

            var kept = new List<BoxPoint>(shape.Count + 1);
            for (var i = 0; i < shape.Count; i++)
            {
                var (point, next) = (shape[i], shape[(i + 1) % shape.Count]);
                if (IsInside(point))
                {
                    kept.Add(point);
                }

                if (IsInside(point) != IsInside(next))
                {
                    var (from, to) = (point.Coordinate(axis), next.Coordinate(axis));
                    var limit = side * BoxPoint.Limit;
                    kept.Add(BoxPoint.Between(point, next, (limit - from) / (to - from)).With(axis, limit));
                }
            }

            return kept;

            bool IsInside(BoxPoint point) => side * point.Coordinate(axis) <= BoxPoint.Limit;
        }
    }

    /// <summary>The part of an edge inside the box.</summary>
    /// <param name="From">Its start, on the way around the cell.</param>
    /// <param name="To">Its end.</param>
    /// <param name="StartsAtCorner">Whether it starts where the edge does.</param>
    /// <param name="EndsAtCorner">Whether it ends where the edge does.</param>
    private readonly record struct EdgePart(BoxPoint From, BoxPoint To, bool StartsAtCorner, bool EndsAtCorner);
}

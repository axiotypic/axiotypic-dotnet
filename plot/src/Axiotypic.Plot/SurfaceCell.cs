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

    private readonly SurfaceView _view;
    private readonly BoxLine?[] _edges;

    // The corners on the page, which are enough to paint a cell with a convex outline. Any other cell has pieces instead.
    private readonly SeenPoint[] _outline = [];

    // The part of each triangle inside the box.
    private readonly SeenPoint[][]? _pieces;

    /// <summary>Makes a cell that is wholly inside the box.</summary>
    public SurfaceCell(BoxPoint[] corners, SurfaceView view)
    {
        _view = view;
        _edges = [.. corners.Select((corner, i) => (BoxLine?)new BoxLine(corner, corners[Next(i)], true))];
        _outline = Array.ConvertAll(corners, view.See);

        bool turnsRight = false, turnsLeft = false;
        for (var i = 0; i < Edges; i++)
        {
            var turn = SeenPoint.Cross(_outline[i], _outline[Next(i)], _outline[Next(Next(i))]);
            turnsRight |= turn > 0;
            turnsLeft |= turn < 0;
        }

        // Without both turns the outline is convex on the page, and the triangles fill it exactly. With both the cell is folded.
        if (turnsRight && turnsLeft)
        {
            var middle = view.See(new(
                corners.Average(corner => corner.U), corners.Average(corner => corner.V), corners.Average(corner => corner.W)));
            _pieces = [.. _outline.Select((corner, i) => new[] { corner, _outline[Next(i)], middle })];
        }
    }

    /// <summary>Makes a cell that the limits cut.</summary>
    public SurfaceCell(ExactPoint[] corners, SurfaceBox box, SurfaceView view)
    {
        _view = view;
        var middle = ExactPoint.Mean(corners);
        var cuts = box.FindCuts(corners);
        _edges = [.. corners.Select((corner, i) => box.Cut(corner, corners[Next(i)], cuts))];
        _pieces = [.. corners.Select((corner, i) => box.Cut([corner, corners[Next(i)], middle], cuts).Select(view.See).ToArray())];
    }

    /// <summary>Returns the area to paint, or null when none is inside the box.</summary>
    public Path2D? Outline(SurfaceProjection projection)
    {
        var path = new PathBuilder();
        if (_pieces is null)
        {
            Add(_outline);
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
            if (!chosen[edge] || _edges[edge] is not { } line)
            {
                goesOn = false;
                continue;
            }

            foreach (var (start, end) in hide ? FindVisible(line, edge) : [(0, 1)])
            {
                if (!goesOn || start > 0)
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

    /// <summary>Finds the parts of an edge that the cell itself does not hide, as shares of its length in increasing order.</summary>
    private List<(double Start, double End)> FindVisible(BoxLine line, int edge)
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
}

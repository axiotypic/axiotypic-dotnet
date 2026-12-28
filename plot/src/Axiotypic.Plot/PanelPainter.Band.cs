// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

internal static partial class PanelPainter
{
    // Trace each run once, along the first boundary and back along the second. Filling adjacent strips
    // individually would leave seams where two translucent strips meet.
    private static Path2D MakeBand(PreparedLayer layer, PlotScale x, PlotScale y, CancellationToken cancellationToken)
    {
        var path = new PathBuilder();
        var points = new List<PointD>();
        var polygon = new List<ExactPlace>();
        var scratch = new List<ExactPlace>();
        foreach (var run in layer.Runs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (run.Length < 2)
            {
                continue;
            }

            if (TryPlace(run))
            {
                Draw(points);
                continue;
            }

            polygon.Clear();
            var end = run.Start + run.Length;
            for (var row = run.Start; row < end; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                polygon.Add(ReadCut(layer, row, x, y));
            }

            var hasWidth = false;
            for (var row = end - 1; row >= run.Start; row--)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var point = polygon[row - run.Start];
                var other = y.ToCut(layer.Channels[2].ReadExact(row));
                hasWidth |= point.Y != other;
                polygon.Add(new(point.X, other));
            }

            if (!hasWidth)
            {
                continue;
            }

            // Clip the polygon before anything is rounded to a position. A vertex outside the panel can be too far
            // away to project, and rounding it first can move the intersection with a limit.
            Clip(x.CutLimits.Start, horizontal: true, minimum: true);
            Clip(x.CutLimits.End, horizontal: true, minimum: false);
            Clip(y.CutLimits.Start, horizontal: false, minimum: true);
            Clip(y.CutLimits.End, horizontal: false, minimum: false);
            points.Clear();
            foreach (var vertex in polygon)
            {
                cancellationToken.ThrowIfCancellationRequested();
                points.Add(new(x.PositionOfCut(vertex.X), y.PositionOfCut(vertex.Y)));
            }

            Draw(points);
        }

        return path.Build();

        // Most bands lie inside the limits. Their vertices need no exact arithmetic. Returns false when one is outside, or
        // when the bounds are equal in every row.
        bool TryPlace(RowRun run)
        {
            points.Clear();
            CollectionsMarshal.SetCount(points, 2 * run.Length);
            var vertices = CollectionsMarshal.AsSpan(points);
            var hasWidth = false;
            for (var i = 0; i < run.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = run.Start + i;
                if (x.Place(layer.Channels[0], row, out var left) != 0
                    || y.Place(layer.Channels[1], row, out var lower) != 0
                    || y.Place(layer.Channels[2], row, out var upper) != 0)
                {
                    return false;
                }

                hasWidth |= lower != upper;
                vertices[i] = new(left, lower);
                vertices[^(i + 1)] = new(left, upper);
            }

            return hasWidth;
        }

        void Draw(List<PointD> vertices)
        {
            if (vertices.Count < 3)
            {
                return;
            }

            path.MoveTo(vertices[0]);
            foreach (var vertex in CollectionsMarshal.AsSpan(vertices)[1..])
            {
                cancellationToken.ThrowIfCancellationRequested();
                path.LineTo(vertex);
            }

            path.Close();
        }

        // One pass of Sutherland–Hodgman clipping. An edge entering or leaving the half-plane contributes
        // its intersection. An endpoint on the limit is already included as an inside vertex.
        void Clip(ExactNumber limit, bool horizontal, bool minimum)
        {
            if (polygon.Count == 0)
            {
                return;
            }

            scratch.Clear();
            var previous = polygon[^1];
            var previousSide = Side(previous);
            foreach (var current in polygon)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var side = Side(current);
                if (side * previousSide < 0)
                {
                    var from = horizontal ? previous.X : previous.Y;
                    var to = horizontal ? current.X : current.Y;
                    var share = (limit - from) / (to - from);
                    scratch.Add(horizontal
                        ? new(limit, previous.Y + ((current.Y - previous.Y) * share))
                        : new(previous.X + ((current.X - previous.X) * share), limit));
                }

                if (minimum ? side >= 0 : side <= 0)
                {
                    scratch.Add(current);
                }

                (previous, previousSide) = (current, side);
            }

            (polygon, scratch) = (scratch, polygon);

            int Side(ExactPlace point) => (horizontal ? point.X : point.Y).CompareTo(limit);
        }
    }
}

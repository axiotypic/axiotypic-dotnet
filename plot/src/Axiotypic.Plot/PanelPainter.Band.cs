// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

internal static partial class PanelPainter
{
    // Trace each run once, along the lower boundary and back along the upper. Filling adjacent strips
    // individually would leave seams where two translucent strips meet.
    private static Path2D MakeBand(PreparedLayer layer, PlotScale x, PlotScale y, CancellationToken cancellationToken)
    {
        var path = new PathBuilder();
        var polygon = new List<ExactPlace>();
        var scratch = new List<ExactPlace>();
        foreach (var run in layer.Runs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (run.Length < 2)
            {
                continue;
            }

            polygon.Clear();
            var end = run.Start + run.Length;
            for (var row = run.Start; row < end; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                polygon.Add(Read(layer, row));
            }

            var hasWidth = false;
            for (var row = end - 1; row >= run.Start; row--)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var lower = polygon[row - run.Start];
                var upper = layer.Channels[2].ReadExact(row);
                hasWidth |= lower.Y != upper;
                polygon.Add(new(lower.X, upper));
            }

            if (!hasWidth)
            {
                continue;
            }

            // Clip the polygon in source coordinates. A vertex outside the panel can be too far away
            // to project, and rounding it first can move the intersection with a limit.
            Clip(x.Domain.Start, horizontal: true, minimum: true);
            Clip(x.Domain.End, horizontal: true, minimum: false);
            Clip(y.Domain.Start, horizontal: false, minimum: true);
            Clip(y.Domain.End, horizontal: false, minimum: false);
            if (polygon.Count < 3)
            {
                continue;
            }

            path.MoveTo(Project(polygon[0]));
            for (var i = 1; i < polygon.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                path.LineTo(Project(polygon[i]));
            }

            path.Close();
        }

        return path.Build();

        PointD Project(ExactPlace point) => new(x.ToPosition(point.X), y.ToPosition(point.Y));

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

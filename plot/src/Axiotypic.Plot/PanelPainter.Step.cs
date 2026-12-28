// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

internal static partial class PanelPainter
{
    private static Path2D MakeStep(
        PreparedLayer layer, StepPosition position, PlotScale x, PlotScale y, CancellationToken cancellationToken)
    {
        var path = new PathBuilder();
        foreach (var run in layer.Runs)
        {
            var from = Find(run.Start);
            var joined = false;
            if (run.Length == 1 && from.IsInside)
            {
                path.MoveTo(from.Point);
                path.LineTo(from.Point);
            }

            for (var row = run.Start + 1; row < run.Start + run.Length; row++)
            {
                var to = Find(row);
                if (from.SideY == to.SideY && from.Point.Y == to.Point.Y)
                {
                    // A flat interval still has a stroke, even if both x positions project to one pixel.
                    Segment(from, to);
                    from = to;
                    continue;
                }

                var corner = position == StepPosition.Start
                    ? new RowPlace(new(from.Point.X, to.Point.Y), from.SideX, to.SideY)
                    : new RowPlace(new(to.Point.X, from.Point.Y), to.SideX, from.SideY);
                Segment(from, corner);
                Segment(corner, to);
                from = to;
            }

            // Each leg is axis aligned. Clamping its ends clips it exactly unless both ends are
            // outside the same limit. Start a new contour after any excursion outside the panel.
            void Segment(RowPlace start, RowPlace end)
            {
                if (start.IsBeyondTheSameLimitAs(end))
                {
                    joined = false;
                    return;
                }

                if (!joined)
                {
                    path.MoveTo(start.Point);
                }

                path.LineTo(end.Point);
                joined = end.IsInside;
            }
        }

        return path.Build();

        RowPlace Find(int row)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sideX = x.Place(layer.Channels[0], row, out var left);
            var sideY = y.Place(layer.Channels[1], row, out var top);
            return new(new(Clip(x, left, sideX), Clip(y, top, sideY)), sideX, sideY);
        }

        static double Clip(PlotScale scale, double value, int side) =>
            side == 0 ? value : scale.PositionAt(side < 0 ? 0 : 1);
    }
}

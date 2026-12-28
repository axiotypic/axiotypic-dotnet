// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

internal static partial class PanelPainter
{
    private static Path2D MakeEcdf(PreparedLayer layer, PlotScale x, PlotScale y, CancellationToken cancellationToken)
    {
        var path = new PathBuilder();
        if (layer.Runs.IsEmpty)
        {
            return path.Build();
        }

        // Both coordinates increase in data order, even on a reversed axis. The visible part is one path.
        var started = false;
        var left = x.PositionAt(0);
        var share = ExactNumber.FromInteger(0);
        for (var row = 0; row < layer.Channels[0].Length; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var side = x.Place(layer.Channels[0], row, out var at);
            if (side > 0)
            {
                break;
            }

            var next = layer.Channels[1].ReadExact(row);
            if (side == 0)
            {
                Plateau(at);
                if (next.CompareTo(y.Domain.Start) >= 0 && share.CompareTo(y.Domain.End) <= 0)
                {
                    Join(new(at, y.Clamped(share)), new(at, y.Clamped(next)));
                }

                left = at;
            }

            // A jump before the first visible value still sets the height of the first visible step.
            share = next;
        }

        Plateau(x.PositionAt(1));
        return path.Build();

        void Plateau(double right)
        {
            if (left != right && share.CompareTo(y.Domain.Start) >= 0 && share.CompareTo(y.Domain.End) <= 0)
            {
                var top = y.ToPosition(share);
                Join(new(left, top), new(right, top));
            }
        }

        void Join(PointD start, PointD end)
        {
            if (!started)
            {
                path.MoveTo(start);
                started = true;
            }

            path.LineTo(end);
        }
    }
}

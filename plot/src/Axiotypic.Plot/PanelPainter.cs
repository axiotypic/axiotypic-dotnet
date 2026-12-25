// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>Draws a prepared panel once its place on the page is known.</summary>
internal static class PanelPainter
{
    private const double PointRadius = 3;
    private const double LineWidth = 2;
    private const double AxisWidth = 1;

    // Okabe and Ito chose these colors so that people with any common type of color vision can tell them apart. See
    // https://doi.org/10.1038/nmeth.1618. Their yellow is left out, because it is hard to see on white.
    private static readonly ImmutableArray<Rgba32> _colors =
    [
        new(0, 114, 178, 255), new(213, 94, 0, 255), new(0, 158, 115, 255),
        new(204, 121, 167, 255), new(230, 159, 0, 255), new(86, 180, 233, 255),
    ];

    private static readonly Path2D _disc = MakeDisc();

    public static Picture Paint(
        PreparedPanel panel,
        SizeD size,
        RectD area,
        PlotScale? x,
        PlotScale? y,
        ImmutableArray<Tick> xTicks,
        ImmutableArray<Tick> yTicks,
        double tickLength,
        ImmutableArray<PlotDiagnostic>.Builder losses)
    {
        var builder = new PictureBuilder(size);
        builder.FillRectangle(new(0, 0, size.Width, size.Height), Colors.White);
        builder.DrawPath(MakeAxes(area, x, y, xTicks, yTicks, tickLength), new(Colors.Black, AxisWidth));

        // An axis has no scale only when no layer has a row to draw.
        if (x is not null && y is not null)
        {
            for (var i = 0; i < panel.Layers.Length; i++)
            {
                var drawn = new DrawnPositions(panel.Layers[i]);
                Paint(builder, panel.Layers[i], x, y, _colors[i % _colors.Length], drawn);
                drawn.FindLosses(panel, losses);
            }
        }

        return builder.Build();
    }

    private static Path2D MakeAxes(
        RectD area, PlotScale? x, PlotScale? y, ImmutableArray<Tick> xTicks, ImmutableArray<Tick> yTicks, double tickLength)
    {
        var path = new PathBuilder();
        path.MoveTo(new(area.X, area.Y));
        path.LineTo(new(area.X, area.Bottom));
        path.LineTo(new(area.Right, area.Bottom));
        foreach (var tick in xTicks)
        {
            var position = x!.ToPosition(tick.Value);
            path.MoveTo(new(position, area.Bottom));
            path.LineTo(new(position, area.Bottom + tickLength));
        }

        foreach (var tick in yTicks)
        {
            var position = y!.ToPosition(tick.Value);
            path.MoveTo(new(area.X, position));
            path.LineTo(new(area.X - tickLength, position));
        }

        return path.Build();
    }

    private static void Paint(PictureBuilder builder, PreparedLayer layer, PlotScale x, PlotScale y, Rgba32 color, DrawnPositions drawn)
    {
        switch (layer.Kind)
        {
            case MarkKind.Points:
                builder.DrawSymbols(_disc, FindPoints(layer, x, y, drawn), color);
                break;
            case MarkKind.Line:
                // Round ends show a row that has a gap on each side as a dot. A pen with square ends would leave it out.
                builder.DrawPath(MakeLine(layer, x, y, drawn), new(color, LineWidth) { Cap = LineCap.Round, Join = LineJoin.Round });
                break;
            default:
                throw new UnreachableException($"No painter for {layer.Kind}.");
        }
    }

    // A point on a limit is drawn whole. A point outside the limits is not drawn, even if its disc would reach inside.
    private static ReadOnlySpan<PointD> FindPoints(PreparedLayer layer, PlotScale x, PlotScale y, DrawnPositions drawn)
    {
        var points = new PointD[layer.Runs.Sum(static run => run.Length)];
        var count = 0;
        foreach (var run in layer.Runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                // Preparation puts x first and y second.
                if (x.Place(layer.Channels[0], row, out var left) == 0 && y.Place(layer.Channels[1], row, out var top) == 0)
                {
                    points[count++] = new(left, top);
                    drawn.Add(row, points[count - 1]);
                }
            }
        }

        return points.AsSpan(0, count);
    }

    /// <summary>Makes one contour for each part of the line that has no gap and stays inside the limits.</summary>
    /// <remarks>
    /// The line is cut before anything is rounded. A row can be so far outside the limits that it has no position.
    /// </remarks>
    private static Path2D MakeLine(PreparedLayer layer, PlotScale x, PlotScale y, DrawnPositions drawn)
    {
        var path = new PathBuilder();
        foreach (var run in layer.Runs)
        {
            var from = Find(run.Start);

            // Whether the path already ends at the row before.
            var isJoined = false;
            for (var row = run.Start + 1; row < run.Start + run.Length; row++)
            {
                var to = Find(row);
                if (from.IsInside && to.IsInside)
                {
                    // Two equal rows add nothing to a line that is already there. Rows that differ can still share a point.
                    Join(from.Point, to.Point, from.Point == to.Point && Read(layer, row - 1) == Read(layer, row));
                }
                else if (!from.IsBeyondTheSameLimitAs(to))
                {
                    var (start, end) = (Read(layer, row - 1), Read(layer, row));
                    if (TryCut(ref start, ref end))
                    {
                        Join(Place(start), Place(end), start == end);
                    }
                }

                isJoined = to.IsInside;
                from = to;
            }

            if (run.Length == 1 && from.IsInside)
            {
                path.MoveTo(from.Point);
                path.LineTo(from.Point);
            }

            void Join(PointD start, PointD end, bool isSame)
            {
                if (!isJoined)
                {
                    path.MoveTo(start);
                }

                if (!isJoined || !isSame)
                {
                    path.LineTo(end);
                }
            }
        }

        return path.Build();

        RowPlace Find(int row)
        {
            var sideX = x.Place(layer.Channels[0], row, out var left);
            var sideY = y.Place(layer.Channels[1], row, out var top);
            var place = new RowPlace(new(left, top), sideX, sideY);
            if (place.IsInside)
            {
                drawn.Add(row, place.Point);
            }

            return place;
        }

        PointD Place(ExactPlace place)
        {
            return new(x.ToPosition(place.X), y.ToPosition(place.Y));
        }

        // Follows Liang and Barsky, https://doi.org/10.1145/357332.357333.
        bool TryCut(ref ExactPlace from, ref ExactPlace to)
        {
            var (start, end) = (ExactNumber.FromInteger(0), ExactNumber.FromInteger(1));
            if (!x.TryNarrow(from.X, to.X, ref start, ref end) || !y.TryNarrow(from.Y, to.Y, ref start, ref end))
            {
                return false;
            }

            (from, to) = (Along(from, to, start), Along(from, to, end));
            return true;
        }

        static ExactPlace Along(ExactPlace from, ExactPlace to, ExactNumber share)
        {
            return new(from.X + ((to.X - from.X) * share), from.Y + ((to.Y - from.Y) * share));
        }
    }

    private static ExactPlace Read(PreparedLayer layer, int row)
    {
        // Preparation puts x first and y second.
        return new(layer.Channels[0].ReadExact(row), layer.Channels[1].ReadExact(row));
    }

    private static Path2D MakeDisc()
    {
        var path = new PathBuilder();
        path.AddEllipse(new(0, 0), PointRadius, PointRadius);
        return path.Build();
    }

    private readonly record struct ExactPlace(ExactNumber X, ExactNumber Y);

    /// <summary>Where a row is on the page, and on which side of the limits, as <see cref="PlotScale.Place"/> gives them.</summary>
    /// <param name="Point">The point, with no meaning for a row that is outside.</param>
    /// <param name="SideX">The side of the horizontal limits.</param>
    /// <param name="SideY">The side of the vertical limits.</param>
    private readonly record struct RowPlace(PointD Point, int SideX, int SideY)
    {
        public bool IsInside => SideX == 0 && SideY == 0;

        /// <summary>Whether no part of a line between two rows can be inside.</summary>
        public bool IsBeyondTheSameLimitAs(RowPlace other)
        {
            return (SideX != 0 && SideX == other.SideX) || (SideY != 0 && SideY == other.SideY);
        }
    }
}

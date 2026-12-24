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
    private const double RuleWidth = 1;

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
        double tickLength)
    {
        var builder = new PictureBuilder(size);
        builder.FillRectangle(new(0, 0, size.Width, size.Height), Colors.White);
        builder.DrawPath(MakeAxes(area, x, y, xTicks, yTicks, tickLength), new(Colors.Black, AxisWidth));

        for (var i = 0; i < panel.Layers.Length; i++)
        {
            var (layer, color) = (panel.Layers[i], _colors[i % _colors.Length]);
            if (layer.Kind == MarkKind.Rule)
            {
                PaintRule(builder, layer, area, x, y, color);
            }
            else if (x is not null && y is not null)
            {
                // Without both scales, this layer has no row to draw.
                Paint(builder, panel, layer, x, y, color);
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
            var position = x!.PositionAt(tick.Fraction);
            path.MoveTo(new(position, area.Bottom));
            path.LineTo(new(position, area.Bottom + tickLength));
        }

        foreach (var tick in yTicks)
        {
            var position = y!.PositionAt(tick.Fraction);
            path.MoveTo(new(area.X, position));
            path.LineTo(new(area.X - tickLength, position));
        }

        return path.Build();
    }

    private static void PaintRule(
        PictureBuilder builder, PreparedLayer layer, RectD area, PlotScale? x, PlotScale? y, Rgba32 color)
    {
        // A rule needs only the scale of its own axis, so it shows even in a panel with nothing else.
        var value = layer.Channels[0].ReadExact(0);
        var isVertical = layer.Channels[0].Name == "x";
        if ((isVertical ? x : y) is not { } scale || !scale.Contains(value))
        {
            return;
        }

        var position = scale.ToPosition(value);
        var (start, end) = isVertical
            ? (new PointD(position, area.Bottom), new PointD(position, area.Y))
            : (new PointD(area.X, position), new PointD(area.Right, position));
        builder.DrawLine(start, end, new(color, RuleWidth));
    }

    private static void Paint(
        PictureBuilder builder, PreparedPanel panel, PreparedLayer layer, PlotScale x, PlotScale y, Rgba32 color)
    {
        switch (layer.Kind)
        {
            case MarkKind.Points:
                builder.DrawSymbols(_disc, FindPoints(layer, x, y), color);
                break;
            case MarkKind.Line:
                // Round ends show a row that has a gap on each side as a dot. A pen with square ends would leave it out.
                builder.DrawPath(MakeLine(layer, x, y), new(color, LineWidth) { Cap = LineCap.Round, Join = LineJoin.Round });
                break;
            case MarkKind.Bars or MarkKind.Rectangles:
                builder.FillPath(new BarPainter(panel, x, y).MakeBars(layer), color);
                break;
            default:
                throw new UnreachableException($"No painter for {layer.Kind}.");
        }
    }

    // A point on a limit is drawn whole. A point outside the limits is not drawn, even if its disc would reach inside.
    private static PointD[] FindPoints(PreparedLayer layer, PlotScale x, PlotScale y)
    {
        var points = new List<PointD>();
        foreach (var run in layer.Runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                var place = Read(layer, row);
                if (x.Contains(place.X) && y.Contains(place.Y))
                {
                    points.Add(new(x.ToPosition(place.X), y.ToPosition(place.Y)));
                }
            }
        }

        return [.. points];
    }

    /// <summary>Makes one contour for each part of the line that has no gap and stays inside the limits.</summary>
    /// <remarks>
    /// The line is cut before anything is rounded. A row can be so far outside the limits that it has no position.
    /// </remarks>
    private static Path2D MakeLine(PreparedLayer layer, PlotScale x, PlotScale y)
    {
        var path = new PathBuilder();
        foreach (var run in layer.Runs)
        {
            var from = Read(layer, run.Start);
            var isFromInside = IsInside(from);

            // Whether the path already ends at the row before.
            var isJoined = false;
            for (var row = run.Start + 1; row < run.Start + run.Length; row++)
            {
                var to = Read(layer, row);
                var isToInside = IsInside(to);
                var (start, end) = (from, to);
                if ((isFromInside && isToInside) || TryCut(ref start, ref end))
                {
                    if (!isJoined)
                    {
                        path.MoveTo(Place(start));
                    }

                    // Two equal rows add nothing to a line that is already there.
                    if (!isJoined || start != end)
                    {
                        path.LineTo(Place(end));
                    }
                }

                isJoined = isToInside;
                (from, isFromInside) = (to, isToInside);
            }

            if (run.Length == 1 && isFromInside)
            {
                path.MoveTo(Place(from));
                path.LineTo(Place(from));
            }
        }

        return path.Build();

        bool IsInside(ExactPlace place)
        {
            return x.Contains(place.X) && y.Contains(place.Y);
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
}

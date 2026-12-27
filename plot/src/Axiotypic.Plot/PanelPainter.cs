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

    public static PictureBuilder Paint(
        PreparedPanel panel,
        SizeD size,
        RectD area,
        PlotScale? x,
        PlotScale? y,
        ImmutableArray<Tick> xTicks,
        ImmutableArray<Tick> yTicks,
        double tickLength,
        PlotTheme theme)
    {
        var builder = new PictureBuilder(size);
        builder.FillRectangle(new(0, 0, size.Width, size.Height), Background(theme));
        builder.DrawPath(MakeAxes(area, x, y, xTicks, yTicks, tickLength), new(theme == PlotTheme.Light ? Colors.Black : Colors.White, AxisWidth));

        foreach (var layer in panel.Layers)
        {
            var color = Color(layer.Series, theme);
            if (layer.Kind is MarkKind.RuleX or MarkKind.RuleY)
            {
                var vertical = layer.Kind == MarkKind.RuleX;
                var scale = vertical ? x : y;
                if (scale is not null && scale.Place(layer.Channels[0], 0, out var position) == 0)
                {
                    var from = vertical ? new PointD(position, area.Y) : new PointD(area.X, position);
                    var to = vertical ? new PointD(position, area.Bottom) : new PointD(area.Right, position);
                    builder.DrawLine(from, to, Stroke(layer.Series, color));
                }
            }
            else if (x is not null && y is not null)
            {
                Paint(builder, layer, x, y, color, theme);
            }
        }

        return builder;
    }

    private static Rgba32 Background(PlotTheme theme) => theme == PlotTheme.Light ? Colors.White : new(26, 31, 40, 255);

    private static Rgba32 Color(int series, PlotTheme theme)
    {
        var color = _colors[series % _colors.Length];
        return theme == PlotTheme.Light ? color : new(Lighten(color.R), Lighten(color.G), Lighten(color.B), 255);

        static byte Lighten(byte component) => (byte)(100 + (component * 155 / 255));
    }

    public static void Sample(
        PictureBuilder builder, IGrouping<int, PreparedLayer> layers, PlotTheme theme, double left, double y, double width)
    {
        var color = Color(layers.Key, theme);
        if (layers.Any(layer => layer.Kind is MarkKind.Bars or MarkKind.Rectangles))
        {
            builder.FillRectangle(new(left, y - 3, width, 6), color);
        }

        if (layers.Any(layer => layer.Kind is MarkKind.Line or MarkKind.RuleX or MarkKind.RuleY))
        {
            builder.DrawLine(new(left, y), new(left + width, y), Stroke(layers.Key, color));
        }

        if (layers.Any(layer => layer.Kind == MarkKind.Points))
        {
            builder.DrawSymbols(Symbol(layers.Key), new PointD[] { new(left + (width / 2), y) }, color, new(Background(theme), 1.5));
        }
    }

    private static Pen Stroke(int series, Rgba32 color)
    {
        return new(color, LineWidth)
        {
            Cap = LineCap.Round,
            Join = LineJoin.Round,
            Dashes = (series % 3) switch
            {
                1 => [6, 4],
                2 => [1, 4],
                _ => [],
            },
        };
    }

    private static Path2D Symbol(int series)
    {
        if (series % 3 == 0)
        {
            return _disc;
        }

        var path = new PathBuilder();
        if (series % 3 == 1)
        {
            path.MoveTo(new(-3, -3));
            path.LineTo(new(3, -3));
        }
        else
        {
            path.MoveTo(new(0, -4));
        }

        path.LineTo(new(3, 3));
        path.LineTo(new(-3, 3));
        path.Close();
        return path.Build();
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

    private static void Paint(PictureBuilder builder, PreparedLayer layer, PlotScale x, PlotScale y, Rgba32 color, PlotTheme theme)
    {
        switch (layer.Kind)
        {
            case MarkKind.Points:
                var symbol = Symbol(layer.Series);
                var points = FindPoints(layer, x, y);
                if (string.IsNullOrWhiteSpace(layer.Title))
                {
                    builder.DrawSymbols(symbol, points, color);
                }
                else
                {
                    // A series can use a point over a bar or line of its own color.
                    builder.DrawSymbols(symbol, points, color, new(Background(theme), 1.5));
                }

                break;
            case MarkKind.Line:
                // Round ends show a row that has a gap on each side as a dot. A pen with square ends would leave it out.
                builder.DrawPath(MakeLine(layer, x, y), Stroke(layer.Series, color));
                break;
            case MarkKind.Bars:
            case MarkKind.Rectangles:
                builder.FillPath(Rectangles(layer, x, y), color);
                break;
            default:
                throw new UnreachableException($"No painter for {layer.Kind}.");
        }
    }

    // All contours have the same winding. One fill avoids seams between adjacent bins.
    private static Path2D Rectangles(PreparedLayer layer, PlotScale x, PlotScale y)
    {
        var path = new PathBuilder();
        var halfWidth = ExactNumber.FromDecimal(0.4m);
        var channels = layer.Channels;
        foreach (var run in layer.Runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                var first = channels[0].ReadExact(row);
                var bars = layer.Kind == MarkKind.Bars;
                var a = x.Clamped(bars ? first - halfWidth : first);
                var b = x.Clamped(bars ? first + halfWidth : channels[1].ReadExact(row));
                var c = y.Clamped(bars ? ExactNumber.FromInteger(0) : channels[2].ReadExact(row));
                var d = y.Clamped(channels[bars ? 1 : 3].ReadExact(row));
                if (a == b || c == d)
                {
                    continue;
                }

                var (left, right) = (Math.Min(a, b), Math.Max(a, b));
                var (top, bottom) = (Math.Min(c, d), Math.Max(c, d));
                path.MoveTo(new(left, bottom));
                path.LineTo(new(left, top));
                path.LineTo(new(right, top));
                path.LineTo(new(right, bottom));
                path.Close();
            }
        }

        return path.Build();
    }

    // A point on a limit is drawn whole. A point outside the limits is not drawn, even if its disc would reach inside.
    private static ReadOnlySpan<PointD> FindPoints(PreparedLayer layer, PlotScale x, PlotScale y)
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
                }
            }
        }

        return points.AsSpan(0, count);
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
            return new(new(left, top), sideX, sideY);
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

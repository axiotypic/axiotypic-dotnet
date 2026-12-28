// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>The marks that share one legend sample. The first layer supplies its title and style.</summary>
internal readonly record struct LegendEntry(PreparedLayer Layer, bool Fills, bool Pattern, bool Lines, bool Points)
{
    // Fills shrink with the row. A line keeps its stroke width and a marker keeps its outline.
    public double MinimumHeight => Points ? PanelPainter.MarkerHeight : Lines ? Layer.Style.LineWidth : 0;

    public static ImmutableArray<LegendEntry> Group(ImmutableArray<PreparedLayer> layers)
    {
        return [.. layers.Where(layer => !string.IsNullOrWhiteSpace(layer.Title))
            .GroupBy(layer => (layer.Series, layer.Style))
            .Select(group => new LegendEntry(
                group.First(),
                group.Any(layer => layer.UsesFill),
                group.Any(layer => layer.Kind is MarkKind.Bars or MarkKind.Rectangles),
                group.Any(layer => layer.UsesStroke),
                group.Any(layer => layer.UsesPoints)))];
    }
}

/// <summary>Draws a prepared panel once its place on the page is known.</summary>
internal static partial class PanelPainter
{
    // A triangle's mitered tip reaches 4 + 0.75 × √58 / 3 units from the center, just under six.
    public const double MarkerHeight = 12;

    private const double PointRadius = 3;
    private const double AxisWidth = 1;
    private const double SampleHeight = 10;
    private const double PatternWidth = 1;
    private const double PatternGap = 6;
    private const double MaxPatternLines = 1000;

    // The number of ways to draw a series that do not depend on its color.
    private const int StyleCount = 6;

    // Okabe and Ito chose these colors so that people with any common type of color vision can tell them apart. See
    // https://doi.org/10.1038/nmeth.1618. Their yellow is left out, because it is hard to see on white.
    private static readonly ImmutableArray<Rgba32> _colors =
    [
        new(0, 114, 178, 255), new(213, 94, 0, 255), new(0, 158, 115, 255),
        new(204, 121, 167, 255), new(230, 159, 0, 255), new(86, 180, 233, 255),
    ];

    private static readonly ImmutableArray<Path2D> _symbols =
    [
        MakeDisc(),
        MakePolygon([new(-3, -3), new(3, -3), new(3, 3), new(-3, 3)]),
        MakePolygon([new(0, -4), new(3, 3), new(-3, 3)]),
        MakePolygon([new(0, -4.5), new(4.5, 0), new(0, 4.5), new(-4.5, 0)]),
        MakePolygon([new(-3, -3), new(3, -3), new(0, 4)]),
        MakePolygon(
        [
            new(-1.5, -4.5), new(1.5, -4.5), new(1.5, -1.5), new(4.5, -1.5), new(4.5, 1.5), new(1.5, 1.5),
            new(1.5, 4.5), new(-1.5, 4.5), new(-1.5, 1.5), new(-4.5, 1.5), new(-4.5, -1.5), new(-1.5, -1.5),
        ]),
    ];

    public static PictureBuilder Paint(
        PreparedPanel panel,
        SizeD size,
        RectD area,
        PlotScale? x,
        PlotScale? y,
        ImmutableArray<Tick> xTicks,
        ImmutableArray<Tick> yTicks,
        double tickLength,
        PlotTheme theme,
        CancellationToken cancellationToken)
    {
        var builder = new PictureBuilder(size);
        builder.FillRectangle(new(0, 0, size.Width, size.Height), Background(theme));
        builder.DrawPath(MakeAxes(area, x, y, xTicks, yTicks, tickLength), new(theme == PlotTheme.Light ? Colors.Black : Colors.White, AxisWidth));

        foreach (var layer in panel.Layers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var color = Color(layer, theme);
            if (color.A == 0)
            {
                continue;
            }

            if (layer.Kind is MarkKind.RuleX or MarkKind.RuleY)
            {
                var vertical = layer.Kind == MarkKind.RuleX;
                var scale = vertical ? x : y;
                if (scale is not null && scale.Place(layer.Channels[0], 0, out var position) == 0)
                {
                    var from = vertical ? new PointD(position, area.Y) : new PointD(area.X, position);
                    var to = vertical ? new PointD(position, area.Bottom) : new PointD(area.Right, position);
                    builder.DrawLine(from, to, Stroke(layer, color));
                }
            }
            else if (x is not null && y is not null)
            {
                Paint(builder, layer, area, x, y, color, theme, cancellationToken);
            }
        }

        return builder;
    }

    /// <summary>Returns the number of the dashes, the marker and the fill pattern of a series. All of its marks share it.</summary>
    /// <remarks>
    /// The colors start again after six series. The style then moves on by one, so that 36 series differ in color or in style.
    /// Only the first six differ in style alone.
    /// </remarks>
    public static int Style(int series) => ((series % StyleCount) + (series / StyleCount)) % StyleCount;

    internal static Rgba32 Background(PlotTheme theme) => theme == PlotTheme.Light ? Colors.White : new(26, 31, 40, 255);

    private static Rgba32 Color(PreparedLayer layer, PlotTheme theme)
    {
        var color = _colors[layer.Series % _colors.Length];
        if (layer.Style.Color is { } custom)
        {
            color = new(custom.R, custom.G, custom.B, custom.A);
        }
        else if (theme == PlotTheme.Dark)
        {
            color = new(Lighten(color.R), Lighten(color.G), Lighten(color.B), 255);
        }

        return color with { A = (byte)Math.Round(color.A * layer.Style.Opacity, MidpointRounding.AwayFromZero) };

        static byte Lighten(byte component) => (byte)(100 + (component * 155 / 255));
    }

    public static void Sample(PictureBuilder builder, LegendEntry entry, PlotTheme theme, RectD row)
    {
        var first = entry.Layer;
        var color = Color(first, theme);
        if (color.A == 0)
        {
            return;
        }

        var (left, width, y) = (row.X, row.Width, row.Y + (row.Height / 2));
        if (entry.Fills)
        {
            // Small text has rows that are lower than the usual sample.
            var height = Math.Min(SampleHeight, row.Height);
            var box = new RectD(left, y - (height / 2), width, height);
            builder.FillRectangle(box, color);
            if (entry.Pattern && MakePattern(first, box, theme, color) is { } pattern)
            {
                builder.DrawPicture(pattern, Affine2D.Identity, box);
            }
        }

        if (entry.Lines)
        {
            builder.DrawLine(new(left, y), new(left + width, y), Stroke(first, color));
        }

        if (entry.Points)
        {
            builder.DrawSymbols(Symbol(first.Series), new PointD[] { new(left + (width / 2), y) }, color, Outline(theme, color));
        }
    }

    private static Pen Outline(PlotTheme theme, Rgba32 color) => new(Background(theme) with { A = color.A }, 1.5);

    private static Pen Stroke(PreparedLayer layer, Rgba32 color)
    {
        // Leave room for both round caps so a wide dashed stroke still has gaps.
        var width = layer.Style.LineWidth;
        var gap = 4 + Math.Max(0, width - LayerStyle.Default.LineWidth);
        return new(color, width)
        {
            Cap = LineCap.Round,
            Join = LineJoin.Round,
            Dashes = Style(layer.Series) switch
            {
                1 => [6, gap],
                2 => [1, gap],
                3 => [14, gap + 1],
                4 => [8, gap, 1, gap],
                5 => [8, gap, 1, gap, 1, gap],
                _ => [],
            },
        };
    }

    private static Path2D Symbol(int series) => _symbols[Style(series)];

    /// <summary>
    /// Draws the pattern that tells the filled marks of a series from those of another without their color. The first style has
    /// none, so a figure with one series has plain bars.
    /// </summary>
    /// <remarks>The lines run across the whole area. Clip them to each mark, so that they continue from one bin to the next.</remarks>
    private static Picture? MakePattern(PreparedLayer layer, RectD area, PlotTheme theme, Rgba32 color)
    {
        var style = Style(layer.Series);
        if (style == 0)
        {
            return null;
        }

        var (width, height) = (area.Width, area.Height);

        // A page can be so large that lines at the usual distance would never end.
        var gap = Math.Max(PatternGap, (width + height) / MaxPatternLines);
        var path = new PathBuilder();
        if (style is 1 or 4)
        {
            AddDiagonals(false);
        }

        if (style is 2 or 4)
        {
            AddDiagonals(true);
        }

        if (style is 3 or 5)
        {
            for (var y = gap / 2; y < height; y += gap)
            {
                AddLine(0, y, width, y);
            }
        }

        // Keep the theme's ink for its own palette. On a custom fill use a contrasting light or dark pattern.
        var ink = theme == PlotTheme.Light ? Colors.Black : Background(theme);
        if (layer.Style.Color is not null)
        {
            ink = (299 * color.R) + (587 * color.G) + (114 * color.B) < 128000 ? Colors.White : Colors.Black;
        }

        ink = ink with { A = color.A };
        var pen = style == 3
            ? new Pen(ink, 2 * PatternWidth) { Cap = LineCap.Round, Dashes = [0, gap] }
            : new Pen(ink, PatternWidth);
        var builder = new PictureBuilder(default);
        builder.DrawPath(path.Build(), pen);
        return builder.Build();

        void AddDiagonals(bool falling)
        {
            for (var along = gap / 2; along < width + height; along += gap)
            {
                var (left, bottom) = (Math.Max(0, along - height), Math.Min(along, height));
                var (right, top) = (Math.Min(along, width), Math.Max(0, along - width));
                AddLine(falling ? width - left : left, bottom, falling ? width - right : right, top);
            }
        }

        void AddLine(double x1, double y1, double x2, double y2)
        {
            path.MoveTo(new(area.X + x1, area.Y + y1));
            path.LineTo(new(area.X + x2, area.Y + y2));
        }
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

    private static void Paint(
        PictureBuilder builder, PreparedLayer layer, RectD area, PlotScale x, PlotScale y, Rgba32 color, PlotTheme theme,
        CancellationToken cancellationToken)
    {
        switch (layer.Kind)
        {
            case MarkKind.Points:
                var symbol = Symbol(layer.Series);
                var points = FindPoints(layer, x, y, cancellationToken);
                if (string.IsNullOrWhiteSpace(layer.Title))
                {
                    builder.DrawSymbols(symbol, points, color);
                }
                else
                {
                    // A series can use a point over a bar or line of its own color.
                    builder.DrawSymbols(symbol, points, color, Outline(theme, color));
                }

                break;
            case MarkKind.Line:
                // Round ends show a row that has a gap on each side as a dot. A pen with square ends would leave it out.
                builder.DrawPath(MakeLine(layer, x, y, cancellationToken), Stroke(layer, color));
                break;
            case MarkKind.Ecdf:
                builder.DrawPath(MakeEcdf(layer, x, y, cancellationToken), Stroke(layer, color));
                break;
            case MarkKind.RangeX:
            case MarkKind.RangeY:
                PaintRanges(builder, layer, x, y, Stroke(layer, color), cancellationToken);
                break;
            case MarkKind.BoxPlot:
                PaintBoxPlots(builder, layer, x, y, Stroke(layer, color), theme, cancellationToken);
                break;
            case MarkKind.Band:
                builder.FillPath(MakeBand(layer, x, y, cancellationToken), color);
                break;
            case MarkKind.Bars:
            case MarkKind.Rectangles:
                var boxes = FindRectangles(layer, x, y, cancellationToken);
                builder.FillPath(MakeRectangles(boxes, cancellationToken), color);
                if (boxes.Count > 0 && MakePattern(layer, area, theme, color) is { } pattern)
                {
                    foreach (var (first, last) in boxes)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        builder.DrawPicture(pattern, Affine2D.Identity, RectD.FromCorners(first, last));
                    }
                }

                break;
            default:
                throw new UnreachableException($"No painter for {layer.Kind}.");
        }
    }

    /// <summary>Finds the top-left and the bottom-right corner of each rectangle that has an area on the page.</summary>
    private static List<(PointD First, PointD Last)> FindRectangles(
        PreparedLayer layer, PlotScale x, PlotScale y, CancellationToken cancellationToken)
    {
        var boxes = new List<(PointD First, PointD Last)>();
        var halfWidth = ExactNumber.FromDecimal(0.4m);
        var channels = layer.Channels;
        foreach (var run in layer.Runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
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
                boxes.Add((new(left, top), new(right, bottom)));
            }
        }

        return boxes;
    }

    // All contours have the same winding. One fill avoids seams between adjacent bins.
    private static Path2D MakeRectangles(List<(PointD First, PointD Last)> boxes, CancellationToken cancellationToken)
    {
        var path = new PathBuilder();
        foreach (var (first, last) in boxes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            path.MoveTo(new(first.X, last.Y));
            path.LineTo(first);
            path.LineTo(new(last.X, first.Y));
            path.LineTo(last);
            path.Close();
        }

        return path.Build();
    }

    // A point on a limit is drawn whole. A point outside the limits is not drawn, even if its disc would reach inside.
    private static ReadOnlySpan<PointD> FindPoints(PreparedLayer layer, PlotScale x, PlotScale y, CancellationToken cancellationToken)
    {
        var points = new PointD[layer.Runs.Sum(static run => run.Length)];
        var count = 0;
        foreach (var run in layer.Runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Preparation puts x first and y second.
                if (x.Place(layer.Channels[0], row, out var left) == 0 && y.Place(layer.Channels[1], row, out var top) == 0)
                {
                    points[count++] = new(left, top);
                }
            }
        }

        return points.AsSpan(0, count);
    }

    // Each row stands alone. Cut the stem at the limits, keeping caps only at the original endpoints.
    private static void PaintRanges(
        PictureBuilder builder, PreparedLayer layer, PlotScale x, PlotScale y, Pen stroke, CancellationToken cancellationToken)
    {
        const double HalfCap = 4;
        var horizontal = layer.Kind == MarkKind.RangeX;
        var (positions, endpoints) = horizontal ? (y, x) : (x, y);
        var path = new PathBuilder();
        // A dash gap can split a short crossbar. Use a separate solid stroke only when the stem is dashed.
        var caps = layer.Caps && !stroke.Dashes.IsEmpty ? new PathBuilder() : path;
        foreach (var run in layer.Runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (positions.Place(layer.Channels[0], row, out var at) != 0)
                {
                    continue;
                }

                var lowSide = endpoints.Place(layer.Channels[1], row, out var low);
                var highSide = endpoints.Place(layer.Channels[2], row, out var high);
                if (lowSide != 0 && lowSide == highSide)
                {
                    continue;
                }

                if (lowSide != 0)
                {
                    low = endpoints.Clamped(layer.Channels[1].ReadExact(row));
                }

                if (highSide != 0)
                {
                    high = endpoints.Clamped(layer.Channels[2].ReadExact(row));
                }

                // A zero-width range has one cap, or a dot from the round end of a zero-length stroke.
                if (low != high || !layer.Caps)
                {
                    path.MoveTo(Point(low, at));
                    path.LineTo(Point(high, at));
                }

                // A dash starts at the lower end but can leave the upper end in a gap. Finish a plain
                // range with a round dot in the same stroke so overlapping ink keeps the same opacity.
                if (!layer.Caps && !stroke.Dashes.IsEmpty && highSide == 0 && low != high)
                {
                    path.MoveTo(Point(high, at));
                    path.LineTo(Point(high, at));
                }

                if (layer.Caps && lowSide == 0)
                {
                    Cap(low, at);
                }

                if (layer.Caps && highSide == 0 && (lowSide != 0 || low != high))
                {
                    Cap(high, at);
                }
            }
        }

        builder.DrawPath(path.Build(), stroke);
        if (caps != path)
        {
            builder.DrawPath(caps.Build(), new(stroke.Color, stroke.Width) { Cap = stroke.Cap });
        }

        PointD Point(double value, double at) => horizontal ? new(value, at) : new(at, value);

        void Cap(double value, double at)
        {
            caps.MoveTo(Point(value, at - HalfCap));
            caps.LineTo(Point(value, at + HalfCap));
        }
    }

    /// <summary>Makes one contour for each part of the line that has no gap and stays inside the limits.</summary>
    /// <remarks>
    /// The line is cut before anything is rounded. A row can be so far outside the limits that it has no position.
    /// </remarks>
    private static Path2D MakeLine(PreparedLayer layer, PlotScale x, PlotScale y, CancellationToken cancellationToken)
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
                    var (start, end) = (ReadCut(layer, row - 1, x, y), ReadCut(layer, row, x, y));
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
            cancellationToken.ThrowIfCancellationRequested();
            var sideX = x.Place(layer.Channels[0], row, out var left);
            var sideY = y.Place(layer.Channels[1], row, out var top);
            return new(new(left, top), sideX, sideY);
        }

        PointD Place(ExactPlace place)
        {
            return new(x.PositionOfCut(place.X), y.PositionOfCut(place.Y));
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

    private static ExactPlace ReadCut(PreparedLayer layer, int row, PlotScale x, PlotScale y)
    {
        var (left, top) = Read(layer, row);
        return new(x.ToCut(left), y.ToCut(top));
    }

    private static Path2D MakePolygon(ReadOnlySpan<PointD> corners)
    {
        var path = new PathBuilder();
        path.MoveTo(corners[0]);
        foreach (var corner in corners[1..])
        {
            path.LineTo(corner);
        }

        path.Close();
        return path.Build();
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

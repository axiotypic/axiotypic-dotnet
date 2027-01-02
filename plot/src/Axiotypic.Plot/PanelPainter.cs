// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>The marks that share one legend sample.</summary>
/// <param name="Layer">
/// The layer that supplies the title and the color. It is the first one with a single color, or else the first one.
/// </param>
/// <param name="Fills">Whether any layer has a fill.</param>
/// <param name="Patterned">The first layer whose fill can have a pattern, or null.</param>
/// <param name="Lined">The first layer with a stroke, or null.</param>
/// <param name="Pointed">The first layer with points, or null.</param>
internal sealed record LegendEntry(
    PreparedLayer Layer, bool Fills, PreparedLayer? Patterned, PreparedLayer? Lined, PreparedLayer? Pointed)
{
    /// <summary>Gets the width that the sample needs to show its dashes outside the marker.</summary>
    public double MinimumWidth =>
        Math.Max(PanelPainter.SampleWidth, Lined is null ? 0 : PanelPainter.DashSpan(Lined)) + (2 * HiddenHalf);

    /// <summary>
    /// Gets how much of the line, on each side of the middle, the sample leaves out because a marker and its outline cover it.
    /// </summary>
    /// <remarks>A solid line has no dashes to hide. A marker up to the default size covers the middle of an unbroken one.</remarks>
    public double HiddenHalf => Lined is not null && Pointed is not null
        && (PanelPainter.Dashes(Lined) != LineDashes.Solid || PanelPainter.MarkerSize(Pointed) > Marker.DefaultDiameter)
        ? PanelPainter.Symbol(Pointed).HalfWidth + Marker.OutlineWidth
        : 0;

    /// <summary>Gets the height of the strip that a fill leaves clear for a line of its own color, or zero without both.</summary>
    /// <remarks>On the fill, the line would be hard to see and its gaps would not show.</remarks>
    public double StripHeight => Fills && Lined is not null ? PanelPainter.LineWidth(Lined) + (2 * Marker.OutlineWidth) : 0;

    /// <summary>Gets the height of the fill above the strip, and of the fill below it. A pattern needs more to be recognized.</summary>
    public double FillHeight => Patterned is not null && PanelPainter.Pattern(Patterned) != FillPattern.Plain ? 5 : 2.5;

    // A fill without a line shrinks with the row. A line keeps its stroke width and a marker keeps its outline.
    public double MinimumHeight => Math.Max(
        Pointed is null ? 0 : Marker.MaxHeight(PanelPainter.MarkerSize(Pointed)),
        StripHeight > 0 ? StripHeight + (2 * FillHeight) : Lined is null ? 0 : PanelPainter.LineWidth(Lined));

    /// <summary>Joins the titled layers of a series that look the same wherever two of them have the same kind of ink.</summary>
    /// <remarks>
    /// A line has no marker and points have no dashes or line width, so a choice of one cannot part them. A layer joins the first
    /// entry that it agrees with.
    /// </remarks>
    public static ImmutableArray<LegendEntry> Group(ImmutableArray<PreparedLayer> layers)
    {
        var entries = new List<LegendEntry>();
        var places = new Dictionary<(int? Series, LayerStyle Style), List<int>>();
        foreach (var layer in layers)
        {
            if (string.IsNullOrWhiteSpace(layer.Title) || layer.Kind is MarkKind.Text or MarkKind.HeatMap)
            {
                continue;
            }

            var own = new LegendEntry(
                layer,
                layer.UsesFill,
                layer.Kind is MarkKind.Bars or MarkKind.Rectangles ? layer : null,
                layer.UsesStroke ? layer : null,
                layer.UsesPoints ? layer : null);
            var key = (layer.Series, layer.Style.TakeCommon());
            if (!places.TryGetValue(key, out var candidates))
            {
                places.Add(key, candidates = []);
            }

            var place = candidates.FindIndex(i => entries[i].Agrees(own));
            if (place < 0)
            {
                candidates.Add(entries.Count);
                entries.Add(own);
                continue;
            }

            var entry = entries[candidates[place]];
            entries[candidates[place]] = entry with
            {
                // A line or fill keeps its own color beside points that take theirs from numbers.
                Layer = entry.Layer.Colors is not null && layer.Colors is null ? layer : entry.Layer,
                Fills = entry.Fills || own.Fills,
                Patterned = entry.Patterned ?? own.Patterned,
                Lined = entry.Lined ?? own.Lined,
                Pointed = entry.Pointed ?? own.Pointed,
            };
        }

        return [.. entries];
    }

    private bool Agrees(LegendEntry other)
    {
        return (Patterned is null || other.Patterned is null || PanelPainter.Pattern(Patterned) == PanelPainter.Pattern(other.Patterned))
            && (Lined is null || other.Lined is null
                || (PanelPainter.Dashes(Lined) == PanelPainter.Dashes(other.Lined) && PanelPainter.LineWidth(Lined) == PanelPainter.LineWidth(other.Lined)))
            && (Pointed is null || other.Pointed is null
                || (PanelPainter.Shape(Pointed) == PanelPainter.Shape(other.Pointed)
                    && (Pointed.Colors is null) == (other.Pointed.Colors is null)
                    && PanelPainter.MarkerSize(Pointed) == PanelPainter.MarkerSize(other.Pointed)));
    }
}

/// <summary>Draws a prepared panel once its place on the page is known.</summary>
internal static partial class PanelPainter
{
    /// <summary>The width of a legend sample, unless a large marker needs more.</summary>
    public const double SampleWidth = 24;

    private const double AxisWidth = 1;
    private const double SampleHeight = 10;

    // A minor tick is then 3 units long. That fits in the gap beside the title of an axis whose major ticks are hidden.
    private const double MinorTickShare = 0.6;

    /// <summary>The width of a stroke whose layer sets none, in logical units.</summary>
    private const double DefaultLineWidth = 2;

    // A sixth of the ink is visible on both backgrounds and stays fainter than any mark at its default opacity.
    private const byte GridAlpha = 42;

    /// <summary>The number of ways to draw a series that do not depend on its color.</summary>
    public const int LookCount = 6;

    // Okabe and Ito chose these colors so that people with any common type of color vision can tell them apart. See
    // https://doi.org/10.1038/nmeth.1618. Their yellow is left out, because it is hard to see on white.
    private static readonly ImmutableArray<Rgba32> _colors =
    [
        new(0, 114, 178, 255), new(213, 94, 0, 255), new(0, 158, 115, 255),
        new(204, 121, 167, 255), new(230, 159, 0, 255), new(86, 180, 233, 255),
    ];

    /// <summary>Gets the number of colors that series take in turn.</summary>
    public static int ColorCount => _colors.Length;

    /// <summary>Gives the name of a layer's part of the drawing.</summary>
    /// <remarks>
    /// A layer can have any key, also that of a panel. A panel has no slash in its key, so no layer has the name of a panel or
    /// of a layer in another one.
    /// </remarks>
    public static string NamePart(string panel, string layer) => $"{panel}/{layer}";

    public static PictureBuilder Paint(
        PreparedPanel panel,
        SizeD size,
        RectD area,
        PlotScale? x,
        PlotScale? y,
        AxisMarks xMarks,
        AxisMarks yMarks,
        double tickLength,
        FigureStyle style,
        Rgba32 page,
        Func<string, Path2D> findContours,
        Action<PictureBuilder, string, Rgba32> drawTexts,
        CancellationToken cancellationToken)
    {
        var theme = style.Theme;
        var builder = new PictureBuilder(size);
        builder.FillRectangle(new(0, 0, size.Width, size.Height), page);
        PaintGrid(builder, size, area, xMarks.GridLines(panel.X), yMarks.GridLines(panel.Y), theme);
        builder.DrawPath(MakeAxes(area, xMarks, yMarks, tickLength), AxisPen(theme));

        foreach (var layer in panel.Layers)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Name every layer, even one that shows nothing, so that a reader can find it again in the next layout.
            var marks = new PictureBuilder(size);
            PaintLayer(marks, layer, area, x, y, style, findContours, drawTexts, cancellationToken);
            builder.DrawPart(marks.Build(), NamePart(panel.Key, layer.Key));
        }

        return builder;
    }

    private static void PaintLayer(
        PictureBuilder builder, PreparedLayer layer, RectD area, PlotScale? x, PlotScale? y, FigureStyle style,
        Func<string, Path2D> findContours, Action<PictureBuilder, string, Rgba32> drawTexts, CancellationToken cancellationToken)
    {
        var color = Color(layer, style.Theme);
        if (color.A == 0)
        {
            return;
        }

        if (layer.Kind == MarkKind.Text)
        {
            drawTexts(builder, layer.Key, color);
        }
        else if (layer.Source is ContourSource)
        {
            // A series color can be too light for text. The labels keep the opacity of their lines.
            builder.DrawPath(findContours(layer.Key), Stroke(layer, color));
            drawTexts(builder, layer.Key, Ink(style.Theme) with { A = color.A });
        }
        else if (layer.Kind is MarkKind.RuleX or MarkKind.RuleY)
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
        else if (layer.Kind == MarkKind.HeatMap)
        {
            if (x is not null && y is not null)
            {
                PaintCells(builder, layer, area, x, y, color, style, cancellationToken);
                drawTexts(builder, layer.Key, color);
            }
        }
        else if (x is not null && y is not null)
        {
            Paint(builder, layer, area, x, y, color, style, cancellationToken);
        }
    }

    public static MarkerShape Shape(PreparedLayer layer) => Shape(layer.Style, layer.Look);

    public static double MarkerSize(PreparedLayer layer) => MarkerSize(layer.Style);

    public static double LineWidth(PreparedLayer layer) => LineWidth(layer.Style);

    public static LineDashes Dashes(PreparedLayer layer) => Dashes(layer.Style, layer.Look);

    public static FillPattern Pattern(PreparedLayer layer) => Pattern(layer.Style, layer.Look);

    // The members of each enumeration are in the order of the six looks.
    public static MarkerShape Shape(LayerStyle style, int look) => style.Marker ?? (MarkerShape)look;

    public static double MarkerSize(LayerStyle style) => style.MarkerSize ?? Marker.DefaultDiameter;

    public static double Opacity(LayerStyle style) => style.Opacity ?? 1;

    public static double LineWidth(LayerStyle style) => style.LineWidth ?? DefaultLineWidth;

    public static LineDashes Dashes(LayerStyle style, int look) => style.Dashes ?? (LineDashes)look;

    public static FillPattern Pattern(LayerStyle style, int look) => style.Pattern ?? (FillPattern)look;

    /// <summary>Gets the page color of a theme, for a figure without a color of its own.</summary>
    internal static Rgba32 Background(PlotTheme theme) => theme == PlotTheme.Light ? Colors.White : new(26, 31, 40, 255);

    /// <summary>Gets the color to paint the page with. It can be translucent, and a transparent one paints nothing.</summary>
    internal static Rgba32 Page(FigureStyle style) =>
        style.Background is { } color ? new(color.R, color.G, color.B, color.A) : Background(style.Theme);

    /// <summary>Gets the color of the edges that separate a mark from what is behind it, such as the outline of a marker.</summary>
    /// <remarks>
    /// It is opaque, because an edge takes the opacity of its layer instead. Nothing here knows what is behind a page that is not
    /// opaque, so the page color of the theme stands in for it.
    /// </remarks>
    private static Rgba32 Edge(FigureStyle style) => Blend(Page(style), Background(style.Theme));

    /// <summary>Mixes a color with the opaque one under it.</summary>
    private static Rgba32 Blend(Rgba32 over, Rgba32 under)
    {
        return new(Mix(over.R, under.R), Mix(over.G, under.G), Mix(over.B, under.B), byte.MaxValue);

        byte Mix(byte top, byte bottom) =>
            (byte)(((top * over.A) + (bottom * (byte.MaxValue - over.A)) + (byte.MaxValue / 2)) / byte.MaxValue);
    }

    /// <summary>Gets the color of text and axes.</summary>
    internal static Rgba32 Ink(PlotTheme theme) => theme == PlotTheme.Light ? Colors.Black : Colors.White;

    /// <summary>Gets the pen for the axes and their ticks.</summary>
    internal static Pen AxisPen(PlotTheme theme) => new(Ink(theme), AxisWidth);

    /// <summary>Gets the pen for the faint line at each tick, major or minor.</summary>
    internal static Pen GridPen(PlotTheme theme) => new(Ink(theme) with { A = GridAlpha }, AxisWidth);

    /// <summary>Gets the color of a layer with its opacity. A layer with an alpha of zero is not drawn.</summary>
    internal static Rgba32 Color(PreparedLayer layer, PlotTheme theme)
    {
        // A layer without a series belongs to the frame of the plot, so it looks like an axis. Points that take their colors from
        // numbers have no color that stands for all of them.
        var color = layer.Style.Color is { } custom ? new(custom.R, custom.G, custom.B, custom.A)
            : layer.Colors is null && layer.Series is { } series ? SeriesColor(series, theme)
            : Ink(theme);
        return color with { A = (byte)Math.Round(color.A * Opacity(layer.Style), MidpointRounding.AwayFromZero) };
    }

    /// <summary>Gets the color that the theme gives to a series, which is opaque.</summary>
    internal static Rgba32 SeriesColor(int series, PlotTheme theme)
    {
        var color = _colors[series % _colors.Length];
        return theme == PlotTheme.Dark ? new(Lighten(color.R), Lighten(color.G), Lighten(color.B), 255) : color;

        static byte Lighten(byte component) => (byte)(100 + (component * 155 / 255));
    }

    public static void Sample(PictureBuilder builder, LegendEntry entry, FigureStyle style, RectD row)
    {
        var color = Color(entry.Layer, style.Theme);
        if (color.A == 0)
        {
            return;
        }

        var (left, width, y) = (row.X, row.Width, row.Y + (row.Height / 2));
        if (entry.Fills)
        {
            var strip = entry.StripHeight;
            if (strip > 0)
            {
                Fill(y - (strip / 2) - entry.FillHeight, entry.FillHeight);
                Fill(y + (strip / 2), entry.FillHeight);
            }
            else
            {
                // Small text has rows that are lower than the usual sample.
                var height = Math.Min(SampleHeight, row.Height);
                Fill(y - (height / 2), height);
            }
        }

        if (entry.Lined is { } lined)
        {
            var pen = Stroke(lined, color);
            var hidden = entry.HiddenHalf;
            if (hidden == 0)
            {
                builder.DrawLine(new(left, y), new(left + width, y), pen);
            }
            else
            {
                // The dashes go on after the marker from where they stopped, so that it hides none of them.
                var shown = (width / 2) - hidden;
                builder.DrawLine(new(left, y), new(left + shown, y), pen);
                builder.DrawLine(
                    new(left + width - shown, y), new(left + width, y),
                    new(pen) { DashPhase = pen.Dashes.IsEmpty ? 0 : shown });
            }
        }

        if (entry.Pointed is { } pointed)
        {
            PaintOutlined(builder, pointed, [new(left + (width / 2), y)], Color(pointed, style.Theme), style);
        }

        void Fill(double top, double height)
        {
            var box = new RectD(left, top, width, height);
            builder.FillRectangle(box, color);
            if (entry.Patterned is { } patterned)
            {
                PaintPattern(builder, patterned, box, [box], [], style.Theme, color, CancellationToken.None);
            }
        }
    }

    /// <summary>Draws markers with an outline in the color of the page, which separates them from what is behind them.</summary>
    private static void PaintOutlined(
        PictureBuilder builder, PreparedLayer layer, ReadOnlySpan<PointD> points, Rgba32 color, FigureStyle style)
    {
        builder.DrawSymbols(Symbol(layer).Surround, points, color, Outline(color, style));
    }

    private static Pen Outline(Rgba32 color, FigureStyle style) => new(Edge(style) with { A = color.A }, Marker.OutlineWidth);

    private static Pen Stroke(PreparedLayer layer, Rgba32 color)
    {
        // Leave room for both round caps so a wide dashed stroke still has gaps.
        var width = LineWidth(layer);
        var gap = 4 + Math.Max(0, width - DefaultLineWidth);
        return new(color, width)
        {
            Cap = LineCap.Round,
            Join = LineJoin.Round,
            Dashes = Dashes(layer) switch
            {
                LineDashes.Dashed => [6, gap],
                LineDashes.Dotted => [1, gap],
                LineDashes.LongDashed => [14, gap + 1],
                LineDashes.DashDot => [8, gap, 1, gap],
                LineDashes.DashDotDot => [8, gap, 1, gap, 1, gap],
                _ => [],
            },
        };
    }

    /// <summary>Gets how much of a line shows each part of its dashes and the start of the next. It is zero for a solid line.</summary>
    public static double DashSpan(PreparedLayer layer)
    {
        var dashes = Stroke(layer, Colors.Black).Dashes;
        return dashes.IsEmpty ? 0 : dashes.Sum() + LineWidth(layer);
    }

    public static Marker Symbol(PreparedLayer layer) => Marker.Create(Shape(layer), MarkerSize(layer));

    /// <summary>Draws a vertical line at each position in <paramref name="columns"/> and a horizontal one at each in <paramref name="rows"/>.</summary>
    private static void PaintGrid(
        PictureBuilder builder, SizeD size, RectD area, ImmutableArray<double> columns, ImmutableArray<double> rows, PlotTheme theme)
    {
        if (columns.IsEmpty && rows.IsEmpty)
        {
            return;
        }

        // One path keeps the lines equally faint where they cross.
        var path = new PathBuilder();
        foreach (var position in columns)
        {
            path.MoveTo(new(position, area.Y));
            path.LineTo(new(position, area.Bottom));
        }

        foreach (var position in rows)
        {
            path.MoveTo(new(area.X, position));
            path.LineTo(new(area.Right, position));
        }

        // Without the clip, half the width of a line at a limit would be in the margin.
        var lines = new PictureBuilder(size);
        lines.DrawPath(path.Build(), GridPen(theme));
        builder.DrawPicture(lines.Build(), Affine2D.Identity, area);
    }

    private static Path2D MakeAxes(RectD area, AxisMarks x, AxisMarks y, double tickLength)
    {
        var path = new PathBuilder();
        path.MoveTo(new(area.X, area.Y));
        path.LineTo(new(area.X, area.Bottom));
        path.LineTo(new(area.Right, area.Bottom));
        AddColumns(x.Major, tickLength);
        AddColumns(x.Minor, MinorTickShare * tickLength);
        AddRows(y.Major, tickLength);
        AddRows(y.Minor, MinorTickShare * tickLength);
        return path.Build();

        void AddColumns(ImmutableArray<double> positions, double length)
        {
            foreach (var position in positions)
            {
                path.MoveTo(new(position, area.Bottom));
                path.LineTo(new(position, area.Bottom + length));
            }
        }

        void AddRows(ImmutableArray<double> positions, double length)
        {
            foreach (var position in positions)
            {
                path.MoveTo(new(area.X, position));
                path.LineTo(new(area.X - length, position));
            }
        }
    }

    private static void Paint(
        PictureBuilder builder, PreparedLayer layer, RectD area, PlotScale x, PlotScale y, Rgba32 color, FigureStyle style,
        CancellationToken cancellationToken)
    {
        switch (layer.Kind)
        {
            case MarkKind.Points:
                PaintPoints(builder, layer, x, y, color, style, cancellationToken);
                break;
            case MarkKind.Line when layer.Source is StepSource step:
                builder.DrawPath(MakeStep(layer, step.Position, x, y, cancellationToken), Stroke(layer, color));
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
                PaintBoxPlots(builder, layer, x, y, Stroke(layer, color), style, cancellationToken);
                break;
            case MarkKind.Violin:
                PaintViolins(builder, layer, x, y, color, style, cancellationToken);
                break;
            case MarkKind.Band:
                builder.FillPath(MakeBand(layer, x, y, cancellationToken), color);
                break;
            case MarkKind.Bars:
            case MarkKind.Rectangles:
                PaintRectangles(builder, layer, area, x, y, color, style, cancellationToken);
                break;
            default:
                throw new UnreachableException($"No painter for {layer.Kind}.");
        }
    }

    private static void PaintRectangles(
        PictureBuilder builder, PreparedLayer layer, RectD area, PlotScale x, PlotScale y, Rgba32 color, FigureStyle style,
        CancellationToken cancellationToken)
    {
        var path = new PathBuilder();
        // A row without a shape leaves no trace in the path, so record which rows have one.
        var items = new List<int>();
        // Only a pattern needs the individual clip rectangles after the fill.
        List<RectD>? boxes = Pattern(layer) == FillPattern.Plain ? null : [];
        var separators = layer.IsHistogram ? new SeparatorPath() : null;
        var halfWidth = ExactNumber.FromDecimal(0.4m);
        var offset = ExactNumber.FromInteger(0);
        if (layer.Group is { Count: > 1 } group)
        {
            // Divide the usual four fifths of a category equally. Leave a tenth of each place for the gap.
            var width = ExactNumber.FromDecimal(0.8m) / ExactNumber.FromInteger(group.Count);
            offset = (width * (ExactNumber.FromInteger(group.Index) + ExactNumber.FromDecimal(0.5m))) - halfWidth;
            halfWidth = width * ExactNumber.FromDecimal(0.45m);
        }

        var channels = layer.Channels;
        var bars = layer.Kind == MarkKind.Bars;
        var (lower, upper) = layer.Kind switch
        {
            MarkKind.Bars when layer.IsStacked => (channels[1], channels[2]),
            MarkKind.Bars => (null, channels[1]),
            _ => (channels[2], channels[3]),
        };

        foreach (var run in layer.Runs)
        {
            separators?.StartRun();
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var first = channels[0].ReadExact(row);
                if (!offset.IsZero)
                {
                    first += offset;
                }

                var a = x.Clamped(bars ? first - halfWidth : first);
                var b = x.Clamped(bars ? first + halfWidth : channels[1].ReadExact(row));
                var c = y.Clamped(lower?.ReadExact(row) ?? ExactNumber.FromInteger(0));
                var d = y.Clamped(upper.ReadExact(row));
                // An empty bin still has a boundary with its neighbor.
                separators?.Add(a, b, c, d);
                if (a == b || c == d || (layer.IsHistogram && !HasVisibleBar(layer, row, x, y)))
                {
                    continue;
                }

                var (left, right) = (Math.Min(a, b), Math.Max(a, b));
                var (top, bottom) = (Math.Min(c, d), Math.Max(c, d));
                // Use the same winding and one fill to avoid seams between adjacent bins.
                path.MoveTo(new(left, bottom));
                path.LineTo(new(left, top));
                path.LineTo(new(right, top));
                path.LineTo(new(right, bottom));
                path.Close();
                items.Add(layer.ItemAt(row));
                boxes?.Add(RectD.FromCorners(new(left, top), new(right, bottom)));
            }
        }

        builder.FillNumberedPath(path.Build(), CollectionsMarshal.AsSpan(items), color);
        if (boxes is { Count: > 0 })
        {
            PaintPattern(
                builder, layer, area, CollectionsMarshal.AsSpan(boxes), CollectionsMarshal.AsSpan(items), style.Theme, color, cancellationToken);
        }

        separators?.Paint(builder, color, style);
    }

    private static void PaintPoints(
        PictureBuilder builder, PreparedLayer layer, PlotScale x, PlotScale y, Rgba32 color, FigureStyle style,
        CancellationToken cancellationToken)
    {
        // The builder copies both arrays, so borrow them.
        var length = layer.Runs.Sum(static run => run.Length);
        var points = ArrayPool<PointD>.Shared.Rent(length);
        var items = ArrayPool<int>.Shared.Rent(length);
        try
        {
            var count = FindPoints(layer, x, y, points, items, cancellationToken);
            if (layer.Colors is not null)
            {
                PaintColoredPoints(builder, layer, points.AsSpan(0, count), items.AsSpan(0, count), color, style);
            }
            else if (string.IsNullOrWhiteSpace(layer.Title))
            {
                builder.DrawNumberedSymbols(Symbol(layer).Shape, points.AsSpan(0, count), items.AsSpan(0, count), color);
            }
            else
            {
                // A series can use a point over a bar or line of its own color.
                builder.DrawNumberedSymbols(
                    Symbol(layer).Surround, points.AsSpan(0, count), items.AsSpan(0, count), color, Outline(color, style));
            }
        }
        finally
        {
            ArrayPool<PointD>.Shared.Return(points);
            ArrayPool<int>.Shared.Return(items);
        }
    }

    // A point on a limit is drawn whole. A point outside the limits is not drawn, even if its disc would reach inside.
    private static int FindPoints(
        PreparedLayer layer, PlotScale x, PlotScale y, Span<PointD> points, Span<int> items, CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var run in layer.Runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Preparation puts x first and y second.
                if (x.Place(layer.Channels[0], row, out var left) == 0 && y.Place(layer.Channels[1], row, out var top) == 0)
                {
                    items[count] = layer.ItemAt(row);
                    points[count++] = new(left, top);
                }
            }
        }

        return count;
    }

    // Each row stands alone. Cut the stem at the limits, keeping caps only at the original endpoints.
    private static void PaintRanges(
        PictureBuilder builder, PreparedLayer layer, PlotScale x, PlotScale y, Pen stroke, CancellationToken cancellationToken)
    {
        const double HalfCap = 4;
        var horizontal = layer.Kind == MarkKind.RangeX;
        var (positions, endpoints) = horizontal ? (y, x) : (x, y);
        var path = new PathBuilder();
        // Use a separate stroke for the caps only when the stem is dashed.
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
            builder.DrawPath(caps.Build(), WithoutDashes(stroke));
        }

        PointD Point(double value, double at) => horizontal ? new(value, at) : new(at, value);

        void Cap(double value, double at)
        {
            caps.MoveTo(Point(value, at - HalfCap));
            caps.LineTo(Point(value, at + HalfCap));
        }
    }

    // A dash gap can split a short crossbar, or hide it.
    private static Pen WithoutDashes(Pen stroke) => new(stroke.Color, stroke.Width) { Cap = stroke.Cap };

    /// <summary>Makes one contour for each part of the line that has no gap and stays inside the limits.</summary>
    /// <remarks>
    /// The line is cut before anything is rounded. A row can be so far outside the limits that it has no position.
    /// </remarks>
    private static Path2D MakeLine(PreparedLayer layer, PlotScale x, PlotScale y, CancellationToken cancellationToken) =>
        MakeLine(layer, layer.Runs.AsSpan(), x, y, cancellationToken);

    /// <summary>Makes the parts of some runs of a line, in the same way.</summary>
    internal static Path2D MakeLine(
        PreparedLayer layer, ReadOnlySpan<RowRun> runs, PlotScale x, PlotScale y, CancellationToken cancellationToken)
    {
        var path = new PathBuilder();
        foreach (var run in runs)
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

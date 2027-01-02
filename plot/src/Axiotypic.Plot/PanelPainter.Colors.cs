// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

internal static partial class PanelPainter
{
    /// <summary>Paints the bar of a color scale, with a point at each end that stands for numbers outside the limits, and its ticks.</summary>
    /// <param name="builder">Receives the drawing.</param>
    /// <param name="bar">What to show. It has limits.</param>
    /// <param name="box">The part of the bar from the lower limit, at the bottom, to the upper one.</param>
    /// <param name="tip">The length of a point at an end.</param>
    /// <param name="ticks">The ticks.</param>
    /// <param name="tickLength">The length of a tick.</param>
    /// <param name="style">Chooses the colors.</param>
    public static void PaintColorBar(
        PictureBuilder builder, PreparedColorBar bar, RectD box, double tip, ImmutableArray<Tick> ticks, double tickLength, FigureStyle style)
    {
        var scale = bar.Scale!;
        var colors = ColorLevels.Get(scale.Middle is not null, style.Theme);

        // Each color reaches to the top, and the next one covers it there. Colors that only touch would let the page show between them.
        for (var level = scale.LowestLevel; level <= scale.HighestLevel; level++)
        {
            var bottom = box.Bottom - (scale.StartOf(level) * box.Height);
            if (bottom > box.Y)
            {
                builder.FillRectangle(new(box.X, box.Y, box.Width, bottom - box.Y), colors[level]);
            }
        }

        var middle = box.X + (box.Width / 2);
        var outline = new PathBuilder();
        outline.MoveTo(new(box.X, box.Y));
        if (bar.HasAbove)
        {
            builder.FillPath(Tip(box.Y, -tip), colors[scale.HighestLevel]);
            outline.LineTo(new(middle, box.Y - tip));
        }

        outline.LineTo(new(box.Right, box.Y));
        outline.LineTo(new(box.Right, box.Bottom));
        if (bar.HasBelow)
        {
            builder.FillPath(Tip(box.Bottom, tip), colors[scale.LowestLevel]);
            outline.LineTo(new(middle, box.Bottom + tip));
        }

        outline.LineTo(new(box.X, box.Bottom));
        outline.Close();
        foreach (var tick in ticks)
        {
            var position = box.Bottom - (tick.Fraction * box.Height);
            outline.MoveTo(new(box.Right, position));
            outline.LineTo(new(box.Right + tickLength, position));
        }

        builder.DrawPath(outline.Build(), new(Ink(style.Theme), AxisWidth));

        Path2D Tip(double edge, double reach)
        {
            var path = new PathBuilder();
            path.MoveTo(new(box.X, edge));
            path.LineTo(new(box.Right, edge));
            path.LineTo(new(middle, edge + reach));
            path.Close();
            return path.Build();
        }
    }

    /// <summary>Paints the sample of a point whose number is missing. <see cref="PaintMissingCell"/> does the same for a cell.</summary>
    public static void PaintMissing(PictureBuilder builder, PreparedLayer layer, PointD point, PlotTheme theme) =>
        builder.DrawSymbols(Symbol(layer).Shape, [point], Colors.Transparent, MissingOutline(Ink(theme)));

    /// <summary>Paints each point in the color of its number, in row order, as for points of one color.</summary>
    private static void PaintColoredPoints(
        PictureBuilder builder, PreparedLayer layer, ReadOnlySpan<PointD> points, ReadOnlySpan<int> items, Rgba32 ink, FigureStyle style)
    {
        var values = layer.Colors!;
        var colors = ColorLevels.Get(values.Scale?.Middle is not null, style.Theme);
        var titled = !string.IsNullOrWhiteSpace(layer.Title);
        var symbol = Symbol(layer);
        for (var start = 0; start < points.Length;)
        {
            // Neighbors with one color share an instruction. Collecting all points of a color would change which ones are on top.
            var level = values.LevelOf(items[start]);
            var end = start + 1;
            while (end < points.Length && values.LevelOf(items[end]) == level)
            {
                end++;
            }

            var places = points[start..end];
            var rows = items[start..end];
            if (level is not { } shown)
            {
                builder.DrawNumberedSymbols(symbol.Shape, places, rows, Colors.Transparent, MissingOutline(ink));
            }
            else if (titled)
            {
                var color = colors[shown] with { A = ink.A };
                builder.DrawNumberedSymbols(symbol.Surround, places, rows, color, Outline(color, style));
            }
            else
            {
                builder.DrawNumberedSymbols(symbol.Shape, places, rows, colors[shown] with { A = ink.A });
            }

            start = end;
        }
    }

    // A filled marker in any color could be mistaken for a number.
    private static Pen MissingOutline(Rgba32 ink) => new(ink, Marker.OutlineWidth) { Join = LineJoin.Round };
}

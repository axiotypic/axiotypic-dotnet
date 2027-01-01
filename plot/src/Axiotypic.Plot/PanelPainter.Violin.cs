// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

internal static partial class PanelPainter
{
    private const double QuartileBarWidth = 6;

    private static void PaintViolins(
        PictureBuilder builder, PreparedLayer layer, PlotScale x, PlotScale y, Rgba32 color, FigureStyle style,
        CancellationToken cancellationToken)
    {
        var outlines = ((ViolinSource)layer.Source).Outlines;
        var shapes = new PathBuilder();
        var bars = new PathBuilder();
        var edges = new PathBuilder();
        var medians = new List<PointD>();
        var points = new List<PointD>();
        for (var i = 0; i < outlines.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var run = layer.Runs[i];
            var category = layer.Channels[0].ReadExact(run.Start);
            var center = x.ToPosition(category);
            var fullWidth = Math.Abs(x.ToPosition(category + ExactNumber.FromDouble(ViolinOutline.MaxHalfWidth)) - center);
            if (outlines[i] is not { } outline)
            {
                var positions = new List<double>(run.Length);
                for (var row = run.Start; row < run.Start + run.Length; row++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (y.Place(layer.Channels[1], row, out var position) == 0)
                    {
                        positions.Add(position);
                    }
                }

                AddPoints(points, positions, center, fullWidth, Symbol(layer).Reach);
                continue;
            }

            AddShape(shapes, outline, center, fullWidth, y, cancellationToken);

            // Cut the bar at the limits of the axis. The edges run along its sides only, so nothing is drawn beyond a quartile.
            var lower = y.Clamped(layer.Channels[1].ReadExact(run.Start));
            var upper = y.Clamped(layer.Channels[1].ReadExact(run.Start + 2));
            if (lower != upper)
            {
                const double Half = QuartileBarWidth / 2;
                bars.MoveTo(new(center - Half, lower));
                bars.LineTo(new(center - Half, upper));
                bars.LineTo(new(center + Half, upper));
                bars.LineTo(new(center + Half, lower));
                bars.Close();
                foreach (var side in (ReadOnlySpan<double>)[center - Half - 0.5, center + Half + 0.5])
                {
                    edges.MoveTo(new(side, lower));
                    edges.LineTo(new(side, upper));
                }
            }

            if (y.Place(layer.Channels[1], run.Start + 1, out var median) == 0)
            {
                medians.Add(new(center, median));
            }
        }

        // The bar and the dot differ from every fill in lightness, because each has an edge in the opposite color.
        var ink = Ink(style.Theme) with { A = color.A };
        var background = Edge(style) with { A = color.A };
        builder.FillPath(shapes.Build(), color);
        builder.DrawPath(edges.Build(), new(background, 1));
        builder.FillPath(bars.Build(), ink);
        if (medians.Count > 0)
        {
            // A disc of the default size, grown by half of its outline.
            const double radius = 3 + (Marker.OutlineWidth / 2);
            var dot = new PathBuilder();
            dot.AddEllipse(new(0, 0), radius, radius);
            builder.DrawSymbols(dot.Build(), [.. medians], background, new(ink, Marker.OutlineWidth));
        }

        if (points.Count > 0)
        {
            PaintOutlined(builder, layer, [.. points], color, style);
        }
    }

    /// <summary>Puts points with equal values side by side, so that each one shows. Every point keeps its height.</summary>
    /// <param name="points">Takes the points.</param>
    /// <param name="positions">The height of each value on the page.</param>
    /// <param name="center">The center of the category.</param>
    /// <param name="fullWidth">The greatest distance of a shape from the center. A row of points stays inside it.</param>
    /// <param name="reach">The greatest distance from the center of a marker to its edge.</param>
    private static void AddPoints(List<PointD> points, List<double> positions, double center, double fullWidth, double reach)
    {
        // A marker and its outline fit between neighbors. A long row overlaps rather than run into the next category.
        var gap = (2 * reach) + Marker.OutlineWidth;
        var room = 2 * Math.Max(fullWidth - reach, fullWidth / 2);
        positions.Sort();
        for (var start = 0; start < positions.Count;)
        {
            var end = start + 1;
            while (end < positions.Count && positions[end] == positions[start])
            {
                end++;
            }

            var last = end - start - 1;
            var step = last == 0 ? 0 : Math.Min(gap, room / last);
            for (var i = 0; i <= last; i++)
            {
                points.Add(new(center + ((i - (last / 2.0)) * step), positions[start]));
            }

            start = end;
        }
    }

    /// <summary>Traces the curve on one side of the center and back on the other, inside the limits of the axis.</summary>
    private static void AddShape(
        PathBuilder path, ViolinOutline outline, double center, double fullWidth, PlotScale y, CancellationToken cancellationToken)
    {
        var values = outline.Curve.Points.Span;
        var heights = outline.Curve.Heights.Span;
        var (first, last) = (y.Domain.Start, y.Domain.End);
        var side = new List<(double Width, double Position)>(values.Length);
        var previous = ExactNumber.FromInteger(0);
        for (var i = 0; i < values.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var value = ExactNumber.FromDouble(values[i]);
            if (i > 0)
            {
                AddCut(first, i);
                AddCut(last, i);
            }

            if (value.CompareTo(first) >= 0 && value.CompareTo(last) <= 0)
            {
                side.Add((Width(heights[i]), y.ToPosition(value)));
            }

            previous = value;

            // The curve is straight between two points, so its height at a limit lies in proportion.
            void AddCut(ExactNumber limit, int end)
            {
                if (previous.CompareTo(limit) < 0 && value.CompareTo(limit) > 0)
                {
                    var share = ((limit - previous) / (value - previous)).ToDouble();
                    var (from, to) = (outline.Curve.Heights.Span[end - 1], outline.Curve.Heights.Span[end]);
                    side.Add((Width(from + ((to - from) * share)), y.Clamped(limit)));
                }
            }
        }

        if (side.Count < 2)
        {
            return;
        }

        path.MoveTo(new(center + side[0].Width, side[0].Position));
        for (var i = 1; i < side.Count; i++)
        {
            path.LineTo(new(center + side[i].Width, side[i].Position));
        }

        for (var i = side.Count - 1; i >= 0; i--)
        {
            path.LineTo(new(center - side[i].Width, side[i].Position));
        }

        path.Close();

        double Width(double height) => fullWidth * (height / outline.FullDensity);
    }
}

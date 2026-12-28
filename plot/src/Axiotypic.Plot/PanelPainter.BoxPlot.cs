// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

internal static partial class PanelPainter
{
    private static void PaintBoxPlots(
        PictureBuilder builder, PreparedLayer layer, PlotScale x, PlotScale y, Pen stroke, PlotTheme theme,
        CancellationToken cancellationToken)
    {
        var path = new PathBuilder();
        var crossbars = stroke.Dashes.IsEmpty ? path : new PathBuilder();
        var outliers = new List<PointD>();
        var positions = layer.Channels[0];
        var values = layer.Channels[1];
        var halfWidth = ExactNumber.FromDecimal(0.3m);
        foreach (var run in layer.Runs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var category = positions.ReadExact(run.Start);
            var center = x.ToPosition(category);
            var left = x.ToPosition(category - halfWidth);
            var right = x.ToPosition(category + halfWidth);
            var low = values.ReadExact(run.Start);
            var lower = values.ReadExact(run.Start + 1);
            var median = values.ReadExact(run.Start + 2);
            var upper = values.ReadExact(run.Start + 3);
            var high = values.ReadExact(run.Start + 4);

            // Interpolation can put a quartile beyond the last inlier. Whiskers only extend out of the box.
            var below = low.CompareTo(lower) < 0;
            var above = high.CompareTo(upper) > 0;
            var lowerY = y.Clamped(lower);
            var upperY = y.Clamped(upper);
            if (below)
            {
                Vertical(center, y.Clamped(low), lowerY);
            }

            // Clip the vertical strokes. Never add a horizontal edge at a clipped end.
            Vertical(left, lowerY, upperY);
            Vertical(right, lowerY, upperY);
            if (above)
            {
                Vertical(center, upperY, y.Clamped(high));
            }

            if (below)
            {
                Horizontal(0, (left + center) / 2, (right + center) / 2);
            }

            if (lower != median)
            {
                Horizontal(1, left, right);
            }

            Horizontal(2, left, right);
            if (upper != median)
            {
                Horizontal(3, left, right);
            }

            if (above)
            {
                Horizontal(4, (left + center) / 2, (right + center) / 2);
            }

            for (var row = run.Start + PreparedLayer.BoxSummaryLength; row < run.Start + run.Length; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (y.Place(values, row, out var position) == 0)
                {
                    outliers.Add(new(center, position));
                }
            }

            void Horizontal(int offset, double from, double to)
            {
                if (y.Place(values, run.Start + offset, out var position) == 0)
                {
                    crossbars.MoveTo(new(from, position));
                    crossbars.LineTo(new(to, position));
                }
            }
        }

        builder.DrawPath(path.Build(), stroke);
        if (crossbars != path)
        {
            builder.DrawPath(crossbars.Build(), new(stroke.Color, stroke.Width) { Cap = stroke.Cap });
        }

        if (outliers.Count > 0)
        {
            builder.DrawSymbols(Symbol(layer.Series), [.. outliers], stroke.Color, Outline(theme, stroke.Color));
        }

        void Vertical(double at, double from, double to)
        {
            if (from != to)
            {
                path.MoveTo(new(at, from));
                path.LineTo(new(at, to));
            }
        }
    }
}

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
            var low = y.Clamped(values.ReadExact(run.Start));
            var lower = y.Clamped(values.ReadExact(run.Start + 1));
            var upper = y.Clamped(values.ReadExact(run.Start + 3));
            var high = y.Clamped(values.ReadExact(run.Start + 4));

            // Clip the vertical strokes. Never add a horizontal edge at a clipped end.
            Vertical(center, low, lower);
            Vertical(left, lower, upper);
            Vertical(right, lower, upper);
            Vertical(center, upper, high);
            Horizontal(0, (left + center) / 2, (right + center) / 2);
            Horizontal(1, left, right);
            Horizontal(2, left, right);
            Horizontal(3, left, right);
            Horizontal(4, (left + center) / 2, (right + center) / 2);
            for (var row = run.Start + 5; row < run.Start + run.Length; row++)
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

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <content>Draws the lines between the bins of a histogram.</content>
internal static partial class PanelPainter
{
    private const double SeparatorWidth = 1;

    // The two lines beside a bin of this width cover a fifth of it. They would cover more of a narrower one.
    private const double MinSeparatedWidth = 5;

    // Bins of equal width can differ by a rounding error on the page. Far less than anyone can see, it must not decide between them.
    private const double WidthSlack = 1e-6;

    /// <summary>Draws a line in the background color at each edge between two bins, as high as the taller of them.</summary>
    /// <remarks>
    /// The fill keeps the true edges, and the line covers half its width on each side. An edge beside a bin that is too narrow on
    /// the page has no line. Neither has an edge on or beyond a limit, because only one of its bins is then visible.
    /// </remarks>
    private static void PaintSeparators(
        PictureBuilder builder, PreparedLayer layer, PlotScale x, PlotScale y, Rgba32 color, PlotTheme theme,
        CancellationToken cancellationToken)
    {
        var (lower, upper, baselines, heights) = (layer.Channels[0], layer.Channels[1], layer.Channels[2], layer.Channels[3]);
        var path = new PathBuilder();
        var isEmpty = true;
        foreach (var run in layer.Runs)
        {
            var (start, edge, top) = Read(run.Start);
            for (var row = run.Start + 1; row < run.Start + run.Length; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (_, end, nextTop) = Read(row);
                var bottom = y.Clamped(baselines.ReadExact(row));
                var highest = Math.Abs(top - bottom) > Math.Abs(nextTop - bottom) ? top : nextTop;
                if (highest != bottom && IsWide(start, edge) && IsWide(edge, end))
                {
                    path.MoveTo(new(edge, bottom));
                    path.LineTo(new(edge, highest));
                    isEmpty = false;
                }

                (start, edge, top) = (edge, end, nextTop);
            }
        }

        if (!isEmpty)
        {
            // Like the outline of a marker, the line has the opacity of its layer.
            builder.DrawPath(path.Build(), new(Background(theme) with { A = color.A }, SeparatorWidth));
        }

        (double Start, double End, double Top) Read(int row) =>
            (x.Clamped(lower.ReadExact(row)), x.Clamped(upper.ReadExact(row)), y.Clamped(heights.ReadExact(row)));

        static bool IsWide(double start, double end) => Math.Abs(end - start) >= MinSeparatedWidth - WidthSlack;
    }
}

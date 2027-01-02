// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <content>Draws the lines between the bins of a histogram.</content>
internal static partial class PanelPainter
{
    /// <summary>Says whether a bin has a bar to draw within the limits. A reader can select only such a bin.</summary>
    internal static bool HasVisibleBar(PreparedLayer layer, int bin, PlotScale x, PlotScale y)
    {
        var channels = layer.Channels;
        return x.HasVisibleLength(channels[0].ReadExact(bin), channels[1].ReadExact(bin))
            && y.HasVisibleLength(channels[2].ReadExact(bin), channels[3].ReadExact(bin));
    }

    /// <summary>Collects a line at each edge between two bins, as high as the taller of them.</summary>
    /// <remarks>
    /// The fill keeps the true edges, and the line covers half its width on each side. An edge beside a bin that is too narrow on
    /// the page has no line. Neither has an edge on or beyond a limit, because only one of its bins is then visible.
    /// </remarks>
    private sealed class SeparatorPath
    {
        private const double LineWidth = 1;

        // The two lines beside a bin of this width cover a fifth of it. They would cover more of a narrower one.
        private const double MinBinWidth = 5;

        // Bins of equal width can differ by a rounding error on the page. Far less than anyone can see, it must not decide between them.
        private const double WidthSlack = 1e-6;

        private readonly PathBuilder _path = new();
        private bool _isEmpty = true;
        private (double Start, double End, double Top)? _previous;

        /// <summary>Starts a run of bins. The next bin does not touch the one before it.</summary>
        public void StartRun() => _previous = null;

        /// <summary>Adds the next bin of the run, with its place on the page after a cut at the limits.</summary>
        public void Add(double start, double end, double bottom, double top)
        {
            if (_previous is { } previous && IsWide(previous.Start, previous.End) && IsWide(start, end))
            {
                var highest = Math.Abs(previous.Top - bottom) > Math.Abs(top - bottom) ? previous.Top : top;
                if (highest != bottom)
                {
                    _path.MoveTo(new(start, bottom));
                    _path.LineTo(new(start, highest));
                    _isEmpty = false;
                }
            }

            _previous = (start, end, top);
        }

        /// <summary>Draws the lines in the color of the page.</summary>
        public void Paint(PictureBuilder builder, Rgba32 color, FigureStyle style)
        {
            if (!_isEmpty)
            {
                // Like the outline of a marker, the line has the opacity of its layer.
                builder.DrawPath(_path.Build(), new(Edge(style) with { A = color.A }, LineWidth));
            }
        }

        private static bool IsWide(double start, double end) => Math.Abs(end - start) >= MinBinWidth - WidthSlack;
    }
}

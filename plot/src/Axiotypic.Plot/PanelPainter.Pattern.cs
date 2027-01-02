// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <content>Draws the patterns of bars, bins, rectangles and cells without a number.</content>
internal static partial class PanelPainter
{
    private const double PatternWidth = 1;
    private const double PatternGap = 6;
    private const double MaxPatternLines = 1000;

    // Boxes that together are wider than this many gaps do not share a picture. A bitmap draws all of its lines for each box.
    private const double MaxSharedGaps = 8;

    // A bitmap needs about 70 edges for each dot at four pixels to a unit, and can have two million.
    private const double MaxPatternDots = 20_000;

    /// <summary>
    /// Draws the pattern that tells the filled marks of a series from those of another without their color. The first style has
    /// none, so a figure with one series has plain bars.
    /// </summary>
    /// <remarks>
    /// The lines start from the area and not from the box, so that they continue from one bin to the next. A clip draws its whole
    /// picture again, so a pattern of the whole area for each box would soon need too much work in a bitmap. Neighboring boxes
    /// share a picture only when it is little larger than each of them.
    /// </remarks>
    /// <param name="builder">Where to draw.</param>
    /// <param name="layer">The layer that has the pattern.</param>
    /// <param name="area">The plot area, where the lines start.</param>
    /// <param name="boxes">The filled rectangles.</param>
    /// <param name="items">The item number of each box, or nothing for boxes without numbers.</param>
    /// <param name="theme">The theme of the figure.</param>
    /// <param name="color">The color of the boxes.</param>
    /// <param name="cancellationToken">Stops the drawing.</param>
    private static void PaintPattern(
        PictureBuilder builder, PreparedLayer layer, RectD area, ReadOnlySpan<RectD> boxes, ReadOnlySpan<int> items,
        PlotTheme theme, Rgba32 color, CancellationToken cancellationToken)
    {
        var pattern = Pattern(layer);
        if (pattern == FillPattern.Plain)
        {
            return;
        }

        // Keep the theme's ink for its own palette. On a custom fill use a contrasting light or dark pattern.
        var ink = theme == PlotTheme.Light ? Colors.Black : Background(theme);
        if (layer.Style.Color is not null)
        {
            ink = (299 * color.R) + (587 * color.G) + (114 * color.B) < 128000 ? Colors.White : Colors.Black;
        }

        PaintPattern(builder, pattern, ink with { A = color.A }, area, boxes, items, cancellationToken);
    }

    /// <summary>Draws a pattern in this color over rectangles.</summary>
    private static void PaintPattern(
        PictureBuilder builder, FillPattern pattern, Rgba32 ink, RectD area, ReadOnlySpan<RectD> boxes, ReadOnlySpan<int> items,
        CancellationToken cancellationToken)
    {
        var (width, height) = (area.Width, area.Height);

        // A page can be so large that lines or dots at the usual distance would never end, or would need too many edges in a bitmap.
        var gap = Math.Max(PatternGap, (width + height) / MaxPatternLines);
        gap = pattern == FillPattern.Dots ? Math.Max(gap, Math.Sqrt(width / MaxPatternDots) * Math.Sqrt(height)) : gap;
        var pen = pattern == FillPattern.Dots
            ? new Pen(ink, 2 * PatternWidth) { Cap = LineCap.Round, Dashes = [0, gap] }
            : new Pen(ink, PatternWidth);
        for (var next = 0; next < boxes.Length;)
        {
            var first = next;
            var bounds = FindGroup(boxes, ref next);

            // End the lines just outside the boxes, so that the clip cuts them and not their own ends. The area has its origin here.
            var (left, right) = (Math.Max(0, bounds.X - area.X - PatternWidth), Math.Min(width, bounds.Right - area.X + PatternWidth));
            var (top, bottom) = (Math.Max(0, bounds.Y - area.Y - PatternWidth), Math.Min(height, bounds.Bottom - area.Y + PatternWidth));
            var path = new PathBuilder();
            if (pattern is FillPattern.RisingLines or FillPattern.CrossedLines)
            {
                AddDiagonals(left, right, falling: false);
            }

            if (pattern is FillPattern.FallingLines or FillPattern.CrossedLines)
            {
                AddDiagonals(width - right, width - left, falling: true);
            }

            if (pattern is FillPattern.Dots or FillPattern.HorizontalLines)
            {
                // The dots of a dashed line are whole gaps apart, counted from the left of the area.
                var start = pattern == FillPattern.Dots ? Math.Ceiling(left / gap) * gap : left;
                for (var i = FirstLine(top); (i + 0.5) * gap < bottom && start < right; i++)
                {
                    AddLine(start, (i + 0.5) * gap, right, (i + 0.5) * gap);
                }
            }

            var lines = new PictureBuilder(default);
            lines.DrawPath(path.Build(), pen);
            var picture = lines.Build();
            for (var i = first; i < next; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (items.IsEmpty)
                {
                    builder.DrawPicture(picture, Affine2D.Identity, boxes[i]);
                }
                else
                {
                    builder.DrawNumberedPicture(picture, Affine2D.Identity, boxes[i], items[i]);
                }
            }

            // Every point of a diagonal has the same sum of its distances from the top and from the side where it starts.
            void AddDiagonals(double near, double far, bool falling)
            {
                for (var i = FirstLine(near + top); (i + 0.5) * gap < far + bottom; i++)
                {
                    var sum = (i + 0.5) * gap;
                    var (start, low) = (Math.Max(near, sum - bottom), Math.Min(sum - near, bottom));
                    var (end, high) = (Math.Min(sum - top, far), Math.Max(top, sum - far));
                    AddLine(falling ? width - start : start, low, falling ? width - end : end, high);
                }
            }

            void AddLine(double x1, double y1, double x2, double y2)
            {
                path.MoveTo(new(area.X + x1, area.Y + y1));
                path.LineTo(new(area.X + x2, area.Y + y2));
            }
        }

        double FirstLine(double distance) => Math.Ceiling((distance / gap) - 0.5);

        // The number of lines that cross a box is in proportion to its width plus its height. Sharing at most doubles it. Dots fill
        // the box instead, so each box gets its own.
        RectD FindGroup(ReadOnlySpan<RectD> boxes, ref int next)
        {
            var bounds = boxes[next++];
            var smallest = bounds.Width + bounds.Height;
            for (; pattern != FillPattern.Dots && next < boxes.Length; next++)
            {
                var box = boxes[next];
                var wider = RectD.FromCorners(
                    new(Math.Min(bounds.X, box.X), Math.Min(bounds.Y, box.Y)),
                    new(Math.Max(bounds.Right, box.Right), Math.Max(bounds.Bottom, box.Bottom)));
                smallest = Math.Min(smallest, box.Width + box.Height);
                if (wider.Width > MaxSharedGaps * gap || wider.Width + wider.Height > 2 * smallest)
                {
                    break;
                }

                bounds = wider;
            }

            return bounds;
        }
    }
}

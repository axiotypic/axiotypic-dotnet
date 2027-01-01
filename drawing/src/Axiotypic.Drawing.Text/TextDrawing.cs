// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Typography;

namespace Axiotypic.Drawing.Text;

/// <summary>Draws text into a picture as the outlines of its glyphs, so that the picture needs no font.</summary>
/// <remarks>
/// It uses the positions in the <see cref="TextLine"/> and measures nothing again. The picture does not keep the font in
/// use. Any number of threads can draw text at once, each with its own <see cref="PictureBuilder"/>.
/// </remarks>
public static class TextDrawing
{
    /// <summary>Draws a line of text.</summary>
    /// <remarks>
    /// <para>
    /// A transparent line or a line with no ink records nothing. To turn or scale a label, draw it into a picture of
    /// its own and place that with <see cref="PictureBuilder.DrawPicture(Picture, Affine2D)"/>.
    /// </para>
    /// <para>
    /// <see cref="SvgWriter"/> includes the original text in the label's title and the file's description, even when
    /// a clip hides the label in a visible picture. It replaces characters that XML forbids with U+FFFD.
    /// </para>
    /// <para>
    /// An SVG file defines each visible glyph once per <see cref="FontFace"/> object and glyph ID, across all sizes
    /// and calls. Spaces and hidden glyphs remain in the original text.
    /// </para>
    /// </remarks>
    /// <param name="picture">The builder to draw into.</param>
    /// <param name="line">The line, from <see cref="TextLayout"/>.</param>
    /// <param name="baseline">Where the baseline starts. The first pen position goes here.</param>
    /// <param name="color">The color of the glyphs.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="picture"/> or <paramref name="line"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The scale from font units to page units is too small or too large for <see cref="Affine2D.TryInvert"/>.
    /// </exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public static void DrawText(this PictureBuilder picture, TextLine line, PointD baseline, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(line);

        if (color.A == 0 || line.InkBounds is null)
        {
            // An invisible line has the same size limits as a visible one.
            foreach (var run in line.Runs)
            {
                _ = ScaleOf(run);
            }

            return;
        }

        // The size of a page does not limit what a nested picture shows, so these need none.
        var label = new PictureBuilder(default);

        // A glyph stays in font units, and the picture around it is scaled. One shape then serves every size.
        foreach (var runs in line.Runs.GroupBy(ScaleOf))
        {
            // Within a scale, keep each shared path in order of first use. All glyphs have the same color.
            var copies = new OrderedDictionary<Path2D, List<PointD>>();
            foreach (var run in runs)
            {
                // A repeated glyph, including a run of spaces, needs just one lookup in both caches.
                var previousId = -1;
                List<PointD>? origins = null;
                foreach (var glyph in run.Glyphs)
                {
                    if (glyph.IsHidden)
                    {
                        continue;
                    }

                    if (glyph.GlyphId != previousId)
                    {
                        previousId = glyph.GlyphId;
                        var shape = GlyphShapes.Of(run.Face, previousId);
                        if (shape.Commands.IsEmpty)
                        {
                            origins = null;
                        }
                        else if (!copies.TryGetValue(shape, out origins))
                        {
                            origins = [];
                            copies.Add(shape, origins);
                        }
                    }

                    origins?.Add(new(
                        (glyph.OriginX + glyph.OffsetX) / runs.Key,
                        (glyph.OriginY + glyph.OffsetY) / runs.Key));
                }
            }

            var glyphs = new PictureBuilder(default);
            foreach (var (shape, origins) in copies)
            {
                glyphs.DrawSymbols(shape, CollectionsMarshal.AsSpan(origins), color);
            }

            label.DrawPicture(glyphs.Build(), Affine2D.CreateScale(runs.Key));
        }

        picture.DrawOutlinedText(label.Build(), baseline, line.Text);

        static double ScaleOf(GlyphRun run)
        {
            var scale = run.Size / run.Face.UnitsPerEm;
            if (!Affine2D.CreateScale(scale).TryInvert(out _))
            {
                throw new ArgumentException("The size of the text is too large or too small to draw.", nameof(line));
            }

            return scale;
        }
    }

    /// <summary>Moves the ink bounds of a line to its baseline in the picture.</summary>
    /// <remarks>The edges round outward so the rectangle covers the ink even far from the origin.</remarks>
    /// <param name="bounds">The edges, such as <see cref="TextLine.InkBounds"/>.</param>
    /// <param name="baseline">Where the baseline starts, as in <see cref="DrawText"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">An edge of <paramref name="bounds"/> is not finite.</exception>
    /// <exception cref="OverflowException">The result is too large for a coordinate.</exception>
    public static RectD ToRectD(this TextBounds bounds, PointD baseline)
    {
        var left = Finite.Argument(bounds.Left, nameof(bounds));
        var top = Finite.Argument(bounds.Top, nameof(bounds));
        var right = Finite.Argument(bounds.Right, nameof(bounds));
        var bottom = Finite.Argument(bounds.Bottom, nameof(bounds));

        return RectD.FromCorners(
            new(Outward.AddDown(baseline.X, Math.Min(left, right)), Outward.AddDown(baseline.Y, Math.Min(top, bottom))),
            new(Outward.AddUp(baseline.X, Math.Max(left, right)), Outward.AddUp(baseline.Y, Math.Max(top, bottom))));
    }
}

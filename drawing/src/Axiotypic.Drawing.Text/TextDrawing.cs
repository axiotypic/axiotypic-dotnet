// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    /// A line that paints nothing, such as one of spaces, records nothing. To turn or scale a text, draw it into a
    /// picture of its own and place that with <see cref="PictureBuilder.DrawPicture(Picture, Affine2D)"/>.
    /// </para>
    /// <para>
    /// The picture also holds the original text, and <see cref="SvgWriter"/> writes it as a title on the glyphs and in the
    /// description of the file. A file shows U+FFFD for each character that XML does not allow, such as a control
    /// character. The style must ask for <see cref="UnsupportedText.Replace"/> to have one in a line.
    /// </para>
    /// <para>
    /// An SVG file defines each glyph once, whatever the number of its uses, sizes and calls. Two glyphs are the same if
    /// they come from the same <see cref="FontFace"/> object, so load each font once.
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
    /// The size of the text is below about 1e-150 or above about 1e150.
    /// </exception>
    /// <exception cref="OverflowException">The picture would be too wide or tall to have finite bounds.</exception>
    public static void DrawText(this PictureBuilder picture, TextLine line, PointD baseline, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(line);

        // The size of a page does not limit what a nested picture shows, so these need none.
        var label = new PictureBuilder(default);

        // A glyph stays in font units, and the picture around it is scaled. One shape then serves every size.
        foreach (var runs in line.Runs.GroupBy(run => run.Size / run.Face.UnitsPerEm))
        {
            var scaling = Affine2D.Scaling(runs.Key);
            if (!scaling.TryInvert(out _))
            {
                throw new ArgumentException("The size of the text is too large or too small to draw.", nameof(line));
            }

            var glyphs = new PictureBuilder(default);
            var copies = runs.SelectMany(run => run.Glyphs, (run, glyph) => (run.Face, Glyph: glyph))
                .GroupBy(copy => (copy.Face, copy.Glyph.GlyphId), copy => copy.Glyph);
            foreach (var copy in copies)
            {
                PointD[] origins =
                [
                    .. copy.Select(glyph => new PointD(
                        (glyph.OriginX + glyph.OffsetX) / runs.Key,
                        (glyph.OriginY + glyph.OffsetY) / runs.Key)),
                ];
                glyphs.DrawSymbols(GlyphShapes.Of(copy.Key.Face, copy.Key.GlyphId), origins, color);
            }

            label.DrawPicture(glyphs.Build(), scaling);
        }

        picture.DrawOutlinedText(label.Build(), baseline, line.Text);
    }

    /// <summary>Turns the edges of what a line paints into a rectangle of the picture.</summary>
    /// <param name="bounds">The edges, such as <see cref="TextLine.InkBounds"/>.</param>
    /// <param name="baseline">Where the baseline starts, as in <see cref="DrawText"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">An edge is not finite.</exception>
    /// <exception cref="OverflowException">The result is too large for a coordinate.</exception>
    public static RectD ToRectD(this TextBounds bounds, PointD baseline)
    {
        return RectD.FromCorners(
            baseline + new VectorD(bounds.Left, bounds.Top),
            baseline + new VectorD(bounds.Right, bounds.Bottom));
    }
}

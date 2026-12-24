// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Svg;

/// <summary>Writes a figure as an SVG file in one call.</summary>
/// <remarks>
/// <para>
/// Each call checks the figure, lays it out and writes the result. To write one figure at several sizes, prepare it once with
/// <see cref="Figure.Prepare"/> and write the picture of each layout with <see cref="SvgWriter"/>.
/// </para>
/// <para>
/// The labels are outlines, so the file needs no font. The numbers that place things in the file do not depend on any culture.
/// The labels use the culture of the figure, which is the invariant one unless <see cref="Figure.WithCulture"/> sets another.
/// </para>
/// <para>
/// A style that replaces unsupported text can change a label, and these calls do not say so. Use
/// <see cref="PreparedFigure.TryLayout"/> to get the list.
/// </para>
/// </remarks>
public static class PlotSvg
{
    /// <summary>Writes a figure with one panel, on a page of 640 by 480 with DejaVu Sans at a size of 12.</summary>
    /// <param name="panel">The panel.</param>
    /// <param name="stream">Where to write the file, in UTF-8. It stays open.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="PlotException">
    /// The panel has a problem, a label cannot be drawn, or the page is too small. Nothing is written.
    /// </exception>
    public static void Write(Panel panel, Stream stream)
    {
        Write(Figure.Single(panel), stream);
    }

    /// <summary>Writes a figure with one panel.</summary>
    /// <param name="panel">The panel.</param>
    /// <param name="stream">Where to write the file, in UTF-8. It stays open.</param>
    /// <param name="size">The size of the page, in logical units.</param>
    /// <param name="style">How to set the titles and the labels.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The size of the text is below about 1e-150 or above about 1e150.</exception>
    /// <exception cref="PlotException">
    /// The panel has a problem, a label cannot be drawn, or the page is too small. Nothing is written.
    /// </exception>
    /// <exception cref="OverflowException">
    /// The page is so large that a double cannot hold a coordinate of the drawing. Nothing is written.
    /// </exception>
    public static void Write(Panel panel, Stream stream, SizeD size, TextStyle style)
    {
        Write(Figure.Single(panel), stream, size, style);
    }

    /// <summary>Writes a figure on a page of 640 by 480, with DejaVu Sans at a size of 12.</summary>
    /// <param name="figure">The figure.</param>
    /// <param name="stream">Where to write the file, in UTF-8. It stays open.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="PlotException">
    /// The figure has a problem, a label cannot be drawn, or the page is too small. Nothing is written.
    /// </exception>
    public static void Write(Figure figure, Stream stream)
    {
        // Only the calls with no style may name the font. A program that never makes them can then leave it out.
        Write(figure, stream, new SizeD(640, 480), new TextStyle(DejaVuSans.Regular, 12));
    }

    /// <summary>Writes a figure.</summary>
    /// <param name="figure">The figure.</param>
    /// <param name="stream">Where to write the file, in UTF-8. It stays open.</param>
    /// <param name="size">The size of the page, in logical units.</param>
    /// <param name="style">How to set the titles and the labels.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The size of the text is below about 1e-150 or above about 1e150.</exception>
    /// <exception cref="PlotException">
    /// The figure has a problem, a label cannot be drawn, or the page is too small. Nothing is written.
    /// </exception>
    /// <exception cref="OverflowException">
    /// The page is so large that a double cannot hold a coordinate of the drawing. Nothing is written.
    /// </exception>
    public static void Write(Figure figure, Stream stream, SizeD size, TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(figure);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(style);
        var layout = figure.Prepare().Layout(size, style);
        SvgWriter.Write(layout.Picture, stream);
    }
}

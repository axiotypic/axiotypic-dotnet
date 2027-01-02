// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Plot.Raster;

/// <summary>Renders the default layout of a figure as PNG or RGBA pixels, or some of its layers as images inside SVG.</summary>
/// <remarks>
/// A figure uses the default 640 by 480 page. Call <see cref="Figure.Layout()"/> once to reuse a layout,
/// or pass a size and style to choose a different page. The scale gives pixels per logical unit.
/// Cancellation is checked during preparation, layout and rendering. It comes before the problems of the figure. For the full
/// list, call <see cref="Figure.Prepare(CancellationToken)"/> with <see cref="CancellationToken.None"/> first.
/// </remarks>
public static class FigureRasterExtensions
{
    /// <summary>Writes the default layout as PNG and leaves the stream open.</summary>
    /// <remarks>Preparation and layout finish before writing starts. Discard partial output if writing stops.</remarks>
    /// <exception cref="ArgumentNullException">The figure or stream is null.</exception>
    /// <exception cref="PlotException">The figure has a problem or the labels do not fit.</exception>
    /// <inheritdoc cref="PlotLayoutRasterExtensions.WritePng"/>
    public static void WritePng(this Figure figure, Stream stream, double scale = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(figure);
        ArgumentNullException.ThrowIfNull(stream);
        CheckScale(scale);
        CheckStream(stream);
        figure.Layout(cancellationToken).WritePng(stream, scale, cancellationToken);
    }

    /// <summary>Renders the default layout into a new bitmap. Dispose it after use.</summary>
    /// <exception cref="ArgumentNullException">The figure is null.</exception>
    /// <exception cref="PlotException">The figure has a problem or the labels do not fit.</exception>
    /// <inheritdoc cref="PlotLayoutRasterExtensions.ToBitmap"/>
    public static RasterBitmap ToBitmap(this Figure figure, double scale = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(figure);
        CheckScale(scale);
        return figure.Layout(cancellationToken).ToBitmap(scale, cancellationToken);
    }

    /// <summary>
    /// Writes the default layout as SVG with the chosen layers as embedded PNG images. Leaves the stream open.
    /// </summary>
    /// <param name="figure">The figure.</param>
    /// <param name="stream">Where to write the SVG, in UTF-8.</param>
    /// <param name="bitmapLayers">
    /// The keys of the layers to turn into images. A key chooses its layer in every panel that has one.
    /// </param>
    /// <param name="scale">Pixels per logical unit. A logical inch is 96 units, so 3.125 gives 300 pixels per inch.</param>
    /// <param name="idPrefix">The text that starts each identifier in the file. An empty prefix counts as none.</param>
    /// <param name="cancellationToken">Stops the layout and the rendering of the images.</param>
    /// <exception cref="ArgumentNullException">The figure, stream, list of layers or prefix is null.</exception>
    /// <exception cref="PlotException">The figure has a problem or the labels do not fit.</exception>
    /// <inheritdoc cref="PlotLayoutRasterExtensions.WriteSvg(PlotLayout, Stream, IEnumerable{string}, double, string, CancellationToken)"/>
#pragma warning disable RS0026 // The type of the required list separates the overloads.
    public static void WriteSvg(
        this Figure figure,
        Stream stream,
        IEnumerable<string> bitmapLayers,
        double scale,
        string idPrefix = "",
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(figure);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(bitmapLayers);
        ArgumentNullException.ThrowIfNull(idPrefix);
        SvgText.CheckIdPrefix(idPrefix, nameof(idPrefix));
        CheckScale(scale);
        CheckStream(stream);
        figure.Layout(cancellationToken).WriteSvg(stream, bitmapLayers, scale, idPrefix, cancellationToken);
    }

    /// <summary>
    /// Writes the default layout as SVG with the chosen layers of single panels as embedded PNG images. Leaves the
    /// stream open.
    /// </summary>
    /// <param name="figure">The figure.</param>
    /// <param name="stream">Where to write the SVG, in UTF-8.</param>
    /// <param name="bitmapLayers">
    /// The layers to turn into images. Each pair has the key of a panel, such as <c>panel-2</c>, and the key of a layer in it.
    /// </param>
    /// <param name="scale">Pixels per logical unit. A logical inch is 96 units, so 3.125 gives 300 pixels per inch.</param>
    /// <param name="idPrefix">The text that starts each identifier in the file. An empty prefix counts as none.</param>
    /// <param name="cancellationToken">Stops the layout and the rendering of the images.</param>
    /// <exception cref="ArgumentNullException">The figure, stream, list of layers or prefix is null.</exception>
    /// <exception cref="PlotException">The figure has a problem or the labels do not fit.</exception>
    /// <inheritdoc cref="PlotLayoutRasterExtensions.WriteSvg(PlotLayout, Stream, IEnumerable{ValueTuple{string, string}}, double, string, CancellationToken)"/>
#pragma warning disable RS0026 // The type of the required list separates the overloads.
    [OverloadResolutionPriority(-1)] // An empty list [] could be for either overload. Both then write the same file.
    public static void WriteSvg(
        this Figure figure,
        Stream stream,
        IEnumerable<(string PanelKey, string Key)> bitmapLayers,
        double scale,
        string idPrefix = "",
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(figure);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(bitmapLayers);
        ArgumentNullException.ThrowIfNull(idPrefix);
        SvgText.CheckIdPrefix(idPrefix, nameof(idPrefix));
        CheckScale(scale);
        CheckStream(stream);
        figure.Layout(cancellationToken).WriteSvg(stream, bitmapLayers, scale, idPrefix, cancellationToken);
    }

    private static void CheckStream(Stream stream)
    {
        if (!stream.CanWrite)
        {
            throw new ArgumentException("Use a writable stream.", nameof(stream));
        }
    }

    // Reject invalid input before preparing the figure. The renderer checks the scaled page dimensions.
    private static void CheckScale(double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "Use a positive finite scale.");
        }
    }
}

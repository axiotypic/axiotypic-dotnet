// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Plot.Raster;

/// <summary>Renders a completed layout as PNG or RGBA pixels, or some of its layers as images inside SVG.</summary>
/// <remarks>
/// The scale gives pixels per logical unit. Each dimension rounds up to a whole pixel.
/// The limits are 65,536 pixels per side and 64 million pixels in all. They apply to each image.
/// </remarks>
public static class PlotLayoutRasterExtensions
{
    /// <summary>Writes the layout as PNG and leaves the stream open.</summary>
    /// <remarks>Discard partial output if rendering, writing or cancellation interrupts the call.</remarks>
    /// <exception cref="ArgumentNullException">The layout or stream is null.</exception>
    /// <exception cref="ArgumentException">The stream is not writable.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not positive and finite or the image is too large.</exception>
    /// <exception cref="RasterizationException">The drawing needs too much geometry or work.</exception>
    /// <exception cref="OverflowException">A calculation on the geometry overflows.</exception>
    /// <exception cref="IOException">The stream failed to accept the data.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static void WritePng(this PlotLayout layout, Stream stream, double scale = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layout);
        PngWriter.Write(layout.Picture, stream, scale, cancellationToken: cancellationToken);
    }

    /// <summary>Renders the layout into a new bitmap. Dispose it after use.</summary>
    /// <exception cref="ArgumentNullException">The layout is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not positive and finite or the image is too large.</exception>
    /// <exception cref="RasterizationException">The drawing needs too much geometry or work.</exception>
    /// <exception cref="OverflowException">A calculation on the geometry overflows.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static RasterBitmap ToBitmap(this PlotLayout layout, double scale = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return Rasterizer.Render(layout.Picture, scale, cancellationToken: cancellationToken);
    }

    /// <summary>Writes the layout as SVG with the chosen layers as embedded PNG images. Leaves the stream open.</summary>
    /// <remarks>
    /// <para>
    /// Choose layers with so many marks that the SVG is large or slow to open. The axes, labels, legend and other layers stay
    /// vectors, and everything keeps its place and its order. Without any layers, the file is the same as from
    /// <see cref="PlotLayout.WriteSvg(Stream, string)"/>.
    /// </para>
    /// <para>
    /// An image covers the marks that show, including any that stick out over the edge of the plot area. Chosen layers
    /// of a panel with nothing drawn between them share one image.
    /// </para>
    /// <para>
    /// All images are ready before writing starts, so a refused or canceled request writes nothing. Discard partial output if
    /// writing itself fails.
    /// </para>
    /// </remarks>
    /// <param name="layout">The layout.</param>
    /// <param name="stream">Where to write the SVG, in UTF-8.</param>
    /// <param name="bitmapLayers">
    /// The keys of the layers to turn into images, such as <c>observations</c>. A key chooses its layer in every panel that has
    /// one. To choose a layer in one panel, give pairs of keys to the other overload.
    /// </param>
    /// <param name="scale">
    /// Pixels per logical unit. A logical inch is 96 units, so 3.125 gives 300 pixels per inch at the size of the page.
    /// </param>
    /// <param name="idPrefix">
    /// The text that starts each identifier in the file, as for <see cref="PlotLayout.WriteSvg(Stream, string)"/>. An empty
    /// prefix counts as none.
    /// </param>
    /// <param name="cancellationToken">
    /// Stops reading the list of layers and rendering the images. Writing the file is not interrupted.
    /// </param>
    /// <exception cref="ArgumentNullException">The layout, stream, list of layers or prefix is null.</exception>
    /// <exception cref="ArgumentException">
    /// No panel has a layer with one of the keys, the stream is not writable, or the prefix has a character that it cannot
    /// have.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not positive and finite or an image is too large.</exception>
    /// <exception cref="RasterizationException">A chosen layer needs too much geometry or work.</exception>
    /// <exception cref="OverflowException">A calculation on the geometry overflows.</exception>
    /// <exception cref="IOException">The stream failed to accept the data.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
#pragma warning disable RS0026 // The type of the required list separates the overloads.
    public static void WriteSvg(
        this PlotLayout layout,
        Stream stream,
        IEnumerable<string> bitmapLayers,
        double scale,
        string idPrefix = "",
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(bitmapLayers);
        ArgumentNullException.ThrowIfNull(idPrefix);
        SvgText.CheckIdPrefix(idPrefix, nameof(idPrefix));
        var parts = layout.FindParts(bitmapLayers, nameof(bitmapLayers), cancellationToken);
        MixedSvgWriter.Write(layout.Picture, stream, parts, scale, layout.DescribeSvg(idPrefix), cancellationToken);
    }

    /// <summary>
    /// Writes the layout as SVG with the chosen layers of single panels as embedded PNG images. Leaves the stream open.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="stream">Where to write the SVG, in UTF-8.</param>
    /// <param name="bitmapLayers">
    /// The layers to turn into images. Each pair has the key of a panel, such as <c>panel-2</c>, and the key of a layer in it.
    /// </param>
    /// <param name="scale">
    /// Pixels per logical unit. A logical inch is 96 units, so 3.125 gives 300 pixels per inch at the size of the page.
    /// </param>
    /// <param name="idPrefix">The text that starts each identifier in the file. An empty prefix counts as none.</param>
    /// <param name="cancellationToken">
    /// Stops reading the list of layers and rendering the images. Writing the file is not interrupted.
    /// </param>
    /// <exception cref="ArgumentException">
    /// The figure has no panel or no layer for one of the pairs, the stream is not writable, or the prefix has a character that
    /// it cannot have.
    /// </exception>
    /// <inheritdoc cref="WriteSvg(PlotLayout, Stream, IEnumerable{string}, double, string, CancellationToken)"/>
#pragma warning disable RS0026 // The type of the required list separates the overloads.
    [OverloadResolutionPriority(-1)] // An empty list [] could be for either overload. Both then write the same file.
    public static void WriteSvg(
        this PlotLayout layout,
        Stream stream,
        IEnumerable<(string PanelKey, string Key)> bitmapLayers,
        double scale,
        string idPrefix = "",
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(bitmapLayers);
        ArgumentNullException.ThrowIfNull(idPrefix);
        SvgText.CheckIdPrefix(idPrefix, nameof(idPrefix));
        var parts = layout.FindParts(bitmapLayers, nameof(bitmapLayers), cancellationToken);
        MixedSvgWriter.Write(layout.Picture, stream, parts, scale, layout.DescribeSvg(idPrefix), cancellationToken);
    }
}

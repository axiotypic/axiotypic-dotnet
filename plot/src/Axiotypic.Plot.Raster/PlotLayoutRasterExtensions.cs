// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing.Raster;

namespace Axiotypic.Plot.Raster;

/// <summary>Renders a completed layout as PNG or RGBA pixels.</summary>
/// <remarks>
/// The scale gives pixels per logical unit. Each dimension rounds up to a whole pixel.
/// The limits are 65,536 pixels per side and 64 million pixels in all.
/// </remarks>
public static class PlotLayoutRasterExtensions
{
    /// <summary>Writes the layout as PNG and leaves the stream open.</summary>
    /// <remarks>Discard partial output if rendering, writing or cancellation interrupts the call.</remarks>
    /// <exception cref="ArgumentNullException">The layout or stream is null.</exception>
    /// <exception cref="ArgumentException">The stream is not writable.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not positive and finite or the image is too large.</exception>
    /// <exception cref="InvalidOperationException">The drawing exceeds a limit of the rasterizer.</exception>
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
    /// <exception cref="InvalidOperationException">The drawing exceeds a limit of the rasterizer.</exception>
    /// <exception cref="OverflowException">A calculation on the geometry overflows.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static RasterBitmap ToBitmap(this PlotLayout layout, double scale = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return Rasterizer.Render(layout.Picture, scale, cancellationToken: cancellationToken);
    }
}

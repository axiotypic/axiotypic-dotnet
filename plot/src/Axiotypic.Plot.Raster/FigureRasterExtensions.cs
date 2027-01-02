// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing.Raster;

namespace Axiotypic.Plot.Raster;

/// <summary>Renders the default layout of a figure as PNG or RGBA pixels.</summary>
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
        if (!stream.CanWrite)
        {
            throw new ArgumentException("Use a writable stream.", nameof(stream));
        }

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

    // Reject invalid input before preparing the figure. The renderer checks the scaled page dimensions.
    private static void CheckScale(double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "Use a positive finite scale.");
        }
    }
}

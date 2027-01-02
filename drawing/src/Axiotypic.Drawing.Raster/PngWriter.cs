// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>Writes non-interlaced sRGB RGBA8 PNG images to streams without seeking or closing them.</summary>
/// <remarks>Discard partial output if rendering, writing or cancellation interrupts a call.</remarks>
public static class PngWriter
{
    /// <summary>Writes a picture one band at a time, without allocating a full bitmap.</summary>
    /// <param name="picture">The recorded picture.</param>
    /// <param name="stream">A writable stream, left open.</param>
    /// <param name="scale">Pixels per logical unit.</param>
    /// <param name="background">The initial page color, transparent by default.</param>
    /// <param name="cancellationToken">Stops rendering or writing.</param>
    /// <exception cref="ArgumentNullException">The picture or stream is null.</exception>
    /// <exception cref="ArgumentException">
    /// The stream is not writable, for example because it is read-only or closed. Nothing is written.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale or scaled dimensions are invalid.</exception>
    /// <exception cref="RasterizationException">The picture needs too much geometry or work, or cannot be drawn.</exception>
    /// <exception cref="OverflowException">A calculation on the geometry overflows.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    /// <exception cref="IOException">
    /// The stream failed to accept the data. It can hold part of the file, which the caller should discard.
    /// </exception>
    public static void Write(
        Picture picture,
        Stream stream,
        double scale = 1,
        Rgba32 background = default,
        CancellationToken cancellationToken = default)
    {
        var size = RasterSize.Measure(picture, scale);
        Validate(stream);
        Write(picture, stream, size, Affine2D.CreateScale(scale), background, cancellationToken);
    }

    /// <summary>Writes the part of a picture that a transform puts inside an image of the given size.</summary>
    internal static void Write(
        Picture picture,
        Stream stream,
        RasterSize size,
        Affine2D transform,
        Rgba32 background,
        CancellationToken cancellationToken)
    {
        var plan = new RenderPlan(picture, size, transform, background, cancellationToken);
        PngEncoder.Write(stream, size, row => plan.Render(new byte[size.RowBytes], 0, row), cancellationToken);
    }

    /// <summary>Writes an existing bitmap without taking ownership of it or the stream.</summary>
    /// <exception cref="ArgumentNullException">The bitmap or stream is null.</exception>
    /// <exception cref="ArgumentException">
    /// The stream is not writable, for example because it is read-only or closed. Nothing is written.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The bitmap has been disposed.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    /// <exception cref="IOException">
    /// The stream failed to accept the data. It can hold part of the file, which the caller should discard.
    /// </exception>
    public static void WriteBitmap(RasterBitmap bitmap, Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        Validate(stream);
        _ = bitmap.GetRowSpan(0);
        PngEncoder.Write(stream, new(bitmap.Width, bitmap.Height), writeRow =>
        {
            for (var y = 0; y < bitmap.Height; y++)
            {
                writeRow(bitmap.GetRowSpan(y));
            }
        }, cancellationToken);
    }

    private static void Validate(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanWrite)
        {
            throw new ArgumentException("Use a writable stream.", nameof(stream));
        }
    }
}

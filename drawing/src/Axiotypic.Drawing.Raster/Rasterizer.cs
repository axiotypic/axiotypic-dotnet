// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>Renders pictures as top-down, straight RGBA8 rows in sRGB.</summary>
/// <remarks>
/// Dimensions round up to whole pixels. A bitmap can have at most 65,536 pixels on either axis and 64 million
/// pixels in total. The renderer uses 8 by 8 coverage samples per pixel and blends in encoded sRGB before rounding.
/// A fully transparent pixel has zero in all four channels. See the README for geometry and replay limits.
/// </remarks>
public static class Rasterizer
{
    /// <summary>Gets the size of the image that a picture renders to, without rendering it.</summary>
    /// <remarks>
    /// Use it to allocate a buffer for <see cref="RenderInto"/>. <see cref="Render"/> and <see cref="PngWriter"/> give
    /// an image of the same size. This checks only the scale and the size. Rendering can still fail later if the picture
    /// exceeds a geometry or replay limit.
    /// </remarks>
    /// <param name="picture">The recorded picture.</param>
    /// <param name="scale">Pixels per logical unit.</param>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not positive and finite or the page is empty or too large.</exception>
    public static RasterSize GetPixelSize(Picture picture, double scale = 1) => RasterSize.Measure(picture, scale);

    /// <summary>Renders a picture into a new bitmap. Dispose the bitmap when finished reading it.</summary>
    /// <param name="picture">The recorded picture.</param>
    /// <param name="scale">Pixels per logical unit.</param>
    /// <param name="background">The initial page color, transparent by default.</param>
    /// <param name="cancellationToken">Stops preparation and rendering.</param>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not positive and finite or the page is empty or too large.</exception>
    /// <exception cref="RasterizationException">The picture needs too much geometry or work, or cannot be drawn.</exception>
    /// <exception cref="OverflowException">A calculation on the geometry overflows.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static RasterBitmap Render(
        Picture picture,
        double scale = 1,
        Rgba32 background = default,
        CancellationToken cancellationToken = default)
    {
        var size = RasterSize.Measure(picture, scale);
        var plan = new RenderPlan(picture, size, Affine2D.CreateScale(scale), background, cancellationToken);
        var bitmap = new RasterBitmap(size);
        try
        {
            plan.Render(bitmap.Pixels, size.RowBytes);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    /// <summary>Replaces the pixels in a caller-owned buffer. Row padding is untouched.</summary>
    /// <remarks>Cancellation or a rendering error can leave completed rows in the destination.</remarks>
    /// <param name="picture">The recorded picture.</param>
    /// <param name="destination">
    /// Space for all rows. The last row needs no padding. <see cref="RasterSize.GetRequiredByteCount"/> gives the length.
    /// </param>
    /// <param name="stride">Bytes between row starts, at least <see cref="RasterSize.RowBytes"/>.</param>
    /// <param name="scale">Pixels per logical unit.</param>
    /// <param name="background">The initial page color, transparent by default.</param>
    /// <param name="cancellationToken">Stops preparation and rendering.</param>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale, size or stride is invalid.</exception>
    /// <exception cref="ArgumentException">The destination is too short.</exception>
    /// <exception cref="RasterizationException">The picture needs too much geometry or work, or cannot be drawn.</exception>
    /// <exception cref="OverflowException">A calculation on the geometry overflows.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static void RenderInto(
        Picture picture,
        Span<byte> destination,
        int stride,
        double scale = 1,
        Rgba32 background = default,
        CancellationToken cancellationToken = default)
    {
        var size = RasterSize.Measure(picture, scale);
        size.Validate(destination, stride);
        var plan = new RenderPlan(picture, size, Affine2D.CreateScale(scale), background, cancellationToken);
        plan.Render(destination, stride);
    }
}

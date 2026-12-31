// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>The size in pixels of a rendered picture, and the bytes that its RGBA8 rows need.</summary>
/// <remarks>
/// <see cref="Rasterizer.GetPixelSize"/> gives the size of a picture. In C#, <c>default(RasterSize)</c> has no pixels and
/// needs no bytes.
/// </remarks>
public readonly record struct RasterSize
{
    internal RasterSize(int width, int height)
    {
        Width = width;
        Height = height;
    }

    /// <summary>Gets the number of pixels across.</summary>
    public int Width { get; }

    /// <summary>Gets the number of rows.</summary>
    public int Height { get; }

    /// <summary>Gets the bytes in one row without padding, which is four times the width. It is the smallest stride.</summary>
    public int RowBytes => Width * 4;

    /// <summary>
    /// Gets the length of the shortest buffer that <see cref="Rasterizer.RenderInto"/> and
    /// <see cref="RasterBitmap.CopyPixelsTo"/> accept.
    /// </summary>
    /// <remarks>
    /// The last row needs no padding, so the length is <c>(Height - 1) * stride + RowBytes</c>. An array can hold slightly
    /// less than the longest span, as <see cref="Array.MaxLength"/> shows.
    /// </remarks>
    /// <param name="stride">Bytes between row starts, at least <see cref="RowBytes"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The stride is less than <see cref="RowBytes"/>, or so large that the rows do not fit in a span. A span holds at most
    /// <see cref="int.MaxValue"/> bytes.
    /// </exception>
    public int GetRequiredByteCount(int stride)
    {
        var count = RequiredBytes(stride);
        return count <= int.MaxValue
            ? (int)count
            : throw new ArgumentOutOfRangeException(nameof(stride), stride, "The rows do not fit in a span at this stride.");
    }

    internal static RasterSize Measure(Picture picture, double scale)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "Use a positive finite scale.");
        }

        var width = Pixels(picture.Size.Width);
        var height = Pixels(picture.Size.Height);
        if (!IsAllowed(width, height))
        {
            throw new ArgumentOutOfRangeException(nameof(picture), "The scaled page is empty or too large.");
        }

        return new((int)width, (int)height);

        // A positive dimension still rounds up to one pixel if the product underflows.
        double Pixels(double length) => length == 0 ? 0 : Math.Max(1, Math.Ceiling(length * scale));
    }

    internal static bool IsAllowed(double width, double height)
    {
        return width is > 0 and <= 65_536 && height is > 0 and <= 65_536 && width * height <= 64_000_000;
    }

    internal void Validate(Span<byte> destination, int stride)
    {
        if (destination.Length < RequiredBytes(stride))
        {
            throw new ArgumentException("The buffer is too short for all rows.", nameof(destination));
        }
    }

    private long RequiredBytes(int stride)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, RowBytes);
        return Height == 0 ? 0 : checked(((Height - 1L) * stride) + RowBytes);
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

internal readonly record struct ImageSize(int Width, int Height)
{
    internal int RowBytes => Width * 4;

    internal static ImageSize Measure(Picture picture, double scale)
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
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, RowBytes);
        if (destination.Length < checked(((Height - 1L) * stride) + RowBytes))
        {
            throw new ArgumentException("The buffer is too short for all rows.", nameof(destination));
        }
    }
}

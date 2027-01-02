// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices.WindowsRuntime;
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot;
using Axiotypic.Typography;
using Microsoft.UI.Xaml.Media.Imaging;

namespace StudyDesigner.WinUI;

/// <summary>A drawn chart, with four bytes for each pixel in the order that WinUI wants: blue, green, red and alpha.</summary>
/// <param name="Bytes">The pixels.</param>
/// <param name="Width">The number of pixels in a row.</param>
/// <param name="Height">The number of rows.</param>
/// <param name="Scale">The number of pixels for each unit of width.</param>
internal sealed record ChartPixels(byte[] Bytes, int Width, int Height, double Scale)
{
    /// <summary>The height of every chart.</summary>
    public const double ChartHeight = 250;

    private static readonly TextStyle s_text = LoadText();

    /// <summary>Draws a chart. Any thread can do it.</summary>
    public static ChartPixels Draw(ChartRequest request, CancellationToken cancellationToken)
    {
        var picture = request.Chart.Draw(new(request.Width, ChartHeight), request.Palette, s_text, cancellationToken);
        using var bitmap = Rasterizer.Render(picture, request.Scale, request.Palette.Background, cancellationToken);
        var bytes = new byte[4 * bitmap.Width * bitmap.Height];
        bitmap.CopyPixelsTo(bytes, 4 * bitmap.Width);
        for (var i = 0; i < bytes.Length; i += 4)
        {
            (bytes[i], bytes[i + 2]) = (bytes[i + 2], bytes[i]);
        }

        return new(bytes, bitmap.Width, bitmap.Height, request.Scale);
    }

    /// <summary>Copies the pixels to a bitmap. Only the UI thread can do it.</summary>
    public WriteableBitmap ToBitmap()
    {
        var bitmap = new WriteableBitmap(Width, Height);
        Bytes.CopyTo(bitmap.PixelBuffer);
        return bitmap;
    }

    // The font of the rest of the window. A computer without it gets the font that comes with Plot.
    private static TextStyle LoadText()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeui.ttf");
        if (!File.Exists(path))
        {
            return Figure.CreateDefaultTextStyle(12);
        }

        using var file = File.OpenRead(path);
        return new(FontFace.Load(file), 12);
    }
}

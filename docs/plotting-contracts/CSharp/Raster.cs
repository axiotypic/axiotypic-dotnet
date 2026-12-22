// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The bitmap increment adds these. They are here so that the pages compile, and C2 does not settle them.
namespace Axiotypic.Drawing.Raster;

public sealed class Bitmap : IDisposable
{
    private Bitmap() { }

    public void CopyPixelsTo(Span<byte> destination, int stride) => throw null!;

    public void Dispose() => throw null!;
}

public static class Rasterizer
{
    public static Bitmap Render(Picture picture, double scale) => throw null!;
}

public static class PngWriter
{
    public static void Write(Picture picture, Stream stream, double scale) => throw null!;
}

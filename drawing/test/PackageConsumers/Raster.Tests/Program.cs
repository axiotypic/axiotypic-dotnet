// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.IO;
using System.Text;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;

var page = new PictureBuilder(new SizeD(2, 1));
page.FillRectangle(new(0, 0, 1, 1), Colors.Red);
var picture = page.Build();
using var bitmap = Rasterizer.Render(picture);
ReadOnlySpan<byte> expected = [255, 0, 0, 255, 0, 0, 0, 0];
if (bitmap.Width != 2 || bitmap.Height != 1 || !bitmap.GetRowSpan(0).SequenceEqual(expected))
{
    throw new InvalidOperationException("Expected one red pixel and one transparent pixel.");
}

Span<byte> pixels = stackalloc byte[8];
Rasterizer.RenderInto(picture, pixels, stride: 8);
if (!pixels.SequenceEqual(expected))
{
    throw new InvalidOperationException("Wrong pixels in the caller's buffer.");
}

using var direct = new MemoryStream();
PngWriter.Write(picture, direct);
using var copy = new MemoryStream();
PngWriter.WriteBitmap(bitmap, copy);
ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
var png = direct.ToArray();
if (!png.AsSpan().StartsWith(signature) || !png.AsSpan().SequenceEqual(copy.ToArray()))
{
    throw new InvalidOperationException("Expected the same PNG from the picture and the bitmap.");
}

var mixedPage = new PictureBuilder(new SizeD(2, 1));
mixedPage.DrawPart(picture, "square");
using var svg = new MemoryStream();
MixedSvgWriter.Write(mixedPage.Build(), svg, ["square"], scale: 1);
if (!Encoding.UTF8.GetString(svg.ToArray()).Contains("data:image/png;base64,iVBORw0KGgo", StringComparison.Ordinal))
{
    throw new InvalidOperationException("Expected an embedded PNG.");
}

Console.WriteLine(Convert.ToHexString(pixels));

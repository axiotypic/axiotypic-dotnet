// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Drawing.FSharp.Tests.RasterTests

open System
open System.IO
open Axiotypic.Drawing
open Axiotypic.Drawing.Raster
open Xunit

[<Fact>]
let ``A picture renders into owned rows, caller storage and PNG streams`` () =
    let builder = PictureBuilder(SizeD(1., 1.))
    builder.FillRectangle(RectD(0., 0., 1., 1.), Colors.Navy)
    let picture = builder.Build()
    use bitmap = Rasterizer.Render(picture, scale = 2)
    Assert.Equal((2, 2), (bitmap.Width, bitmap.Height))
    Assert.Equal(128uy, bitmap.GetRowSpan(0)[2])
    let pixels = Array.zeroCreate<byte> 17
    bitmap.CopyPixelsTo(pixels.AsSpan(), 9)
    let direct = Array.zeroCreate<byte> 17
    Rasterizer.RenderInto(picture, direct.AsSpan(), 9, scale = 2)
    Assert.Equal<byte>(pixels, direct)
    use png = new MemoryStream()
    PngWriter.Write(picture, png, scale = 2)
    Assert.Equal(137uy, png.ToArray()[0])
    use copy = new MemoryStream()
    PngWriter.WriteBitmap(bitmap, copy)
    Assert.Equal(137uy, copy.ToArray()[0])

[<Fact>]
let ``A size query gives exactly enough storage`` () =
    let builder = PictureBuilder(SizeD(2.1, 1.2))
    builder.FillRectangle(RectD(0., 0., 2., 1.), Colors.Navy)
    let picture = builder.Build()
    let size = Rasterizer.GetPixelSize(picture, scale = 2)
    Assert.Equal((5, 3, 20), (size.Width, size.Height, size.RowBytes))
    Assert.Equal(66, size.GetRequiredByteCount 23)
    let pixels = Array.zeroCreate<byte>(size.GetRequiredByteCount size.RowBytes)
    Rasterizer.RenderInto(picture, pixels.AsSpan(), size.RowBytes, scale = 2)
    use bitmap = Rasterizer.Render(picture, scale = 2)
    Assert.Equal(size.RowBytes, bitmap.RowBytes)
    let rows = [| for y in 0 .. bitmap.Height - 1 -> bitmap.GetRowSpan(y).ToArray() |]
    Assert.Equal<byte>(Array.concat rows, pixels)

[<Fact>]
let ``A named part becomes an image between the vectors around it`` () =
    let dots = PictureBuilder(SizeD(20., 10.))
    dots.FillRectangle(RectD(2., 2., 4., 4.), Colors.Navy)
    let page = PictureBuilder(SizeD(20., 10.))
    page.FillRectangle(RectD(0., 0., 20., 10.), Colors.White)
    page.DrawPart(dots.Build(), "dots")
    page.DrawLine(PointD(0., 5.), PointD(20., 5.), Pen(Colors.Black, 1.))
    use svg = new MemoryStream()
    MixedSvgWriter.Write(page.Build(), svg, [ "dots" ], 2., SvgOptions(Title = "Dots"))
    svg.Position <- 0L
    let file = System.Xml.Linq.XElement.Load svg
    let names = [ for element in file.Elements() -> element.Name.LocalName ]
    Assert.Equal<string list>([ "title"; "path"; "image"; "path" ], names)

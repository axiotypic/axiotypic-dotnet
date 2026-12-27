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

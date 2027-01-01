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

// The example in the README.
let private encodePng (picture: Picture) scale =
    let encode scale =
        use output = new MemoryStream()
        PngWriter.Write(picture, output, scale)
        output.ToArray()

    try
        encode scale
    with :? RasterizationException as error when
        scale > 1.
        && (error.Reason = RasterizationFailureReason.TooMuchScanlineWork
            || error.Reason = RasterizationFailureReason.TooManySteps) ->
        encode 1.

[<Fact>]
let ``A failure is told apart by its reason`` () =
    let page = PictureBuilder(SizeD(16384., 16.))
    let symbol = PathBuilder()
    symbol.MoveTo(PointD(0., 0.))

    for i in 0..99_999 do
        symbol.LineTo(PointD(1., 1000. + float (i % 2)))

    // At scale 1 the page needs one band. At scale 2 it needs two, which is too much work.
    page.DrawSymbols(symbol.Build(), Array.zeroCreate<PointD> 6000, Colors.Black)
    let crowded = page.Build()

    let error = Assert.Throws<RasterizationException>(fun () -> PngWriter.Write(crowded, Stream.Null, 2.))

    Assert.Equal(RasterizationFailureReason.TooMuchScanlineWork, error.Reason)
    Assert.Equal(Nullable 1_000_000_000L, error.Limit)
    Assert.NotEmpty(encodePng crowded 2.)

[<Fact>]
let ``A reason that a lower scale cannot help is not tried again`` () =
    let inside = PictureBuilder(SizeD(4., 4.))
    inside.FillRectangle(RectD(0., 0., 1., 1.), Colors.Black)
    let mutable picture = inside.Build()

    for _ in 1..257 do
        let page = PictureBuilder(SizeD(4., 4.))
        page.DrawPicture(picture, Affine2D.Identity)
        picture <- page.Build()

    let error = Assert.Throws<RasterizationException>(fun () -> encodePng picture 2. |> ignore)

    Assert.Equal(RasterizationFailureReason.NestingTooDeep, error.Reason)

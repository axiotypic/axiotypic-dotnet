// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Drawing.FSharp.Tests.SvgTests

open System
open System.IO
open System.Xml.Linq
open Axiotypic.Drawing
open Xunit

let private svg name = XName.Get(name, "http://www.w3.org/2000/svg")

let private parse (stream: MemoryStream) =
    stream.Position <- 0L
    nonNull (XDocument.Load(stream).Root)

let private text name (root: XElement) = (nonNull (root.Element(svg name))).Value

let private attribute (name: string) (element: XElement) = element.Attribute name |> Option.ofObj |> Option.map _.Value

[<Fact>]
let ``The README page is written as SVG`` () =
    let bars = [| RectD(10., 40., 20., 50.); RectD(30., 20., 20., 70.); RectD(50., 60., 20., 30.) |]
    let ends = [| PointD(20., 40.); PointD(40., 20.); PointD(60., 60.) |]

    let disc = PathBuilder()
    disc.AddEllipse(PointD(0., 0.), 3., 3.)
    let outline = Pen(Colors.Black, 1., Join = LineJoin.Round)

    let builder = PictureBuilder(SizeD(80., 100.))
    builder.FillRectangles(bars, Colors.SteelBlue)
    builder.DrawSymbols(disc.Build(), ends, Colors.White, outline)
    builder.DrawLine(PointD(5., 90.), PointD(75., 90.), Pen(Colors.Black, 2.))
    let chart = builder.Build()

    let page = PictureBuilder(SizeD(260., 200.))
    page.DrawPicture(chart, Affine2D.Identity)
    page.DrawPicture(
        chart,
        Affine2D.CreateScale(2.).Then(Affine2D.CreateTranslation(100., 0.)),
        RectD(0., 0., 50., 100.)
    )

    let options =
        SvgOptions(
            Title = "Three bars",
            Description = "The second bar is the tallest. The first two are shown again at twice the size."
        )

    use file = new MemoryStream()
    SvgWriter.Write(page.Build(), file, options)
    let root = parse file

    Assert.Equal("Three bars", root |> text "title")
    Assert.Equal(options.Description, root |> text "desc")
    Assert.Equal(Some "0 0 260 200", root |> attribute "viewBox")

    // The chart is defined once and placed twice.
    let copies = root.Elements(svg "use") |> Seq.toList
    Assert.Equal(2, copies.Length)
    Assert.Equal(None, copies[0] |> attribute "transform")
    Assert.Equal(Some "matrix(2 0 0 2 100 0)", copies[1] |> attribute "transform")
    Assert.Equal(Some "url(#clip1)", copies[1] |> attribute "clip-path")

[<Fact>]
let ``A title is optional`` () =
    use stream = new MemoryStream()
    SvgWriter.Write(PictureBuilder(SizeD(10., 20.)).Build(), stream)
    let root = parse stream

    Assert.Empty(root.Elements())
    Assert.Equal(Some "20", root |> attribute "height")

[<Fact>]
let ``A prefix starts the names in the file`` () =
    let disc = PathBuilder()
    disc.AddEllipse(PointD(0., 0.), 1., 1.)
    let page = PictureBuilder(SizeD(10., 20.))
    page.DrawSymbols(disc.Build(), [| PointD(1., 1.) |], Colors.Red)
    use stream = new MemoryStream()
    SvgWriter.Write(page.Build(), stream, SvgOptions(IdPrefix = "bars-"))
    let ids = (parse stream).Descendants() |> Seq.choose (attribute "id") |> Seq.toList

    Assert.Equal<string list>([ "bars-symbol1" ], ids)
    Assert.Throws<ArgumentException>("value", fun () -> SvgOptions(IdPrefix = "a b") |> ignore) |> ignore

[<Fact>]
let ``A control character in the title is rejected`` () =
    Assert.Throws<ArgumentException>("value", fun () -> SvgOptions(Title = "a\u0001b") |> ignore) |> ignore

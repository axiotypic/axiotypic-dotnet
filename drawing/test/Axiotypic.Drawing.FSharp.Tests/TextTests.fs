// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Drawing.FSharp.Tests.TextTests

open System
open System.IO
open System.Xml.Linq
open Axiotypic.Drawing
open Axiotypic.Drawing.Text
open Axiotypic.Typography
open Axiotypic.Typography.Fonts
open Xunit

let private svg name = XName.Get(name, "http://www.w3.org/2000/svg")

let private write (picture: Picture) =
    use stream = new MemoryStream()
    SvgWriter.Write(picture, stream)
    stream.Position <- 0L
    nonNull (XDocument.Load(stream).Root)

/// The label in docs/drawing.md.
let private label (style: TextStyle) (name: string) (value: string) =
    let left = TextLayout.SingleLine(name, style)
    let right = TextLayout.SingleLine(value, style)
    let valueX = 288. - right.Advance

    if 12. + left.Advance + 8. > valueX then invalidArg "name" "Label needs more space."

    let page = PictureBuilder(SizeD(300., 44.))
    page.FillRectangle(RectD(0., 0., 300., 44.), Colors.White)
    page.DrawText(left, PointD(12., 26.), Colors.Black)
    page.DrawText(right, PointD(valueX, 26.), Colors.Black)
    page.DrawLine(PointD(12., 36.), PointD(288., 36.), Pen(Colors.Gray, 1.))
    page.Build()

[<Fact>]
let ``The report label is written as outlines`` () =
    let picture = label (TextStyle(DejaVuSans.Regular, size = 16.)) "Température" "−12.5 °C"
    let root = write picture

    // The first name has 9 different letters. The value has 7 different characters with ink.
    let shapes = (nonNull (root.Element(svg "defs"))).Elements(svg "path") |> Seq.length
    Assert.Equal(16, shapes)
    Assert.Equal(18, root.Descendants(svg "use") |> Seq.length)
    Assert.Empty(root.Descendants(svg "text"))

    // The original text is on each label and in the description of the file.
    let titles = root.Descendants(svg "title") |> Seq.map _.Value
    Assert.Equal<string>([ "Température"; "−12.5 °C" ], titles)
    Assert.Equal("Température\n−12.5 °C", (nonNull (root.Element(svg "desc"))).Value)

[<Fact>]
let ``The ink of a line becomes a rectangle`` () =
    // The box of A in DejaVu Sans runs from 16 to 1384 across and from 0 to 1493 up, with 2048 units per em.
    let line = TextLayout.SingleLine("A", TextStyle(DejaVuSans.Regular, size = 2048.))

    match Option.ofNullable line.InkBounds with
    | Some bounds -> Assert.Equal(RectD(116., 507., 1368., 1493.), bounds.ToRectD(PointD(100., 2000.)))
    | None -> failwith "The line has no ink."

[<Fact>]
let ``A line of spaces draws nothing`` () =
    let builder = PictureBuilder(SizeD(300., 44.))
    builder.DrawText(
        TextLayout.SingleLine("  ", TextStyle(DejaVuSans.Regular, size = 16.)),
        PointD(12., 26.),
        Colors.Black
    )

    Assert.Equal(Nullable(), builder.Build().InkBounds)

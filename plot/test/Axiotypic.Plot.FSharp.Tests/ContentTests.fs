// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.ContentTests

open System
open System.IO
open Axiotypic.Content
open Axiotypic.Plot.FSharp
open Xunit

let private panel = Plots.points [| 1; 2; 3 |] [| 2; 4; 3 |]
let private figure = panel |> Figure.single |> Figure.withTitle "Counts"
let private summary = "X from 0.9 to 3.1. Y from 1.9 to 4.1. layer-1 (Points), 3 rows."

[<Fact>]
let ``A page takes a figure, a panel and a layout`` () =
    use output = new StringWriter(NewLine = "\n")

    do
        use page = new TextContentWriter(output)
        page.Write figure
        page.Write panel
        page.Write(figure.Layout())

    Assert.Equal($"Counts\n{summary}\n\n{summary}\n\nCounts\n{summary}\n", output.ToString())

[<Fact>]
let ``A figure is an image in HTML`` () =
    let html = HtmlContentWriter.Render figure
    Assert.Contains($"<img alt=\"{summary}\" src=\"data:image/svg+xml;base64,", html, StringComparison.Ordinal)
    Assert.Contains("<figcaption>Counts</figcaption>", html, StringComparison.Ordinal)

[<Fact>]
let ``The text of a figure needs no writer`` () =
    Assert.Equal($"Counts\n{summary}\n", string figure)
    let invalid = Mark.pointsColumns (Column.ofArray [| 0 |]) (Column.ofArray [| "low" |]) |> Panel.single

    match Figure.single invalid |> Figure.tryPrepare with
    | Ok _ -> Assert.Fail "Text has no place on a numeric axis."
    | Error problems -> Assert.Equal($"{(Seq.exactlyOne problems).Message}\n", string invalid)

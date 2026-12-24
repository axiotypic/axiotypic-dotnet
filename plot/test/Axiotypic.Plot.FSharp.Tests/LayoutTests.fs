// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.LayoutTests

open System.IO
open Axiotypic
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Typography
open Axiotypic.Typography.Fonts
open Xunit

// A position is a few hundred units and takes a handful of roundings, each off by less than 1e-13.
let private tolerance = 1e-11

let private style = TextStyle(DejaVuSans.Regular, 12.)

let private write (layout: PlotLayout) =
    use stream = new MemoryStream()
    SvgWriter.Write(layout.Picture, stream)
    stream.ToArray()

let private prepared =
    Plot.points [| 0; 1; 10 |] [| 10.; -7.; 22. |]
    |> Panel.withX (Axis.linearBetween (Range<int>(0, 10)) |> Axis.withTitle "Dose")
    |> Figure.single
    |> Figure.withTitle "Response by dose"
    |> Figure.prepare

[<Fact>]
let ``The point at one is a tenth of the way across`` () =
    match prepared |> Figure.tryLayout (SizeD(640., 480.)) style with
    | Error diagnostics -> Assert.Fail diagnostics[0].Message
    | Ok layout ->
        let panel = Seq.exactlyOne layout.Panels

        match panel.X with
        | Null -> Assert.Fail "The axis has limits, so it needs a scale."
        | NonNull x ->
            Assert.Equal(panel.PlotArea.Width / 10., x.ToPosition 1 - panel.PlotArea.X, tolerance)
            Assert.Equal(x.ToPosition 1, x.ToPosition 1m)

        Assert.Empty layout.Diagnostics

[<Fact>]
let ``A figure from F# gives the same bytes as the same figure through the C# types`` () =
    let figure =
        Figure
            .Single(
                Plot.Points([| 0; 1; 10 |], [| 10.; -7.; 22. |]).WithX(Axis.Linear(Range<int>(0, 10)).WithTitle "Dose")
            )
            .WithTitle
            "Response by dose"

    let expected = figure.Prepare().Layout(SizeD(640., 480.), style)

    match prepared |> Figure.tryLayout (SizeD(640., 480.)) style with
    | Ok layout -> Assert.Equal<byte[]>(write expected, write layout)
    | Error diagnostics -> Assert.Fail diagnostics[0].Message

[<Fact>]
let ``Every problem with a small page comes back as a value`` () =
    match prepared |> Figure.tryLayout (SizeD(20., 20.)) style with
    | Ok _ -> Assert.Fail "The page has no room."
    | Error diagnostics ->
        Assert.All(diagnostics, (fun diagnostic -> Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, diagnostic.Code)))

        // The title of the figure, the title of the x axis and both axes.
        Assert.Equal<string list>([ ""; "x"; "x"; "y" ], [ for diagnostic in diagnostics -> string diagnostic.Channel ])

[<Fact>]
let ``A reversed axis and a position give back the exact integer`` () =
    let large = 9007199254740993L

    let prepared =
        Plot.points [| large - 1L; large |] [| 0; 1 |]
        |> Panel.withX (Axis.linear |> Axis.reversed)
        |> Figure.single
        |> Figure.prepare

    match prepared |> Figure.tryLayout (SizeD(640., 480.)) style with
    | Error diagnostics -> Assert.Fail diagnostics[0].Message
    | Ok layout ->
        let panel = Seq.exactlyOne layout.Panels

        match panel.X with
        | Null -> Assert.Fail "The axis has limits, so it needs a scale."
        | NonNull x ->
            Assert.Equal(panel.PlotArea.X, x.ToPosition large, tolerance)
            Assert.Equal(large, x.ToValue<int64> panel.PlotArea.X)

[<Fact>]
let ``A loss of precision comes with the layout`` () =
    let prepared = Plot.points [| 0.; 1.; 1e20 |] [| 0; 1; 2 |] |> Figure.single |> Figure.prepare

    match prepared |> Figure.tryLayout (SizeD(640., 480.)) style with
    | Error diagnostics -> Assert.Fail diagnostics[0].Message
    | Ok layout ->
        let loss = Assert.Single layout.Diagnostics
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, loss.Code)
        Assert.Equal(Some 1, Option.ofNullable loss.Row)

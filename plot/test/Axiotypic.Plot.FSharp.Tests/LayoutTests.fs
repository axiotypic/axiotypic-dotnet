// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.LayoutTests

open System.Globalization
open System.IO
open Axiotypic
open Axiotypic.Drawing
open Axiotypic.Drawing.Text
open Axiotypic.Numerics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg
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

let private svg (write: Stream -> unit) =
    use stream = new MemoryStream()
    write stream
    stream.ToArray()

[<Fact>]
let ``The short call from F# writes the file of the layout`` () =
    // The namespaces above are all open, so this also checks that no name in them hides another.
    let panel = Plot.points [| 0; 1; 10 |] [| 10.; -7.; 22. |]
    let expected = (panel |> Figure.single |> Figure.prepare).Layout(SizeD(640., 480.), style) |> write

    Assert.Equal<byte[]>(expected, svg (fun stream -> PlotSvg.Write(panel, stream)))
    Assert.Equal<byte[]>(expected, svg (fun stream -> PlotSvg.Write(Figure.single panel, stream)))
    Assert.Equal<byte[]>(expected, svg (fun stream -> PlotSvg.Write(panel, stream, SizeD(640., 480.), style)))
    Assert.Equal<byte[]>(
        expected,
        svg (fun stream -> PlotSvg.Write(Figure.single panel, stream, SizeD(640., 480.), style))
    )

[<Fact>]
let ``A culture gives the same figure from either language`` () =
    let culture = CultureInfo.InvariantCulture.Clone() :?> CultureInfo
    culture.NumberFormat.NumberDecimalSeparator <- ","
    let figure = Plot.points [| 0.; 1. |] [| 0; 5 |] |> Figure.single

    let french = figure |> Figure.withCulture culture

    Assert.Equal(figure.WithCulture culture, french)
    Assert.NotEqual(figure, french)

    Assert.NotEqual<byte[]>(
        svg (fun stream -> PlotSvg.Write(figure, stream)),
        svg (fun stream -> PlotSvg.Write(french, stream))
    )

[<Fact>]
let ``A label in a declined script is an error, or a note if the style replaces it`` () =
    let prepared =
        Plot.points [| 0; 1 |] [| 0; 5 |]
        |> Panel.withX (Axis.linear |> Axis.withTitle "Dose \u05D0\u05D1")
        |> Figure.single
        |> Figure.prepare

    let check (diagnostic: PlotDiagnostic) =
        Assert.Equal(PlotDiagnosticCode.UnsupportedLabel, diagnostic.Code)
        Assert.Equal("Dose \u05D0\u05D1", diagnostic.Label)

        match diagnostic.Text with
        | Null -> Assert.Fail "Typography says why."
        | NonNull text ->
            Assert.Equal(TextDiagnosticCode.UnsupportedScript, text.Code)
            Assert.Equal((5, 2), (text.Start, text.Length))

    match prepared |> Figure.tryLayout (SizeD(640., 480.)) style with
    | Ok _ -> Assert.Fail "Typography does not set Hebrew."
    | Error diagnostics -> diagnostics |> Seq.exactlyOne |> check

    let replacing = TextStyle(DejaVuSans.Regular, 12., UnsupportedText = UnsupportedText.Replace)

    match prepared |> Figure.tryLayout (SizeD(640., 480.)) replacing with
    | Ok layout -> layout.Diagnostics |> Seq.exactlyOne |> check
    | Error diagnostics -> Assert.Fail diagnostics[0].Message

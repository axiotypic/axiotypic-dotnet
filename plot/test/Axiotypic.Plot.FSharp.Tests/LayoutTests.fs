// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.LayoutTests

open System
open System.IO
open Axiotypic
open Axiotypic.Drawing
open Axiotypic.Drawing.Raster
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Raster
open Axiotypic.Typography
open Axiotypic.Typography.Fonts
open Xunit

// A position is a few hundred units and takes a handful of roundings, each off by less than 1e-13.
let private tolerance = 1e-11

let private style = TextStyle(DejaVuSans.Regular, 12.)

let private write (layout: PlotLayout) =
    use stream = new MemoryStream()
    layout.WriteSvg(stream)
    stream.ToArray()

let private prepared =
    Plots.points [| 0; 1; 10 |] [| 10.; -7.; 22. |]
    |> Panel.withX (Axis.linearBetween (Range<int>(0, 10)) |> Axis.withTitle "Dose")
    |> Figure.single
    |> Figure.withTitle "Response by dose"
    |> Figure.prepare

[<Fact>]
let ``The default style draws mathematical letters at any size`` () =
    let formula =
        Plots.points [| 0; 1 |] [| 0; 1 |]
        |> Panel.withX (Axis.linear |> Axis.withTitle "𝑥 ∼ 𝒩(μ, σ²)")
        |> Figure.single
        |> Figure.prepare

    match formula |> Figure.tryLayout (SizeD(320., 240.)) (Figure.DefaultTextStyle 9.) with
    | Ok layout -> Assert.Empty layout.Diagnostics
    | Error diagnostics -> Assert.Fail diagnostics[0].Message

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
let ``A scale tells its limits apart from values at the same position`` () =
    let last = 9_007_199_254_740_992L

    let check axis reversed =
        let layout =
            Plots.points [| 0L; last; last + 1L |] [| 0; 1; 2 |] |> Panel.withX axis |> Figure.single |> _.Layout()

        match (Seq.exactlyOne layout.Panels).X with
        | Null -> Assert.Fail "The axis has limits, so it needs a scale."
        | NonNull x ->
            Assert.Equal(x.ToPosition last, x.ToPosition(last + 1L))
            Assert.True(x.Contains last)
            Assert.False(x.Contains(last + 1L))
            Assert.Equal(reversed, x.IsReversed)

            match x.Kind with
            | AxisKind.Linear -> ()
            | kind -> Assert.Fail $"The axis is {kind}."

    let axis = Axis.linearBetween (Range<int64>(0L, last))
    check axis false
    check (Axis.reverse axis) true

[<Fact>]
let ``A UTC scale takes each type of instant`` () =
    let start = DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero)
    let finish = start.AddDays 1.

    let layout =
        Plots.points [| start; finish |] [| 1; 2 |]
        |> Panel.withX (Axis.utcBetween start finish)
        |> Figure.single
        |> _.Layout()

    match (Seq.exactlyOne layout.Panels).X with
    | Null -> Assert.Fail "The axis has limits, so it needs a scale."
    | NonNull x ->
        Assert.Equal(AxisKind.Utc, x.Kind)
        Assert.True(x.Contains finish)
        Assert.True(x.Contains finish.UtcDateTime)
        Assert.True(x.Contains(DateTime64 finish))
        Assert.False(x.Contains(finish.AddTicks 1L))
        Assert.False(x.Contains(finish.UtcDateTime.AddTicks 1L))

[<Fact>]
let ``An error about a position reports the argument of the caller`` () =
    let layout =
        Plots.points [| 0.; 100. |] [| 0.; 100. |]
        |> Panel.withX Axis.squareRoot
        |> Figure.single
        |> Figure.prepare
        |> fun prepared -> prepared.Layout(SizeD(640., 480.), style)

    match (Seq.exactlyOne layout.Panels).X with
    | Null -> Assert.Fail "The axis has limits, so it needs a scale."
    | NonNull x ->
        let error = Assert.Throws<ArgumentOutOfRangeException>("value", (fun () -> x.ToPosition -4. |> ignore))

        Assert.Equal<obj>(box -4., error.ActualValue)

[<Fact>]
let ``Layout and TryLayout use the same cancellation token`` () =
    let size = SizeD(320., 240.)
    let culture = Globalization.CultureInfo.InvariantCulture
    use source = new Threading.CancellationTokenSource()
    let expected = prepared.Layout(size, style, culture)
    let layout = prepared.Layout(size, style, culture, source.Token)
    Assert.Equal<byte[]>(write expected, write layout)

    let render (page: PlotLayout) token =
        let pixels = Array.zeroCreate<byte>(320 * 240 * 4)
        Rasterizer.RenderInto(page.Picture, pixels.AsSpan(), 320 * 4, cancellationToken = token)
        pixels

    Assert.Equal<byte[]>(render expected Threading.CancellationToken.None, render layout source.Token)
    let success, result, diagnostics = prepared.TryLayout(size, style, culture, source.Token)
    Assert.True success
    Assert.Empty diagnostics

    match result with
    | Null -> Assert.Fail "A successful layout returns a picture."
    | NonNull value -> Assert.Equal<byte[]>(write expected, write value)

    source.Cancel()

    let error =
        Assert.Throws<OperationCanceledException>(fun () ->
            prepared.TryLayout(size, style, culture, source.Token) |> ignore)

    Assert.Equal(source.Token, error.CancellationToken)

[<Fact>]
let ``Preparation with a token gives the same figure and raises with that token`` () =
    let figure = Plots.points [| 0; 1; 10 |] [| 10.; -7.; 22. |] |> Figure.single
    use source = new Threading.CancellationTokenSource()
    let expected = figure |> Figure.prepare
    let size = SizeD(320., 240.)
    let draw (prepared: PreparedFigure) = prepared.Layout(size, style) |> write
    Assert.Equal<byte[]>(draw expected, figure |> Figure.prepareWith source.Token |> draw)

    match figure |> Figure.tryPrepareWith source.Token with
    | Ok result -> Assert.Equal<byte[]>(draw expected, draw result)
    | Error diagnostics -> Assert.Fail diagnostics[0].Message

    let invalid = Plots.points [| 0 |] [| infinity |] |> Figure.single

    match invalid |> Figure.tryPrepare, invalid |> Figure.tryPrepareWith source.Token with
    | Error problems, Error others ->
        Assert.Equal<string seq>(problems |> Seq.map _.Message, others |> Seq.map _.Message)
    | _ -> Assert.Fail "An infinite value is a problem."

    source.Cancel()

    let throwing =
        Assert.Throws<OperationCanceledException>(fun () -> invalid |> Figure.prepareWith source.Token |> ignore)

    Assert.Equal(source.Token, throwing.CancellationToken)

    let trying =
        Assert.Throws<OperationCanceledException>(fun () -> invalid |> Figure.tryPrepareWith source.Token |> ignore)

    Assert.Equal(source.Token, trying.CancellationToken)

[<Fact>]
let ``A figure from F# gives the same bytes as the same figure through the C# types`` () =
    let figure =
        Figure
            .Single(
                Plots.Points([| 0; 1; 10 |], [| 10.; -7.; 22. |]).WithX(Axis.Linear(Range<int>(0, 10)).WithTitle "Dose")
            )
            .WithTitle
            "Response by dose"

    let expected = figure.Layout(SizeD(640., 480.), style)

    match prepared |> Figure.tryLayout (SizeD(640., 480.)) style with
    | Ok layout -> Assert.Equal<byte[]>(write expected, write layout)
    | Error diagnostics -> Assert.Fail diagnostics[0].Message

[<Fact>]
let ``The README page gives each figure its own names`` () =
    let dose = Plots.points [| 0; 1; 10 |] [| 10.; -7.; 22. |] |> Figure.single |> Figure.withTitle "Dose"

    let weight = Plots.line [| 1; 2; 3 |] [| 61.; 64.; 70. |] |> Figure.single |> Figure.withTitle "Weight"

    use page = new MemoryStream()
    page.Write("<!DOCTYPE html><meta charset=utf-8><title>Report</title>"B)
    dose.WriteSvg(page, idPrefix = "dose-")
    weight.Layout().WriteSvg(page, idPrefix = "weight-")
    let html = Text.Encoding.UTF8.GetString(page.ToArray())

    Assert.Contains("id=\"dose-symbol1\"", html, StringComparison.Ordinal)
    Assert.Contains("id=\"weight-symbol1\"", html, StringComparison.Ordinal)
    Assert.DoesNotContain("id=\"symbol", html, StringComparison.Ordinal)

[<Fact>]
let ``A list of keys turns layers into images on a figure and on its layout`` () =
    let figure = Gallery.clouds 50 |> Figure.single |> Figure.withTitle "Response by dose"
    let layout = figure.Layout()

    let save (write: Stream -> unit) =
        use stream = new MemoryStream()
        write stream
        Text.Encoding.UTF8.GetString(stream.ToArray())

    let images (file: string) = file.Split("<image ").Length - 1
    let both = [ "morning"; "evening" ]
    let direct = save (fun stream -> figure.WriteSvg(stream, both, 2.))

    Assert.Equal(2, images direct)
    Assert.Equal(direct, save (fun stream -> layout.WriteSvg(stream, both, scale = 2.)))
    Assert.Equal(1, images (save (fun stream -> layout.WriteSvg(stream, [| "evening" |], scale = 2.))))

    // A pair of keys chooses a layer in one panel.
    Assert.Equal(
        1,
        images (save (fun stream -> layout.WriteSvg(stream, [ struct ("panel-1", "evening") ], scale = 2.)))
    )
    Assert.Equal(
        1,
        images (save (fun stream -> figure.WriteSvg(stream, [ struct ("panel-1", "evening") ], scale = 2.)))
    )

    // The methods that write only vectors keep their meaning beside the new ones.
    Assert.Equal(save (fun stream -> figure.WriteSvg(stream)), save (fun stream -> figure.WriteSvg(stream, [], 2.)))

    Assert.Equal(
        save (fun stream -> layout.WriteSvg(stream, "a-")),
        save (fun stream -> layout.WriteSvg(stream, [], 2., idPrefix = "a-"))
    )

[<Fact>]
let ``A figure and its layout share the same raster scale`` () =
    let figure = Plots.line [| 0; 1 |] [| 1; 3 |] |> Figure.single
    let token = TestContext.Current.CancellationToken
    let layout = figure.Layout(token)
    Assert.Equal<byte[]>(write (figure.Layout()), write layout)
    use preview = figure.ToBitmap(scale = 0.25, cancellationToken = token)
    use bitmap = layout.ToBitmap(scale = 0.25, cancellationToken = token)
    Assert.Equal(160, preview.Width)
    Assert.Equal(120, preview.Height)
    Assert.Equal(preview.Width, bitmap.Width)
    Assert.Equal(preview.Height, bitmap.Height)
    use direct = new MemoryStream()
    use reused = new MemoryStream()
    figure.WritePng(direct, scale = 0.25, cancellationToken = token)
    layout.WritePng(reused, scale = 0.25, cancellationToken = token)
    Assert.Equal<byte[]>(direct.ToArray(), reused.ToArray())

[<Fact>]
let ``Every problem with a small page comes back as a value`` () =
    match prepared |> Figure.tryLayout (SizeD(20., 20.)) style with
    | Ok _ -> Assert.Fail "The page has no room."
    | Error diagnostics ->
        Assert.All(diagnostics, (fun diagnostic -> Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, diagnostic.Code)))

        // The title of the figure, the title of the x axis and both axes.
        Assert.Equal<string list>([ ""; "x"; "x"; "y" ], [ for diagnostic in diagnostics -> string diagnostic.Channel ])

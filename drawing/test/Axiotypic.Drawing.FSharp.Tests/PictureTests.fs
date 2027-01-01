// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Drawing.FSharp.Tests.PictureTests

open System
open System.Collections.Immutable
open System.Runtime.InteropServices
open Axiotypic.Drawing
open Xunit

[<Fact>]
let ``A color is four bytes in order`` () =
    let colors = [| Rgba32(1uy, 2uy, 3uy, 4uy); Rgba32(5uy, 6uy, 7uy, 8uy) |]

    Assert.Equal<byte>([| 1uy .. 8uy |], MemoryMarshal.AsBytes(Span colors).ToArray())

[<Fact>]
let ``Opaque and hexadecimal colors need no conversion`` () =
    Assert.Equal(Colors.SteelBlue, Rgba32.FromRgb(70uy, 130uy, 180uy))

    let faded = Rgba32.ParseHex "#8b5cf680"
    Assert.Equal(Rgba32(139uy, 92uy, 246uy, 128uy), faded)
    Assert.Equal("#8B5CF680", faded.ToHexString())
    Assert.Equal("#4682B4", Colors.SteelBlue.ToHexString())

    match Rgba32.TryParseHex "#8B5CF6" with
    | true, color -> Assert.Equal(Rgba32.FromRgb(139uy, 92uy, 246uy), color)
    | false, _ -> Assert.Fail "Six digits give an opaque color."

    Assert.Equal((false, Colors.Transparent), Rgba32.TryParseHex "#F80")
    Assert.Throws<FormatException>(fun () -> Rgba32.ParseHex "#F80" |> ignore) |> ignore

    let colors = [ "#FF0000"; "#00000000" ] |> List.map Rgba32.ParseHex
    Assert.Equal<Rgba32 list>([ Colors.Red; Colors.Transparent ], colors)
    Assert.Equal(Colors.Red, Rgba32.ParseHex("fill: #FF0000".AsSpan 6))
    Assert.Equal((true, Colors.Red), Rgba32.TryParseHex("fill: #FF0000".AsSpan 6))
    Assert.Equal((false, Colors.Transparent), Rgba32.TryParseHex null)

[<Fact>]
let ``A pen takes its options by name`` () =
    let pen =
        Pen(
            Colors.Navy,
            1.5,
            Join = LineJoin.Round,
            Cap = LineCap.Square,
            Dashes = ImmutableArray.Create(4., 2.),
            DashPhase = 1.
        )

    Assert.Equal(Rgba32(0uy, 0uy, 128uy, 255uy), pen.Color)
    Assert.Equal(LineJoin.Round, pen.Join)
    Assert.Equal(LineCap.Square, pen.Cap)
    Assert.Equal<float>([ 4.; 2. ], pen.Dashes)
    Assert.Equal(1., pen.DashPhase)

[<Fact>]
let ``A pen can be copied with one option changed`` () =
    let dashed = Pen(Colors.Navy, 2., Dashes = ImmutableArray.Create(4., 2.), MiterLimit = 10.)
    let shifted = Pen(dashed, DashPhase = 1.)
    let solid = Pen(source = dashed, Dashes = ImmutableArray.Empty)

    Assert.Equal((Colors.Navy, 2., 10., 1.), (shifted.Color, shifted.Width, shifted.MiterLimit, shifted.DashPhase))
    Assert.Equal<float>([ 4.; 2. ], shifted.Dashes)
    Assert.Empty solid.Dashes
    Assert.Equal(10., solid.MiterLimit)
    Assert.Equal(0., dashed.DashPhase)
    Assert.Equal<float>([ 4.; 2. ], dashed.Dashes)
    Assert.NotEqual(dashed, Pen dashed)

[<Fact>]
let ``The constructor of a pen can be used as a function`` () =
    // Without the type, F# would choose the constructor that copies a pen.
    let makePen: Rgba32 * float -> Pen = Pen
    let thin = makePen (Colors.Navy, 1.)
    Assert.Equal((Colors.Navy, 1.), (thin.Color, thin.Width))

    let pens = [ Colors.Red, 1.; Colors.Blue, 2. ] |> List.map Pen
    Assert.Equal<float list>([ 1.; 2. ], pens |> List.map _.Width)

[<Fact>]
let ``A picture stays the same after its builder changes`` () =
    let builder = PictureBuilder(SizeD(100., 100.))
    let empty = builder.Build()
    builder.DrawPolyline([| PointD(10., 10.); PointD(30., 10.) |], Pen(Colors.Black, 2.))
    let line = builder.Build()
    builder.FillRectangle(RectD(50., 50., 10., 10.), Colors.Red)

    Assert.Equal(None, Option.ofNullable empty.InkBounds)
    Assert.Equal(Some(RectD(9., 9., 22., 2.)), Option.ofNullable line.InkBounds)
    Assert.Equal(Some(RectD(9., 9., 51., 51.)), Option.ofNullable (builder.Build().InkBounds))

[<Fact>]
let ``An array can be written inside the call`` () =
    let disc = PathBuilder()
    disc.AddEllipse(PointD(0., 0.), 1., 1.)
    let builder = PictureBuilder(SizeD(100., 100.))
    builder.FillRectangles([| RectD(10., 10., 5., 5.); RectD(15., 10., 5., 8.) |], Colors.Red)
    builder.DrawSymbols(disc.Build(), [| PointD(30., 5.) |], Colors.Red)
    builder.DrawSymbols(disc.Build(), [| PointD(5., 30.) |], Colors.Red, Pen(Colors.Black, 2., Join = LineJoin.Round))

    Assert.Equal(Nullable(RectD(3., 4., 28., 28.)), builder.Build().InkBounds)

[<Fact>]
let ``A method that fills a path can be used as a function`` () =
    let square = PathBuilder()
    square.AddRectangle(RectD(1., 1., 2., 2.))
    let builder = PictureBuilder(SizeD(100., 100.))

    // Another overload of the method would stop this from compiling.
    let fill = builder.FillPath
    fill (square.Build(), Colors.Red)

    Assert.Equal(Nullable(RectD(1., 1., 2., 2.)), builder.Build().InkBounds)

/// Lists the item numbers of a picture.
type NumberSink() =
    inherit PictureSink()
    member val Items = ResizeArray<int>()
    override this.FillNumberedPath(_, items, _) = this.Items.AddRange(items.ToArray())
    override this.DrawNumberedSymbols(_, _, items, _, _) = this.Items.AddRange(items.ToArray())

    override this.BeginNumberedPicture(_, _, _, item) =
        this.Items.Add item
        true

    override _.FillPath(_, _) = ()
    override _.DrawPath(_, _) = ()
    override _.DrawSymbols(_, _, _, _) = ()
    override _.BeginPicture(_, _, _) = true
    override _.EndPicture() = ()

[<Fact>]
let ``A sink receives the item numbers`` () =
    let square = PathBuilder()
    square.AddRectangle(RectD(0., 0., 1., 1.))
    let shape = square.Build()
    let rows = [| 4; 7 |]
    let builder = PictureBuilder(SizeD(100., 100.))
    builder.FillNumberedPath(shape, [| 1 |], Colors.Red)
    builder.DrawNumberedSymbols(shape, [| PointD(1., 1.); PointD(2., 2.) |], rows, Colors.Red)
    builder.DrawNumberedSymbols(shape, [| PointD(3., 3.) |], [| 9 |], Colors.Red, Pen(Colors.Black, 1.))
    let picture = builder.Build()
    let page = PictureBuilder(SizeD(100., 100.))
    page.DrawNumberedPicture(picture, Affine2D.Identity, RectD(0., 0., 50., 50.), 2)

    let sink = NumberSink()
    page.Build().Replay sink

    Assert.Equal<int>([ 2; 1; 4; 7; 9 ], sink.Items)

[<Fact>]
let ``A span can be passed too`` () =
    let points = [| PointD(0., 0.); PointD(10., 10.); PointD(30., 10.) |]
    let builder = PictureBuilder(SizeD(100., 100.))
    builder.DrawPolyline(ReadOnlySpan(points, 1, 2), Pen(Colors.Black, 2.))

    Assert.Equal(Nullable(RectD(9., 9., 22., 2.)), builder.Build().InkBounds)

[<Fact>]
let ``Simple shapes need no path`` () =
    let thin = Pen(Colors.Black, 2., Join = LineJoin.Round)
    let ink draw =
        let builder = PictureBuilder(SizeD(100., 100.))
        draw builder
        Option.ofNullable (builder.Build().InkBounds)

    let box = RectD(10., 20., 30., 40.)
    let center = PointD(50., 50.)
    let around = Some(RectD(9., 19., 32., 42.))
    Assert.Equal(around, ink (fun page -> page.DrawRectangle(box, thin)))
    Assert.Equal(around, ink (fun page -> page.DrawEllipse(box, thin)))
    Assert.Equal(Some box, ink (fun page -> page.FillEllipse(box, Colors.Red)))
    Assert.Equal(Some(RectD(39., 39., 22., 22.)), ink (fun page -> page.DrawCircle(center, 10., thin)))
    Assert.Equal(Some(RectD(40., 40., 20., 20.)), ink (fun page -> page.FillCircle(center, 10., Colors.Red)))

    let plate = PathBuilder FillRule.EvenOdd
    plate.AddRectangle(RectD(0., 0., 20., 20.))
    plate.AddCircle(PointD(10., 10.), 5.)
    let path = plate.Build()
    Assert.Equal(Nullable(RectD(0., 0., 20., 20.)), path.Bounds)
    Assert.Equal(PointD(0., 0.), path.Points[0])
    Assert.Equal(PointD(15., 10.), path.Points[4])

[<Fact>]
let ``A transform with no inverse is rejected`` () =
    let builder = PictureBuilder(SizeD(100., 100.))
    let child = builder.Build()

    Assert.Throws<ArgumentException>("transform", fun () -> builder.DrawPicture(child, Unchecked.defaultof<Affine2D>))
    |> ignore

[<Fact>]
let ``The README chart has the stated bounds`` () =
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

    Assert.Equal(Nullable(RectD(4., 16.5, 72., 74.5)), chart.InkBounds)
    Assert.Equal(Nullable(RectD(4., 16.5, 196., 165.5)), page.Build().InkBounds)

[<Fact>]
let ``The design page chart is placed twice`` () =
    let tops = [| 3.; -1.; 2. |] |> Array.map (fun height -> 60. - 15. * height)

    let bars =
        tops
        |> Array.mapi (fun i top -> RectD.FromCorners(PointD(30. * float i, 60.), PointD(30. * float (i + 1), top)))

    let ends = tops |> Array.mapi (fun i top -> PointD(30. * float i + 15., top))

    let disc = PathBuilder()
    disc.AddEllipse(PointD(0., 0.), 4., 4.)

    let builder = PictureBuilder(SizeD(90., 90.))
    builder.FillRectangles(bars, Colors.SteelBlue)
    builder.DrawSymbols(disc.Build(), ends, Colors.White, Pen(Colors.Black, 1.))
    let chart = builder.Build()

    let page = PictureBuilder(SizeD(200., 100.))
    page.DrawPicture(chart, Affine2D.CreateTranslation(5., 5.))
    page.DrawPicture(chart, Affine2D.CreateRotationDegrees(90.).Then(Affine2D.CreateTranslation(195., 5.)))

    Assert.Equal(Nullable(RectD(0., 9., 90., 72.)), chart.InkBounds)
    Assert.Equal(Nullable(RectD(5., 5., 181., 90.)), page.Build().InkBounds)

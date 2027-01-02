// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Drawing.FSharp.Tests.GeometryTests

open System
open Axiotypic.Drawing
open Xunit

[<Fact>]
let ``Points and vectors support operators`` () =
    let start = PointD(1., 2.)
    let move = PointD(4., 6.) - start

    Assert.Equal(VectorD(3., 4.), move)
    Assert.Equal(PointD(4., 6.), start + move)
    Assert.Equal(VectorD(-6., -8.), -2. * move)

[<Fact>]
let ``Transforms apply in reading order`` () =
    let shift = Affine2D.CreateTranslation(10., 0.)
    let scale = Affine2D.CreateScale 2.
    let point = PointD(1., 1.)

    Assert.Equal(PointD(22., 2.), shift.Then(scale).Transform point)
    Assert.Equal(PointD(12., 2.), scale.Then(shift).Transform point)
    Assert.Equal(VectorD(1., 1.), shift.Transform(VectorD(1., 1.)))

[<Fact>]
let ``Transform factories take named arguments and work as functions`` () =
    Assert.Equal(Affine2D(1., 0., 0., 1., 3., 4.), Affine2D.CreateTranslation(y = 4., x = 3.))
    Assert.Equal(Affine2D(2., 0., 0., 2., 0., 0.), Affine2D.CreateScale(factor = 2.))
    Assert.Equal(Affine2D(2., 0., 0., 5., 0., 0.), Affine2D.CreateScale(y = 5., x = 2.))

    let turns = [ 0.; 90. ] |> List.map Affine2D.CreateRotationDegrees
    Assert.Equal<Affine2D list>([ Affine2D.Identity; Affine2D(0., 1., -1., 0., 0., 0.) ], turns)

    let stretches = [ 2., 5. ] |> List.map Affine2D.CreateScale
    Assert.Equal<Affine2D list>([ Affine2D(2., 0., 0., 5., 0., 0.) ], stretches)

[<Fact>]
let ``Points and vectors have their own transform methods`` () =
    let shift = Affine2D.CreateTranslation(10., 10.)

    Assert.Equal<PointD list>([ PointD(11., 12.) ], [ PointD(1., 2.) ] |> List.map shift.TransformPoint)
    Assert.Equal<VectorD list>([ VectorD(1., 2.) ], [ VectorD(1., 2.) ] |> List.map shift.TransformVector)
    Assert.Equal(PointD(11., 12.), shift.Transform(point = PointD(1., 2.)))
    Assert.Equal(VectorD(1., 2.), shift.Transform(vector = VectorD(1., 2.)))
    Assert.Equal(VectorD(10., 10.), PointD(11., 12.).Subtract(start = PointD(1., 2.)))
    Assert.Equal(PointD(10., 10.), PointD(11., 12.).Subtract(displacement = VectorD(1., 2.)))

[<Fact>]
let ``A turn or a scale can keep a center in place`` () =
    let center = PointD(3., 4.)

    Assert.Equal(Affine2D(0., 1., -1., 0., 7., 1.), Affine2D.CreateRotationDegrees(90., center))
    Assert.Equal(Affine2D(2., 0., 0., 2., -3., -4.), Affine2D.CreateScale(2., center))
    Assert.Equal(Affine2D(2., 0., 0., 2., -3., -4.), Affine2D.CreateScale(center = center, factor = 2.))
    Assert.Equal(Affine2D(2., 0., 0., 5., -3., -16.), Affine2D.CreateScale(2., 5., center))
    Assert.True(Affine2D.CreateRotationDegrees(360., center).IsIdentity)
    Assert.False(Unchecked.defaultof<Affine2D>.IsIdentity)

[<Fact>]
let ``An inverse comes back as a pair`` () =
    match Affine2D.CreateScale(2., 4.).TryInvert() with
    | true, inverse -> Assert.Equal(PointD(1., 1.), inverse.Transform(PointD(2., 4.)))
    | false, _ -> Assert.Fail "A scale by 2 and 4 has an inverse."

    Assert.False(fst (Unchecked.defaultof<Affine2D>.TryInvert()))

[<Fact>]
let ``Bounds convert to an option`` () =
    let builder = PathBuilder()
    Assert.Equal(None, Option.ofNullable (builder.Build().Bounds))

    builder.MoveTo(PointD(0., 0.))
    builder.QuadraticTo(PointD(50., 100.), PointD(100., 0.))
    Assert.Equal(Some(RectD(0., 0., 100., 50.)), Option.ofNullable (builder.Build().Bounds))

let private make<'T when 'T: (new: unit -> 'T)> () = new 'T()

[<Fact>]
let ``A path builder can be made with or without a fill rule`` () =
    let fillRule (builder: PathBuilder) = builder.Build().FillRule

    Assert.Equal(FillRule.NonZero, fillRule (PathBuilder()))
    Assert.Equal(FillRule.NonZero, fillRule (make<PathBuilder>()))
    Assert.Equal(FillRule.NonZero, None |> Option.defaultWith PathBuilder |> fillRule)
    Assert.Equal(FillRule.EvenOdd, fillRule (PathBuilder FillRule.EvenOdd))
    Assert.Equal(FillRule.EvenOdd, fillRule (PathBuilder(fillRule = FillRule.EvenOdd)))

    let rules = [ FillRule.NonZero; FillRule.EvenOdd ]
    Assert.Equal<FillRule list>(rules, rules |> List.map (PathBuilder >> fillRule))

[<Fact>]
let ``Corners can come in any order`` () =
    let first, second = PointD(3., 7.), PointD(-1., 2.)

    Assert.Equal(RectD(-1., 2., 4., 5.), RectD.FromCorners(first, second))
    Assert.Equal(RectD.FromCorners(first, second), RectD.FromCorners(second, first))

[<Fact>]
let ``The README washer has the stated bounds and position`` () =
    let washer (center: PointD) (outer: float) (inner: float) =
        let builder = PathBuilder FillRule.EvenOdd
        builder.AddEllipse(center, outer, outer)
        builder.AddEllipse(center, inner, inner)
        builder.Build()

    let path = washer (PointD(0., 0.)) 10. 4.
    let place = Affine2D.CreateRotationDegrees(90.).Then(Affine2D.CreateTranslation(50., 20.))

    Assert.Equal(Nullable(RectD(-10., -10., 20., 20.)), path.Bounds)
    Assert.Equal(PointD(50., 30.), place.Transform path.Points[0])

[<Fact>]
let ``The README loop adds up the straight lines of a path`` () =
    let straightLength (path: Path2D) =
        let mutable start = PointD(0., 0.)
        let mutable last = start
        let mutable length = 0.

        for segment in path.EnumerateSegments() do
            match segment.Command with
            | PathCommand.Move ->
                start <- segment.Points[0]
                last <- start
            | PathCommand.Line ->
                length <- length + (segment.Points[0] - last).Length
                last <- segment.Points[0]
            | PathCommand.Close ->
                length <- length + (start - last).Length
                last <- start
            | _ -> last <- segment.Points[segment.Points.Length - 1]

        length

    // A triangle with sides of 3, 4 and 5, then an open line of 2 before a curve.
    let builder = PathBuilder()
    builder.MoveTo(PointD(0., 0.))
    builder.LineTo(PointD(3., 0.))
    builder.LineTo(PointD(3., 4.))
    builder.Close()
    builder.MoveTo(PointD(10., 0.))
    builder.LineTo(PointD(12., 0.))
    builder.QuadraticTo(PointD(14., 0.), PointD(14., 2.))

    Assert.Equal(14., straightLength (builder.Build()))

[<Fact>]
let ``Segments work with the Seq functions`` () =
    let builder = PathBuilder()
    builder.MoveTo(PointD(1., 2.))
    builder.LineTo(PointD(3., 4.))
    builder.Close()

    let counts =
        builder.Build().EnumerateSegments()
        |> Seq.map (fun segment -> struct (segment.Command, segment.Points.Length))
        |> Seq.toList

    Assert.Equal<struct (PathCommand * int) list>(
        [ struct (PathCommand.Move, 1); struct (PathCommand.Line, 1); struct (PathCommand.Close, 0) ],
        counts
    )

[<Fact>]
let ``Rectangles overlap only where they share an area`` () =
    let first = RectD(PointD(-10., -20.), SizeD(30., 40.))

    Assert.Equal((-10., -20., PointD(5., 0.)), (first.Left, first.Top, first.Center))
    Assert.True(first.Contains first.Location)
    Assert.False(first.Contains(PointD(first.Right, first.Bottom)))
    Assert.True(first.Contains first)

    let shared (second: RectD) = Option.ofNullable (RectD.Intersect(first, second))

    Assert.Equal(Some(RectD(10., -20., 10., 10.)), shared (RectD(10., -30., 30., 20.)))
    Assert.Equal(None, shared (RectD(20., 0., 5., 5.)))
    Assert.Equal(None, shared (RectD(0., 0., 0., 5.)))

[<Fact>]
let ``The README layout places its labels`` () =
    let page = RectD(PointD(0., 0.), SizeD(200., 100.))
    let panel = RectD(20., 10., 120., 60.)
    let labels = [ RectD(25., 15., 40., 12.); RectD(60., 20., 40., 12.); RectD(130., 15., 40., 12.) ]

    let place (shown: RectD list) (label: RectD) =
        if page.Contains label && not (List.exists label.IntersectsWith shown) then label :: shown else shown

    let shown = labels |> List.fold place [] |> List.rev
    let used = shown |> List.fold (fun area label -> RectD.Union(area, label)) panel
    let cut = RectD.Intersect(labels[2], panel) |> Option.ofNullable
    let note = RectD(panel.Center - VectorD(20., 10.), SizeD(40., 20.))

    Assert.Equal<RectD list>([ labels[0]; labels[2] ], shown)
    Assert.Equal(RectD(20., 10., 150., 60.), used)
    Assert.Equal(Some(RectD(130., 15., 10., 12.)), cut)
    Assert.Equal(RectD(60., 30., 40., 20.), note)

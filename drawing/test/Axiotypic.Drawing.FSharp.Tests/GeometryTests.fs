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
    let shift = Affine2D.Translation(10., 0.)
    let scale = Affine2D.Scaling 2.
    let point = PointD(1., 1.)

    Assert.Equal(PointD(22., 2.), shift.Then(scale).Transform point)
    Assert.Equal(PointD(12., 2.), scale.Then(shift).Transform point)
    Assert.Equal(VectorD(1., 1.), shift.Transform(VectorD(1., 1.)))

[<Fact>]
let ``An inverse comes back as a pair`` () =
    match Affine2D.Scaling(2., 4.).TryInvert() with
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
    let place = Affine2D.RotationDegrees(90.).Then(Affine2D.Translation(50., 20.))

    Assert.Equal(Nullable(RectD(-10., -10., 20., 20.)), path.Bounds)
    Assert.Equal(PointD(50., 30.), place.Transform path.Points[0])

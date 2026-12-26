// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.InterpolationTests

open System
open Axiotypic.Numerics
open Xunit

[<Fact>]
let ``a curve gives values, slopes and areas from arrays`` () =
    let x = [| 0.0; 1.0; 2.0 |]
    let y = [| 0.0; 1.0; 4.0 |]
    let curve = Interpolation.CubicSpline(x, y)
    Assert.Equal(2.25, curve.Evaluate 1.5)
    Assert.Equal(3.0, curve.Derivative 1.5)
    Assert.Equal(2.0, curve.Derivative(1.5, 2))
    Assert.Equal(8.0 / 3.0, curve.Integral(curve.Start, curve.End), 1e-15)
    Assert.Equal<float>([| 0.0; 2.0 |], curve.Derivative([| 0.0; 1.0 |]))
    Assert.Equal(8.0, curve.Evaluate(3.0, Extrapolation.Tangent))
    Assert.Equal(6.0, curve.Derivative(3.0, extrapolation = Extrapolation.Extend))

    let slopes = Array.zeroCreate<float> 2
    curve.Derivative([| 0.5; 2.0 |], slopes)
    Assert.Equal<float>([| 1.0; 4.0 |], slopes)

[<Fact>]
let ``slopes at the ends or at every knot fit a cubic`` () =
    // The cube of x
    let x = [| 0.0; 1.0; 3.0 |]
    let y = [| 0.0; 1.0; 27.0 |]
    let ends = Interpolation.CubicSpline(x, y, 0.0, 27.0)
    Assert.Equal(8.0, ends.Evaluate 2.0, 1e-14)
    let slopes = [| 0.0; 3.0; 27.0 |]
    let known = Interpolation.CubicHermite(x, y, slopes)
    Assert.Equal(8.0, known.Evaluate 2.0, 1e-14)
    Assert.Equal(27.0, Interpolation.Akima(x, y).Evaluate 3.0)

[<Fact>]
let ``a daily curve repeats`` () =
    let hours = [| 0.0; 6.0; 12.0; 18.0; 24.0 |]
    let values = [| 3.0; 1.0; 5.0; 6.0; 3.0 |]
    let curve = Interpolation.CubicSpline(hours, values, SplineBoundaryCondition.Periodic)
    Assert.Equal(1.0, curve.Evaluate(30.0, Extrapolation.Periodic))
    Assert.Equal<float>([| 6.0; 3.0 |], curve.Evaluate([| -6.0; 48.0 |], Extrapolation.Periodic))

[<Fact>]
let ``solving gives points and flat parts`` () =
    let x = [| 0.0; 1.0; 2.0; 3.0 |]
    let steps = [| 5.0; 7.0; 7.0; 5.0 |]
    let step = Interpolation.Step(x, steps)
    Assert.Equal(7.0, step.Evaluate 1.5)
    let flat = Assert.Single(step.Solve 7.0)
    Assert.Equal((1.0, Math.BitDecrement 3.0), (flat.Start, flat.End))
    let line = Interpolation.Linear(x, steps)
    Assert.Equal<float>([| 0.25; 2.75 |], line.Solve 5.5 |> Array.map _.Start)

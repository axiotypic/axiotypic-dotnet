// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.InterpolationTests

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

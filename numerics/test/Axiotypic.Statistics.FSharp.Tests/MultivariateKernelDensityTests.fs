// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.MultivariateKernelDensityTests

open System
open System.Numerics.Tensors
open Axiotypic.Statistics
open Xunit

let private table (values: float[]) columns =
    ReadOnlyTensorSpan<float>(values, ReadOnlySpan [| nativeint (values.Length / columns); nativeint columns |])

[<Fact>]
let ``four points around the origin give the exact density there`` () =
    let observations = table [| 1.; 0.; -1.; 0.; 0.; 1.; 0.; -1. |] 2
    let density = MultivariateKernelDensity.Fit(&observations, 1.0)
    let origin = [| 0.; 0. |]

    Assert.Equal(3. * exp -0.75 / (4. * Math.PI), density.Density(ReadOnlySpan origin), 1e-15)
    Assert.Equal(log (3. / (4. * Math.PI)) - 0.75, density.LogDensity(ReadOnlySpan origin), 1e-15)

[<Fact>]
let ``one estimate gives the density at several points`` () =
    let people = [| 158.; 52.; 163.; 61.; 168.; 59.; 171.; 70.; 176.; 72.; 183.; 81. |]
    let observations = table people 2
    let density = MultivariateKernelDensity.Fit(&observations)
    let points = [| 170.; 66.; 183.; 52. |]
    let rows = table points 2
    let heights = Array.zeroCreate<float> 2
    let logarithms = Array.zeroCreate<float> 2
    density.Density(&rows, Span heights)
    density.LogDensity(&rows, Span logarithms)

    Assert.Equal(6. ** (-1. / 6.), density.BandwidthFactor, 1e-15)
    Assert.Equal(density.Density(ReadOnlySpan(points, 0, 2)), heights[0])
    Assert.Equal(density.LogDensity(ReadOnlySpan(points, 2, 2)), logarithms[1])
    Assert.True(heights[0] > 100. * heights[1])

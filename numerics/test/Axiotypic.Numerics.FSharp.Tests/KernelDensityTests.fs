// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.KernelDensityTests

open System
open Axiotypic.Numerics
open Axiotypic.Numerics.Statistics
open Xunit

let private sample = [| 0.4; 1.1; 0.2; 2.5; 0.9; 1.6 |]
let private weights = [| 1.0; 2.0; 1.0; 1.0; 3.0; 1.0 |]

[<Fact>]
let ``a curve stops at its limit`` () =
    let curve = KernelDensity.Estimate(ReadOnlySpan sample, KernelDensityOptions(Lower = 0.0))

    Assert.Equal(512, curve.Points.Length)
    Assert.Equal(0.0, curve.Points.Span[0])
    Assert.InRange(curve.Mode, 0.0, 2.5)

[<Fact>]
let ``every form of the call compiles without a type annotation`` () =
    let options = KernelDensityOptions(Bandwidth = 0.5, Rule = BandwidthRule.NormalReference)
    let plain = KernelDensity.Estimate(ReadOnlySpan sample)
    let fixedWidth = KernelDensity.Estimate(ReadOnlySpan sample, options)
    let weighted = KernelDensity.Estimate(ReadOnlySpan sample, ReadOnlySpan weights)
    let both = KernelDensity.Estimate(ReadOnlySpan sample, ReadOnlySpan weights, options)
    let series = KernelDensity.Estimate(Series.Create sample, Series.Create weights, options)

    Assert.True(plain.Bandwidth > 0.0 && weighted.Bandwidth > 0.0)
    Assert.Equal(0.5, fixedWidth.Bandwidth)
    Assert.Equal<float>(both.Heights.ToArray(), series.Heights.ToArray())

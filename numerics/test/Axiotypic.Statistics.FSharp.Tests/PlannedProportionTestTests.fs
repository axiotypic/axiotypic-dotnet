// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.PlannedProportionTestTests

open System
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``a planned test of two proportions gives the power and a size that holds`` () =
    let test = PlannedProportionTest.TwoSample(pooled = true)
    Assert.Equal(0.7576314498920291, test.GetPower(80, 0.41, 0.62), 1e-13)

    let plan = test.FindSize(0.8, 0.41, 0.62)
    Assert.Equal(Nullable 91, plan.Size)
    let struct (first, second) = plan.Proportions.Value
    Assert.Equal((0.41, 0.62), (first, second))

    let limited = test.FindSize(0.8, 0.41, 0.62, largestSize = 88)
    Assert.Equal(PlannedSizeStatus.LargestSizeTooSmall, limited.Status)

[<Fact>]
let ``a planned test of two proportions gives the rate of false positives and the risks`` () =
    let test = PlannedProportionTest.TwoSample(pooled = true)
    Assert.Equal(0.07556131482124329, test.GetPower(13, 0.5, 0.5), 1e-14)

    let small = test.GetResult(20, 0.41, 0.5)
    Assert.Equal(0.06240377404176146, small.WrongSignRate, 1e-13)
    Assert.Equal(4.247238276149683, small.Exaggeration, 1e-11)

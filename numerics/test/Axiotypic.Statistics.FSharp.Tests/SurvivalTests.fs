// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.SurvivalTests

open System
open Axiotypic.Numerics
open Axiotypic.Statistics
open Xunit

let private times = [| 6; 7; 10; 13; 16; 22; 1; 3; 5; 8; 11; 12 |]
let private relapsed = [| true; true; false; true; false; false; true; true; true; true; true; false |]
let private arms = [| yield! Array.replicate 6 "new"; yield! Array.replicate 6 "old" |]

[<Fact>]
let ``A survival curve counts people who leave early`` () =
    let curve =
        SurvivalCurve.KaplanMeier(ReadOnlySpan [| 1; 2; 3; 4; 5 |], ReadOnlySpan [| true; false; true; false; true |])

    Assert.Equal<float>([| 1.; 3.; 5. |], curve.Times.ToArray())
    Assert.Equal<int>([| 5; 3; 1 |], curve.AtRisk.ToArray())
    Assert.Equal(8. / 15., curve.SurvivalProbability 4., 1e-13)
    Assert.Equal(0.24825, curve.StandardErrors[1], 5e-6)
    Assert.Equal(5., curve.Median)

[<Fact>]
let ``The log-rank test takes labels and compares the same groups as the curves`` () =
    let test = LogRankTest.IndependentSamples(ReadOnlySpan times, ReadOnlySpan relapsed, ReadOnlySpan arms)
    Assert.Equal(1, test.DegreesOfFreedom)

    let isNew = arms |> Array.map (fun arm -> arm = "new")
    let same = LogRankTest.IndependentSamples(ReadOnlySpan times, ReadOnlySpan relapsed, ReadOnlySpan isNew)
    Assert.Equal(test, same)

[<Fact>]
let ``Survival methods refuse a negative time`` () =
    Assert.Throws<NumericsArgumentException>(fun () ->
        SurvivalCurve.KaplanMeier(ReadOnlySpan [| 1.; -1. |], ReadOnlySpan [| true; true |]) |> ignore)
    |> ignore

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.MannWhitneyTestTests

open System
open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``the Mann-Whitney test counts label assignments and names its calculation`` () =
    let test = MannWhitneyTest.TwoSample(ReadOnlySpan [| 1.; 2. |], ReadOnlySpan [| 3.; 4. |])
    Assert.Equal(0., test.Statistic)
    Assert.Equal(1. / 3., test.PValue)
    Assert.Equal(AlternativeHypothesis.TwoSided, test.Alternative)
    Assert.Equal(RankTestMethod.Exact, test.Method)

[<Fact>]
let ``a tied sample gives the same exact result as spans and as series`` () =
    // Seven of the 35 assignments give a U of 2.5 or less.
    let x = [| 1; 2; 2; 3 |]
    let y = [| 2; 3; 4 |]
    let test = MannWhitneyTest.TwoSample(ReadOnlySpan x, ReadOnlySpan y, AlternativeHypothesis.Less)
    Assert.Equal((2.5, 0.2), (test.Statistic, test.PValue))
    Assert.Equal(test, MannWhitneyTest.TwoSample(Series.Create x, Series.Create y, AlternativeHypothesis.Less))

[<Fact>]
let ``the continuity correction is a choice of method`` () =
    let pValue method =
        MannWhitneyTest
            .TwoSample(ReadOnlySpan [| 1.; 2.; 5. |], ReadOnlySpan [| 3.; 4.; 6.; 7. |], method = method)
            .PValue

    Assert.True(
        pValue RankTestMethod.NormalWithContinuityCorrection > pValue RankTestMethod.NormalWithoutContinuityCorrection
    )

[<Fact>]
let ``an exact test of large samples is refused and the automatic one is approximate`` () =
    let sample = Array.init 101 float
    let automatic = MannWhitneyTest.TwoSample(ReadOnlySpan sample, ReadOnlySpan sample)
    Assert.Equal(RankTestMethod.NormalWithContinuityCorrection, automatic.Method)

    Assert.Throws<NumericsArgumentException>(fun () ->
        MannWhitneyTest.TwoSample(ReadOnlySpan sample, ReadOnlySpan sample, method = RankTestMethod.Exact) |> ignore)
    |> ignore

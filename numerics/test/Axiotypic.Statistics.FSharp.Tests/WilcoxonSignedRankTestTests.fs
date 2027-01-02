// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.WilcoxonSignedRankTestTests

open System
open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``the signed-rank test counts sign assignments and names its calculation`` () =
    let before = [| 10; 12; 9 |]
    let after = [| 11; 14; 12 |]
    let test = WilcoxonSignedRankTest.Paired(ReadOnlySpan after, ReadOnlySpan before)
    Assert.Equal(6., test.PositiveRankSum)
    Assert.Equal(0., test.NegativeRankSum)
    Assert.Equal(0.25, test.PValue)
    Assert.Equal(AlternativeHypothesis.TwoSided, test.Alternative)
    Assert.Equal(RankTestMethod.Exact, test.Method)

[<Fact>]
let ``differences give the same result as their pairs and as series`` () =
    let x = [| 5.; 4.; 2.; 7. |]
    let y = [| 5.; 3.; 3.; 5. |]
    let differences = Array.map2 (-) x y
    let test = WilcoxonSignedRankTest.OneSample(ReadOnlySpan differences, AlternativeHypothesis.Greater)
    Assert.Equal((4.5, 1.5, 0.375), (test.PositiveRankSum, test.NegativeRankSum, test.PValue))
    Assert.Equal(test, WilcoxonSignedRankTest.Paired(ReadOnlySpan x, ReadOnlySpan y, AlternativeHypothesis.Greater))

    Assert.Equal(test, WilcoxonSignedRankTest.Paired(Series.Create x, Series.Create y, AlternativeHypothesis.Greater))

    Assert.Equal(test, WilcoxonSignedRankTest.OneSample(Series.Create differences, AlternativeHypothesis.Greater))

[<Fact>]
let ``decimals keep the ties that rounding would separate`` () =
    let x = [| 0.3m; 0.3m; 0.1m; 0.7m; 0.7m |]
    let y = [| 0.2m; 0.1m; 0.2m; 0.3m; 0.8m |]
    Assert.Equal(0.5, WilcoxonSignedRankTest.Paired(ReadOnlySpan x, ReadOnlySpan y).PValue)

    Assert.Equal(
        0.625,
        WilcoxonSignedRankTest.Paired(ReadOnlySpan(Array.map float x), ReadOnlySpan(Array.map float y)).PValue
    )

[<Fact>]
let ``an exact test of too many differences is refused and the automatic one is approximate`` () =
    let differences = Array.init 501 (fun i -> float i + 1.)
    let automatic = WilcoxonSignedRankTest.OneSample(ReadOnlySpan differences)
    Assert.Equal(RankTestMethod.NormalWithContinuityCorrection, automatic.Method)

    Assert.Throws<NumericsArgumentException>(fun () ->
        WilcoxonSignedRankTest.OneSample(ReadOnlySpan differences, method = RankTestMethod.Exact) |> ignore)
    |> ignore

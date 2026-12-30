// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.WilcoxonSignedRankTestTests

open System
open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``The signed-rank test takes pairs and differences`` () =
    let before = [| 10.; 12.; 9.; 11.; 14.; 10. |]
    let after = [| 11.; 15.; 9.; 16.; 12.; 14. |]
    let test = WilcoxonSignedRankTest.Paired(ReadOnlySpan after, ReadOnlySpan before)
    Assert.Equal((13., 2., 5), (test.PositiveRankSum, test.NegativeRankSum, test.NonzeroCount))
    Assert.Equal(6. / 32., test.PValue)
    Assert.Equal(RankTestMethod.Exact, test.Method)
    Assert.Equal(test, WilcoxonSignedRankTest.Paired(Series.Create after, Series.Create before))
    Assert.Equal(test, WilcoxonSignedRankTest.Differences(ReadOnlySpan [| 1; 3; 0; 5; -2; 4 |]))

[<Fact>]
let ``The signed-rank test names its alternative and method`` () =
    let differences = ReadOnlySpan [| 1.; 2.; 3. |]

    let test =
        WilcoxonSignedRankTest.Differences(
            differences,
            alternative = AlternativeHypothesis.Greater,
            method = RankTestMethod.NormalWithoutContinuityCorrection
        )

    Assert.Equal(0.05440471502027284, test.PValue, 1e-14)
    Assert.Equal(RankTestMethod.NormalWithoutContinuityCorrection, test.Method)

[<Fact>]
let ``The signed-rank test refuses a missing value`` () =
    Assert.Throws<NumericsArgumentException>(fun () ->
        WilcoxonSignedRankTest.Differences(ReadOnlySpan [| 1.; nan |]) |> ignore)
    |> ignore

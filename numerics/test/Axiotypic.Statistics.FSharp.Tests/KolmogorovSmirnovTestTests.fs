// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.KolmogorovSmirnovTestTests

open System
open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``The Kolmogorov-Smirnov test takes spans and series`` () =
    let x, y = [| 1.; 2. |], [| 3.; 4. |]
    let test = KolmogorovSmirnovTest.TwoSample(ReadOnlySpan x, ReadOnlySpan y)
    Assert.Equal((1., 2., 1), (test.Statistic, test.Location, test.Sign))
    Assert.Equal(1. / 3., test.PValue)
    Assert.Equal(PValueMethod.Exact, test.Method)
    Assert.False test.HasTies
    Assert.Equal(test, KolmogorovSmirnovTest.TwoSample(Series.Create x, Series.Create y))

[<Fact>]
let ``The Kolmogorov-Smirnov test takes an alternative and a method`` () =
    let test (alternative: AlternativeHypothesis) =
        KolmogorovSmirnovTest.TwoSample(
            ReadOnlySpan [| 1; 2 |],
            ReadOnlySpan [| 3; 4 |],
            alternative,
            PValueMethod.Approximate
        )

    // Here z² is 1, so the approximation is exp(−2).
    Assert.Equal(exp -2., (test AlternativeHypothesis.Greater).PValue, 1e-15)
    Assert.Equal(1., (test AlternativeHypothesis.Less).PValue)
    Assert.Equal(PValueMethod.Approximate, (test AlternativeHypothesis.Greater).Method)

[<Fact>]
let ``The Kolmogorov-Smirnov test refuses an empty sample and a missing value`` () =
    let refuses (y: float array) =
        Assert.ThrowsAny<NumericsArgumentException>(fun () ->
            KolmogorovSmirnovTest.TwoSample(ReadOnlySpan [| 1. |], ReadOnlySpan y) |> ignore)
        |> ignore

    refuses [||]
    refuses [| 1.; nan |]

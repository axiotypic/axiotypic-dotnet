// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.TukeyTestTests

open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``Tukey's test takes arrays, lists and series`` () =
    let a, b, c = [| 1.; 2.; 3. |], [| 3.; 4.; 5. |], [| 4.; 6. |]
    let test = TukeyTest.PairwiseMeans [| a; b; c |]
    Assert.Equal((0.95, 5), (test.Level, test.DegreesOfFreedom))

    Assert.Equal<(int * int * float) list>(
        [ 0, 1, -2.; 0, 2, -3.; 1, 2, -1. ],
        [ for pair in test.Comparisons -> pair.First, pair.Second, pair.Difference ]
    )

    let struct (lower, upper) = test.Comparisons[0].ConfidenceInterval
    Assert.True(lower < -2. && upper > -2.)
    Assert.Equal<TukeyComparison>(test.Comparisons, (TukeyTest.PairwiseMeans [ a; b; c ]).Comparisons)

    let columns: IReadOnlySeries<float> list = [ Series.Create a; Series.Create b; Series.Create c ]
    Assert.Equal<TukeyComparison>(test.Comparisons, (TukeyTest.PairwiseMeans columns).Comparisons)

[<Fact>]
let ``Tukey's test takes a level and matches a t-test for two groups`` () =
    let test = TukeyTest.PairwiseMeans([| [| 1.; 2.; 3. |]; [| 3.; 4.; 5. |] |], level = 0.9)
    // This is the p-value of a t statistic of √6 with four degrees of freedom.
    Assert.Equal(0.070484, test.Comparisons[0].PValue, 5e-7)
    Assert.Equal(0.9, test.Level)

[<Fact>]
let ``Tukey's test refuses a missing value`` () =
    Assert.Throws<NumericsArgumentException>(fun () ->
        TukeyTest.PairwiseMeans [| [| 1.; 2. |]; [| 3.; nan |] |] |> ignore)
    |> ignore

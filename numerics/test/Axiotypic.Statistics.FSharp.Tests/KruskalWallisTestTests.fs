// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.KruskalWallisTestTests

open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``The Kruskal-Wallis test takes arrays, lists and series`` () =
    let a, b, c = [| 1.; 2. |], [| 2.; 3. |], [| 3.; 4. |]
    let test = KruskalWallisTest.IndependentSamples [| a; b; c |]
    Assert.Equal(245. / 66., test.Statistic, 1e-12)
    Assert.Equal((2, 2), (test.DegreesOfFreedom, test.SmallestSampleSize))
    Assert.Equal(test, KruskalWallisTest.IndependentSamples [ a; b; c ])

    let columns: IReadOnlySeries<float> list = [ Series.Create a; Series.Create b; Series.Create c ]
    Assert.Equal(test, KruskalWallisTest.IndependentSamples columns)

[<Fact>]
let ``The Kruskal-Wallis test refuses an empty sample and a missing value`` () =
    let refuses (samples: float array array) =
        Assert.Throws<NumericsArgumentException>(fun () -> KruskalWallisTest.IndependentSamples samples |> ignore)
        |> ignore

    refuses [| [| 1. |]; [||] |]
    refuses [| [| 1. |]; [| nan |] |]

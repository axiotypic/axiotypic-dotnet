// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.GrowthRateTests

open System
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``the guide turns totals at visits into gains and estimates a rate`` () =
    let months = [| 0.; 1.; 2.5; 3.; 5.; 6.; 7.5 |]
    let words = [| 120; 124; 135; 137; 150; 158; 163 |]
    let gains = words |> Array.pairwise |> Array.map (fun (earlier, later) -> later - earlier)
    let times = months |> Array.pairwise |> Array.map (fun (earlier, later) -> later - earlier)

    let growth = GrowthRate.Estimate(ReadOnlySpan gains, ReadOnlySpan times)
    let struct (lower, upper) = growth.GetConfidenceInterval()

    // The gain is 43 words in 7.5 months, without the 120 at the first visit. By hand, the standard error is
    // √(5.733 / 7.5) = 0.874, and each limit is 2.571 standard errors from the rate.
    Assert.Equal(43. / 7.5, growth.Rate, 1e-14)
    Assert.Equal(5, growth.DegreesOfFreedom)
    Assert.Equal("5.7, from 3.5 to 8.0", $"{growth.Rate:F1}, from {lower:F1} to {upper:F1}")

[<Fact>]
let ``a total that falls is refused`` () =
    Assert.Throws<ArgumentOutOfRangeException>(
        "gains",
        fun () -> GrowthRate.Estimate(ReadOnlySpan [| 5; -1 |], ReadOnlySpan [| 1.; 1. |]) |> ignore
    )
    |> ignore

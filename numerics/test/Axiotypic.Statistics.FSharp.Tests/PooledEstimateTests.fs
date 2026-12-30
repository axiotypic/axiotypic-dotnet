// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.PooledEstimateTests

open System
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``four studies that differ give an average and a spread`` () =
    let pooled =
        PooledEstimate.DerSimonianLaird(
            estimates = ReadOnlySpan [| 2.; 3.; 7.; 4. |],
            standardErrors = ReadOnlySpan [| 1.; 1.; 1.; 1. |]
        )

    let struct (lower, upper) = pooled.GetHartungKnappInterval()
    let struct (normalLower, normalUpper) = pooled.GetConfidenceInterval()
    Assert.Equal(4., pooled.Estimate, 1e-12)
    Assert.Equal(0.56, lower, 0.005)
    Assert.Equal(7.44, upper, 0.005)
    Assert.Equal(1.88, normalLower, 0.005)
    Assert.Equal(6.12, normalUpper, 0.005)
    Assert.Equal(14., pooled.Q, 1e-12)
    Assert.Equal(0.79, pooled.ISquared, 0.005)
    Assert.Equal(1.91, pooled.BetweenStudyStandardDeviation, 0.005)

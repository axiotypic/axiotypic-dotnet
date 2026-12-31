// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.CountStatisticsTests

open System
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``zero successes have a Wilson interval but no finite empirical log odds`` () =
    let struct (lower, upper) = ProportionInterval.Wilson(successes = 0, trials = 10, level = 0.95)
    Assert.Equal(0., lower)
    Assert.Equal(0.2775327998628892, upper, 1e-12)

    Assert.Throws<ArgumentOutOfRangeException>(fun () -> ProportionInterval.Logit(0, 10) |> ignore) |> ignore

[<Fact>]
let ``moments and the upper tail of the dispersion test are available together`` () =
    let struct (mean, variance) = CountMoments.MixedPoisson(rateMean = 2., rateVariance = 2.)
    Assert.Equal(2., mean)
    Assert.Equal(4., variance)
    Assert.Equal(-6., CountMoments.DirichletMultinomialCovariance(10, ReadOnlySpan [| 2.; 3. |], 0, 1), 1e-12)

    let struct (index, test) = CountMoments.PoissonDispersion(ReadOnlySpan [| 10; 20; 30 |])
    Assert.Equal(5., index, 1e-12)
    Assert.Equal(2, test.DegreesOfFreedom)
    Assert.Equal(exp (-5.), test.PValue, 1e-12)

[<Fact>]
let ``exact intervals for a proportion and a rate follow from their counts`` () =
    let struct (_, exactUpper) = ProportionInterval.ClopperPearson(0, 10)
    Assert.Equal(0.3085, exactUpper, 1e-4)
    let struct (fewest, most) = RateInterval.Exact(3, exposure = 2.)
    Assert.Equal(0.31, fewest, 0.005)
    Assert.Equal(4.4, most, 0.05)

    Assert.Throws<ArgumentOutOfRangeException>(fun () -> RateInterval.Exact(3, exposure = 0.) |> ignore) |> ignore

[<Fact>]
let ``maternal deaths in 2022 are compared at the ages of 2018`` () =
    let rate =
        StandardizedRate.Direct(
            counts = ReadOnlySpan [| 113; 578; 126 |],
            populations = ReadOnlySpan [| 784_299.; 2_738_802.; 144_657. |],
            weights = ReadOnlySpan [| 907_782.; 2_756_974.; 126_956. |]
        )

    let deaths = 1e5 * rate.Rate
    let struct (lower, upper) = rate.GetConfidenceInterval()
    Assert.Equal(21.7, deaths, 0.05)
    Assert.Equal(20.2, 1e5 * lower, 0.05)
    Assert.Equal(23.3, 1e5 * upper, 0.05)

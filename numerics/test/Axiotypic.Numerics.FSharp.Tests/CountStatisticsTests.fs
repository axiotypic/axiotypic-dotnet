// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.CountStatisticsTests

open System
open Axiotypic.Numerics.Statistics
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

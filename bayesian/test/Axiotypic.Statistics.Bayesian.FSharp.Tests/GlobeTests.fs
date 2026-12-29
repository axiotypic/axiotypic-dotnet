// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.GlobeTests

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Xunit

[<Fact>]
let ``Six of nine updates the water probability and the predictive counts`` () =
    let counts = Response.Binomial(ReadOnlySpan<int>([| 6 |]), 9)
    let model =
        bayes {
            let! p = parameter "p" (Beta(1., 1.))
            do! observeSuccesses "water" (new Binomial(p)) counts
        }
        |> build

    let prior = model.SamplePrior(20000, 1UL)
    let before = model.Simulate(prior, 2UL).["water"].Draws()
    let options = NutsOptions(3UL, Chains = 4, Draws = 2000)
    let fit = model.Sample(options)
    let summary = fit["p"].Summary()
    let expected = model.PredictExpectedResponse(fit).["water"].Draws()
    let after = model.Simulate(fit, 4UL).["water"].Draws()

    for k in 0..9 do
        let frequency = before |> Array.averageBy (fun x -> if x = float k then 1. else 0.)
        Assert.InRange(abs (frequency - 0.1), 0., 0.012)

    Assert.Equal(0, fit.Divergences)
    Assert.InRange(summary.RankNormalizedRHat, 0.95, 1.05)
    Assert.True(summary.BulkEffectiveSampleSize > 400.)
    Assert.InRange(abs (summary.Mean - 7. / 11.), 0., 0.02)
    Assert.InRange(abs (Array.average expected - 63. / 11.), 0., 0.2)
    Assert.InRange(abs (Array.average after - 63. / 11.), 0., 0.2)

    let variance (values: float array) =
        let mean = Array.average values
        values |> Array.averageBy (fun x -> (x - mean) ** 2.)

    Assert.InRange(abs (variance expected - 189. / 121.), 0., 0.25)
    Assert.InRange(abs (variance after - 420. / 121.), 0., 0.35)
    Array.iter2 (fun p count -> Assert.Equal(9. * p, count, 1e-12)) (fit["p"].Draws()) expected

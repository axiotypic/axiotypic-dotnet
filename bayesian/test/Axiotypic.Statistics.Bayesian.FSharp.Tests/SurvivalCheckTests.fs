// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.SurvivalCheckTests

open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Xunit

[<Fact>]
let ``A survival check compares the observed curve with simulated ones`` () =
    let weeks = [| ValueRange.Exactly 3.; ValueRange.Exactly 5.; ValueRange.Above 6.; ValueRange.Exactly 8. |]

    let model =
        bayes {
            let! scale = parameter "scale" (LogNormal(2., 1.))
            do! observeValueRanges "relapse" (weibull 1.5 scale) weeks
        }
        |> build

    let prior = model.SamplePrior(20, 1UL, TestContext.Current.CancellationToken)
    let check = model.CheckSurvival(prior, "relapse", 2UL, TestContext.Current.CancellationToken)
    Assert.Equal(0.5, check.Observed.SurvivalProbability 6., 1e-13)
    Assert.Equal(6.5, check.Observed.Median)
    let curves = [| for draw in 0 .. prior.Draws - 1 -> check.GetSimulated(0, draw) |]
    Assert.All(curves, fun curve -> Assert.Equal(4, Seq.sum (curve.Events.ToArray())))

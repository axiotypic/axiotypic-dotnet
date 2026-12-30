// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Runs the F# code in bayesian/Predictions.md, under "Calculate another quantity". CalculationTests.cs runs the C# code.
module Axiotypic.Statistics.Bayesian.FSharp.Tests.CalculationTests

open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

let private y = [| 1.2; 0.4; 2.2; 0.9; 1.7; 1.1 |]

[<Fact>]
let ``The example gives a median near the one in the guide`` () =
    let scores = Model()
    let mu = scores.Parameter("mu", Normal(0., 5.))
    let sd = scores.Parameter("sd", HalfNormal 2.)
    scores.Observe("y", Normal(mu, sd), System.ReadOnlySpan<float> y)
    let token = TestContext.Current.CancellationToken
    let fit = scores.Sample(NutsOptions 1UL, cancellationToken = token)

    let ratio = scores.Calculate(fit, "ratio", sd / mu, cancellationToken = token)
    Assert.Equal(0.59, ratio.Quantile 0.5, 0.02)
    Assert.Equal<float>(Array.map2 (/) (fit["sd"].Draws()) (fit["mu"].Draws()), ratio.Draws())

[<Fact>]
let ``A model program returns the expressions for a later calculation`` () =
    let struct (model, (mu, sd)) =
        bayes {
            let! mu = parameter "mu" (normal 0. 5.)
            let! sd = parameter "sd" (halfNormal 2.)
            do! observeValues "y" (studentT 1. mu sd) y
            return mu, sd
        }
        |> buildWith

    let draws = model.SamplePrior(50, 1UL, TestContext.Current.CancellationToken)
    let names = Dimension("quantity", [| "ratio"; "difference" |])

    let several =
        model.Calculate(
            draws,
            "compare",
            Functions.Concat(sd / mu, mu - sd),
            names,
            TestContext.Current.CancellationToken
        )

    let mu, sd = draws["mu"].Draws(), draws["sd"].Draws()
    Assert.Equal<float>(Array.map2 (/) sd mu, several.Draws 0)
    Assert.Equal<float>(Array.map2 (-) mu sd, several.Draws 1)

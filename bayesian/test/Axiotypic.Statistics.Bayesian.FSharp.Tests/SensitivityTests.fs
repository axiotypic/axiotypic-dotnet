// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.SensitivityTests

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Xunit

[<Fact>]
let ``The prior matters more when the measurement is imprecise`` () =
    let check (sd: float) =
        let model =
            bayes {
                let! mu = parameter "mu" (Normal(0., 1.))
                do! observeValues "y" (Normal(mu, sd)) [| 0. |]
            }
            |> build

        let token = TestContext.Current.CancellationToken
        let options = NutsOptions(435UL, Chains = 2, Warmup = 250, Draws = 200)
        let fit = model.Sample(options, cancellationToken = token)
        let prior = model.LogPrior(fit, token)
        let index = ReadOnlySpan<nativeint>([| 0n; 0n |])
        Assert.Equal(prior.Total[index], prior["mu"][index])
        let result = model.Sensitivity(fit, [| "mu" |], token)
        Assert.Contains("Weight check", string result)
        Assert.Contains("Sensitivity to the prior and likelihood", string result)
        Assert.Equal("mu", Assert.Single result.PriorNames)
        Assert.Single result.Quantities

    let weak = check 10.
    let precise = check 0.1
    Assert.True(weak.Prior > 0.05 && weak.Likelihood < 0.01)
    Assert.True(precise.Prior < 0.01 && precise.Likelihood > 0.05)

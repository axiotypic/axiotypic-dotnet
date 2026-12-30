// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.GroupAverageTests

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open Xunit

[<Fact>]
let ``The average for one answer to an easy and to a hard question matches a fine grid`` () =
    let child = [| 0; 0; 1; 1 |]
    let says = [| 1; 0; 1; 1 |]
    let difficulty = [| -1.; 1.; -1.; 1. |]
    let children = GroupIndex.Create(Series.Create(child, name = "child"), levels = [| 0; 1 |])
    let model =
        bayes {
            let! ability = parameterBy "ability" children (normal 0. 1.)
            let chance = Functions.Logistic(ability[children] - Expr.Constant(ReadOnlySpan difficulty))
            do! observeSuccesses "says" (binomial chance) (Response.Bernoulli(ReadOnlySpan<int> says))
        }
        |> build
    let token = TestContext.Current.CancellationToken
    let fit = model.Sample(NutsOptions(1447UL, Chains = 2, Warmup = 100, Draws = 100), cancellationToken = token)
    let score = model.LogLikelihood(fit, "says", averageOver = "ability", cancellationToken = token).Loo(token)

    let grid = [| for k in -800 .. 800 -> float k / 100. |]
    let expected answers =
        let joint z =
            let chances = answers |> Array.map (fun (says, b) -> 1. / (1. + exp (if says = 1 then b - z else z - b)))
            Array.reduce (*) chances * exp (-0.5 * z * z) / sqrt (2. * Math.PI)
        log (0.01 * Array.sumBy joint grid)

    // Nothing else is unknown, so leaving a child out changes nothing and the score is the average itself.
    Assert.Equal(expected [| 1, -1.; 0, 1. |], score.Pointwise[0].Elpd, 1e-6)
    Assert.Equal(expected [| 1, -1.; 1, 1. |], score.Pointwise[1].Elpd, 1e-6)

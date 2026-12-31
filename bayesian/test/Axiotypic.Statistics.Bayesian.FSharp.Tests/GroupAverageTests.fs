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

/// Runs the F# code of the growth model in bayesian/Held-out-data.md. A C# test runs the C# code.
module Guide =
    open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

    [<Fact>]
    [<Trait("Tier", "Slow")>]
    let ``The growth model of the guide scores new children`` () =
        let token = TestContext.Current.CancellationToken
        let scores =
            [|
                19.
                21.
                23.
                28.
                11.
                12.
                13.
                14.
                13.
                18.
                21.
                23.
                13.
                18.
                22.
                26.
                13.
                14.
                17.
                19.
                20.
                20.
                25.
                27.
                16.
                17.
                21.
                24.
                17.
                21.
                22.
                27.
                15.
                17.
                21.
                24.
                21.
                25.
                26.
                31.
                15.
                20.
                21.
                21.
                19.
                17.
                17.
                15.
            |]
        let score = Series.Create(scores, name = "score")
        let ids = CategorySet<int>(Array.init 12 id)
        let child = Series.Create(Array.init scores.Length (fun row -> row / 4), name = "child", categories = ids)
        let term = Series.Create(Array.init scores.Length (fun row -> float (row % 4) - 1.5), name = "term")
        let line = Intercept + Effect term
        let spec = Gaussian(score).On(line + Varying(line, child))

        let growth = Model()
        let beta = growth.Coefficients("beta", spec.Design.Schema, Normal(0., 20.))
        let prior = GaussianGroupPrior.Correlated([| HalfNormal 5.; HalfNormal 2. |], CorrelationPrior.Lkj 2.)
        let children = growth.GroupEffects("child", spec.Varying[0], prior)
        let noise = growth.Parameter("noise", HalfNormal 2.)
        growth.Observe("score", spec, beta, standardDeviation = noise, varying = [| children |])
        let growthFit = growth.Sample(NutsOptions 1598UL, cancellationToken = token)
        let effects = [| "child.intercept.effect"; "child.slope.effect" |]
        let newChildren =
            growth
                .LogLikelihood(growthFit, "score", averageOver = effects, workers = 4, cancellationToken = token)
                .Loo(token)
        Assert.Equal(12, newChildren.Pointwise.Count)
        Assert.InRange(newChildren.Elpd, -112., -108.5)

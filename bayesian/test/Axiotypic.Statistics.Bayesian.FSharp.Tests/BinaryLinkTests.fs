// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.BinaryLinkTests

open System
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling

[<Fact>]
let ``A lookup keeps the complementary log-log predictor on both sides`` () =
    let model =
        bayes {
            let! x = freeParameter "x"
            do! addLogDensity (Functions.LogInverseCloglog x)
            let miss = 1. - Functions.InverseCloglog x
            let rows = Functions.Gather(miss, ReadOnlySpan [| 0 |])
            do! observeSuccesses "miss" (Binomial(rows)) (Response.Binomial([| 1 |], 1))
        }
        |> build

    // One success and one failure. At -1000 the log probability of success rounds to x.
    let left, leftSlope = evaluate model [| -1000. |]
    Assert.Equal(-1000., left)
    Assert.Equal(1., leftSlope[0])
    let right, rightSlope = evaluate model [| 4. |]
    Assert.Equal(-exp 4., right, 1e-12)
    Assert.Equal(-exp 4., rightSlope[0], 1e-12)

[<Theory>]
[<InlineData("logit")>]
[<InlineData("probit")>]
[<InlineData("cloglog")>]
[<Trait("Tier", "Slow")>]
let ``Two groups recover their exact beta posteriors and paired inverse responses`` (link: string) =
    let model = Model()
    // Express the Beta(4,4) and Beta(4,1) priors of C40 on the two predictors, including the Jacobian.
    let inverse, logDerivative, quarter =
        match link with
        | "logit" -> Functions.Logistic, (fun x -> Functions.LogLogistic x + Functions.LogLogistic(-x)), -log 3.
        | "probit" -> Functions.Phi, (fun (x: Expr) -> -0.5 * x * x), NormalDistribution.Standard.Quantile 0.25
        | _ -> Functions.InverseCloglog, (fun x -> x - Functions.Exp x), log (-log 0.75)

    let profile name failures =
        let x = model.FreeParameter(name)
        let p = inverse x
        model.AddLogDensity(3. * Functions.Log p + (failures: float) * Functions.Log(1. - p) + logDerivative x)
        x

    let first = profile "first" 3.
    let second = profile "second" 0.
    let p = model.Deterministic("p", inverse (Functions.Concat(first, second)))
    model.Observe("counts", Binomial(p), Response.Binomial([| 7; 9 |], 12))
    model.Deterministic("ld25", (quarter - first) / (second - first)) |> ignore
    let options = NutsOptions(1065UL, Chains = 4, Warmup = 750, Draws = 2500, TargetAcceptance = 0.95)
    let fit = model.Sample(options, cancellationToken = TestContext.Current.CancellationToken)
    Assert.Equal(0, fit.Divergences)
    for i, expected in [ 0, 11. / 20.; 1, 13. / 17. ] do
        let estimate = fit["p"].Summary i
        Assert.True(estimate.EffectiveSampleSize > 500.)
        Assert.InRange((estimate.Mean - expected) / estimate.MonteCarloStandardError, -6., 6.)

    let median = fit["ld25"].QuantilePrecision 0.5
    Assert.False(median.Failure.HasValue)
    Assert.True(median.MonteCarloStandardError > 0.)
    for chain in 0 .. fit.Chains - 1 do
        let draw = fit.GetDraw(chain, 0)
        let x = draw["first"] + draw["ld25"] * (draw["second"] - draw["first"])
        Assert.Equal(quarter, x, 1e-12)

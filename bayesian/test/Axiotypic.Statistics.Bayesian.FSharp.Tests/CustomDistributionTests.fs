// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.CustomDistributionTests

open System
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Distributions

let private gaussian (mu: Expr) (sd: Expr) =
    CustomDistribution(
        "My normal",
        DistributionSupport.Real,
        [| mu; sd |],
        (fun x p ->
            let z = (x - p[0]) / p[1]
            -0.5 * z * z - Functions.Log(p[1]) - (0.5 * log (2. * Math.PI))),
        draw = (fun p rng -> Math.FusedMultiplyAdd(p[1], NormalDistribution.Standard.Sample(rng), p[0])),
        mean = mu
    )

[<Fact>]
let ``A caller's normal gives the same density, gradient, draws and LOO`` () =
    let make (normal: Expr -> Expr -> RealDistribution) =
        bayes {
            let! mu = parameter "mu" (normal (Expr.FromDouble 1.) (Expr.FromDouble 2.))
            let response = normal mu (Expr.FromDouble 0.75)
            do! scope "sensor" (observeValues "y" response [| 0.2; -0.3; 0.9 |])
            do! outcomeValues "next" response 2
        }
        |> build

    let check (model: Model) =
        let gradient = Array.zeroCreate<float> 1
        let value = model.Compile().Evaluate(ReadOnlySpan [| -0.2 |], Span gradient)
        let draws = model.SamplePrior(40, 81UL)
        let future = model.Simulate(draws, 82UL)
        let means = model.PredictExpectedResponse(draws)
        Assert.Equal<float>(draws["mu"].Draws(), means["next"].Draws(1))
        let fit = model.Sample(NutsOptions(83UL, Chains = 1, Warmup = 60, Draws = 80))
        let rows = model.LogLikelihood(fit, "sensor.y")
        let terms = Array.zeroCreate<float>(fit.Draws * 3)
        rows.AsTensorSpan().FlattenTo(Span terms)
        value, gradient[0], draws["mu"].Draws(), future["next"].Draws(1), fit["mu"].Draws(), terms, rows.Loo().Elpd

    let expected = make (fun mu sd -> Normal(mu, sd)) |> check
    let actual = make (fun mu sd -> gaussian mu sd) |> check
    Assert.True((expected = actual))

[<Fact>]
let ``The exponential example uses the generator on the original scale`` () =
    let waitingTime =
        let generator = ExponentialDistribution 1.
        CustomDistribution(
            "Waiting time",
            DistributionSupport.Positive,
            [||],
            (fun x _ -> -x),
            draw = (fun _ rng -> generator.Sample(rng)),
            mean = Expr.FromDouble 1.
        )
    let model =
        bayes {
            let! sd = parameter "sd" waitingTime
            do! observeValues "y" (Normal(0., sd)) [| 0.2; -0.3; 0.9 |]
        }
        |> build
    let prior = model.SamplePrior(20, 88UL)
    Assert.True(prior["sd"].Draws() |> Array.forall (fun x -> x > 0.))

[<Fact>]
let ``An observation without a draw function leaves prior draws available`` () =
    let model =
        bayes {
            let! a = parameter "a" (Normal(0., 1.))
            let unit = CustomDistribution("Unit density", DistributionSupport.Unit, [||], fun _ _ -> Expr.FromDouble 0.)
            do! observeValues "p" unit [| 0.5 |]
            do! observeLogLikelihoods "hit" (Functions.LogLogistic a) LikelihoodKind.Probability [| 1. |]
        }
        |> build
    let prior = model.SamplePrior(4, 84UL)
    let error = Assert.Throws<InvalidOperationException>(fun () -> model.Simulate(prior, 85UL) |> ignore)
    Assert.Contains("Unit density", error.Message)
    let fit = model.Sample(NutsOptions(86UL, Chains = 1, Warmup = 40, Draws = 40))
    Assert.Equal(LikelihoodKind.Probability, model.LogLikelihood(fit, "hit").Kind)

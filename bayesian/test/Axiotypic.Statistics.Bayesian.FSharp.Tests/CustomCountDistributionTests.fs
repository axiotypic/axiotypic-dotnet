// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.CustomCountDistributionTests

open System
open Xunit
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

let private token () = TestContext.Current.CancellationToken

/// Lists every draw of the first row, then those of the next.
let private allDraws (rows: VariableDraws) = Array.init rows.Length (fun row -> rows.Draws row) |> Array.concat

let private zeroInflatedPoisson (idle: Expr) (rate: Expr) =
    CustomCountDistribution(
        "Zero-inflated Poisson",
        [| idle; rate |],
        (fun counts p ->
            let isZero = counts.Counts.ToArray() |> Array.map (fun count -> if count = 0 then 1. else 0.)
            let noWork = Log p[0] + Log(Expr.Constant isZero)
            let work = Log(1. - p[0]) + Poisson(p[1]).LogProbabilities(counts)
            LogAddExp(noWork, work)),
        draw = (fun p rng -> if rng.NextDouble() < p[0] then 0 else PoissonDistribution(p[1]).Sample rng),
        mean = (1. - idle) * rate
    )

[<Fact>]
let ``A caller's Poisson gives the same density, gradient, simulated counts and LOO`` () =
    let copy (rate: Expr) =
        CustomCountDistribution(
            "My Poisson",
            [| rate |],
            (fun counts p -> Poisson(p[0]).LogProbabilities(counts)),
            draw = (fun p rng -> PoissonDistribution(p[0]).Sample rng),
            mean = rate
        )

    let make (poisson: Expr -> CountDistribution) =
        bayes {
            let! rate = parameter "rate" (Gamma(2., 1.))
            do! scope "desk" (observeCounts "calls" (poisson rate) (Response.Poisson [| 2; 0; 5 |]))
            do! outcomeCounts "next" (poisson rate) 2
        }
        |> build

    let check (model: Model) =
        let draws = model.SamplePrior(40, 81UL, token ())
        let future = model.Simulate(draws, 82UL, token ())
        let means = model.PredictExpectedResponse(draws, token ())
        let options = NutsOptions(83UL, Chains = 1, Warmup = 60, Draws = 80)
        let fit = model.Sample(options, cancellationToken = token ())
        let rows = model.LogLikelihood(fit, "desk.calls", token ())
        let terms = Array.zeroCreate<float>(fit.Draws * 3)
        rows.AsTensorSpan().FlattenTo(Span terms)

        {|
            Density = evaluate model [| 0.4 |]
            Simulated = allDraws future["desk.calls"], allDraws future["next"]
            Means = allDraws means["next"]
            Fit = fit["rate"].Draws()
            Terms = terms
            Elpd = rows.Loo(token ()).Elpd
        |}

    let expected = make (fun rate -> Poisson rate) |> check
    let actual = make (fun rate -> copy rate) |> check
    Assert.True((expected = actual))

[<Fact>]
let ``The zero-inflated example matches a hand calculation and simulates counts`` () =
    let model =
        bayes {
            let! idle = freeParameter "idle"
            let! rate = freeParameter "rate"
            do! observeCounts "y" (zeroInflatedPoisson idle rate) (Response.Poisson [| 0; 3 |])
        }
        |> build
    // At 1/4 and 2, P(0) = 1/4 + 3/4 exp(-2) and P(3) = 3/4 exp(-2) 2³ / 3! = exp(-2).
    let density, _ = evaluate model [| 0.25; 2. |]
    Assert.Equal(log (0.25 + 0.75 * exp -2.) - 2., density, 1e-13)

    let fitted =
        bayes {
            let! idle = parameter "idle" (Beta(2., 6.))
            let! rate = parameter "rate" (Exponential 1.)
            do! observeCounts "y" (zeroInflatedPoisson idle rate) (Response.Poisson [| 0; 0; 1; 0; 2; 0; 3; 0; 1; 0 |])
        }
        |> build
    let fit = fitted.Sample(NutsOptions(12UL, Chains = 1, Warmup = 60, Draws = 40), cancellationToken = token ())
    let predictions = fitted.Simulate(fit, 13UL, token ())
    let simulated = allDraws predictions["y"]
    Assert.Equal(400, simulated.Length)
    Assert.True(simulated |> Array.forall (fun count -> count >= 0. && Double.IsInteger count))

[<Fact>]
let ``Errors name the distribution`` () =
    let refused (distribution: CountDistribution) =
        let step = observeCounts "y" distribution (Response.Poisson [| 0; 2 |])
        let error = Assert.Throws<ArgumentException>(fun () -> build (bayes { do! step }) |> ignore)
        Assert.Contains("'Mine'", error.Message)

    refused (CustomCountDistribution("Mine", [||], (fun _ _ -> Expr.Zero)))
    let foreign = Model().FreeParameter "other"
    refused (CustomCountDistribution("Mine", [||], (fun counts _ -> Poisson(foreign).LogProbabilities counts)))

    let noDraw = CustomCountDistribution("Mine", [||], (fun counts _ -> Poisson(2.).LogProbabilities counts))
    let ranges = observeCountRanges "y" noDraw [| CountRange 1; CountRange(0, 4) |]
    let error = Assert.Throws<ArgumentException>(fun () -> build (bayes { do! ranges }) |> ignore)
    Assert.Contains("'Mine'", error.Message)

    let model =
        bayes {
            let! _ = parameter "x" (Normal(0., 1.))
            do! outcomeCounts "next" noDraw 1
        }
        |> build
    let prior = model.SamplePrior(2, 84UL, token ())
    let error = Assert.Throws<InvalidOperationException>(fun () -> model.Simulate(prior, 85UL, token ()) |> ignore)
    Assert.Contains("'Mine'", error.Message)
    let error =
        Assert.Throws<InvalidOperationException>(fun () -> model.PredictExpectedResponse(prior, token ()) |> ignore)
    Assert.Contains("'Mine'", error.Message)

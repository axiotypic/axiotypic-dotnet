// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Bayesian.FSharp.Tests.CustomDistributionTests

open System
open Xunit
open Axiotypic.Modeling
open Axiotypic.Numerics
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp

let private number = Expr.FromDouble

let private observed = [| 0.35; 0.8; 0.12; 0.61 |]

let private gaussian (mean: Expr) (sd: Expr) (x: Expr) =
    let z = (x - mean) / sd
    number -0.5 * (z * z) - Functions.Log sd - number (0.5 * log (2. * Math.PI))

let private normalCopy (mean: Expr) (sd: Expr) =
    CustomDistribution(
        "Normal",
        Support.Real,
        [| mean; sd |],
        gaussian mean sd,
        (fun inputs rng -> Math.FusedMultiplyAdd(inputs[1], NormalDistribution.Standard.Sample rng, inputs[0])),
        mean
    )

let private halfNormalCopy (scale: Expr) =
    CustomDistribution(
        "HalfNormal",
        Support.NonNegative,
        [| scale |],
        (fun x -> gaussian (number 0.) scale x + number (log 2.)),
        (fun inputs rng -> inputs[0] * abs (NormalDistribution.Standard.Sample rng))
    )

let private declare (normal: Expr -> Expr -> RealDistribution) (halfNormal: Expr -> RealDistribution) =
    bayes {
        let! spread = parameter "spread" (halfNormal (number 1.))
        let! center = parameter "center" (normal (number 0.) (number 2.))
        do! observeValues "y" (normal center spread) observed
    }
    |> build

[<Fact>]
let ``a copy gives the same density, gradient, draws and score as the original`` () =
    let token = TestContext.Current.CancellationToken
    let original = declare (fun mean sd -> Normal(mean, sd)) (fun scale -> HalfNormal scale)
    let copy = declare (fun mean sd -> normalCopy mean sd) (fun scale -> halfNormalCopy scale)

    let first, second = original.Compile(), copy.Compile()
    let expected: float array = Array.zeroCreate 2
    let actual: float array = Array.zeroCreate 2
    for u in -2.0 .. 0.4..2.0 do
        let position = [| u; 0.3 - u |]
        Assert.Equal(
            first.Evaluate(ReadOnlySpan position, Span expected),
            second.Evaluate(ReadOnlySpan position, Span actual),
            12
        )
        Assert.Equal(expected[0], actual[0], 12)
        Assert.Equal(expected[1], actual[1], 12)

    let priors = original.SamplePrior(200, 5UL, token)
    let copies = copy.SamplePrior(200, 5UL, token)
    Assert.Equal<float>(priors["spread"].Draws(), copies["spread"].Draws())
    Assert.Equal<float>(priors["center"].Draws(), copies["center"].Draws())
    let outcomes = original.Simulate(priors, 6UL, token)
    let simulated = copy.Simulate(copies, 6UL, token)
    Assert.Equal<float>(outcomes["y"].Draws(2), simulated["y"].Draws(2))

    // The copy adds the constant of the half-normal prior to each term and not to their sum, which rounds differently. A
    // fit of the same data with the same prior therefore needs the original prior to give the same bits.
    let fit normal =
        let model =
            bayes {
                let! spread = parameter "spread" (HalfNormal 1.)
                let! center = parameter "center" (normal (number 0.) (number 2.))
                do! observeValues "y" (normal center spread) observed
            }
            |> build
        let posterior = model.Sample(NutsOptions(8UL, Chains = 2, Warmup = 100, Draws = 100), cancellationToken = token)
        model.LogLikelihood(posterior, "y", token).Loo(token)
    let score = fit (fun mean sd -> Normal(mean, sd) :> RealDistribution)
    let copied = fit (fun mean sd -> normalCopy mean sd :> RealDistribution)
    Assert.Equal<PointwiseScore>(score.Pointwise, copied.Pointwise)

// The core README and the F# README have this distribution.
let private gumbel (location: Expr) (scale: Expr) =
    CustomDistribution(
        "Gumbel",
        Support.Real,
        [| location; scale |],
        (fun x ->
            let z = (x - location) / scale
            -z - Functions.Exp(-z) - Functions.Log scale),
        (fun inputs rng -> inputs[0] - inputs[1] * log (-(log (rng.NextDouble())))),
        location + number 0.5772156649 * scale
    )

[<Fact>]
let ``a program fits, predicts and checks a distribution of its own`` () =
    let token = TestContext.Current.CancellationToken
    (gumbel (number 3.) (number 0.5)).CheckDraws(seed = 1UL)

    let levels = [| 3.1; 2.8; 3.9; 3.3; 2.9; 4.6; 3.2; 3.0; 3.6; 2.7 |]
    let model =
        bayes {
            let! location = parameter "location" (Normal(3., 2.))
            let! scale = parameter "scale" (HalfNormal 1.)
            do! observeValues "level" (gumbel location scale) levels
        }
        |> build
    let fit = model.Sample(NutsOptions(3UL, Chains = 2, Warmup = 200, Draws = 500), cancellationToken = token)
    Assert.InRange(fit["location"].Summary().Mean, 2.7, 3.4)
    Assert.Equal(10, model.LogLikelihood(fit, "level", token).Loo(token).Pointwise.Count)
    let simulated = model.Simulate(fit, 4UL, token)
    Assert.Equal(500, simulated["level"].DrawsPerChain)

[<Fact>]
let ``a density without a draw function fails by name when draws are needed`` () =
    let token = TestContext.Current.CancellationToken
    let silent = CustomDistribution("Silent", Support.Real, [||], gaussian (number 0.) (number 1.))
    let model = bayes { let! _ = parameter "x" silent in return () } |> build
    model.Sample(NutsOptions(3UL, Chains = 1, Warmup = 50, Draws = 5), cancellationToken = token) |> ignore
    let error = Assert.Throws<InvalidOperationException>(fun () -> model.SamplePrior(1, 1UL, token) |> ignore)
    Assert.Contains("'Silent' of 'x' has no way to draw", error.Message)

[<Fact>]
let ``a mixture of two distributions has a term for each value`` () =
    let token = TestContext.Current.CancellationToken
    let mixture (share: Expr) (low: Expr) (high: Expr) =
        CustomDistribution(
            "Mixture",
            Support.Real,
            [| share; low; high |],
            (fun x ->
                Functions.LogAddExp(
                    Functions.Log share + Normal(low, number 0.5).LogDensity x,
                    Functions.Log(number 1. - share) + Normal(high, number 0.5).LogDensity x
                )),
            (fun inputs rng ->
                let center = if rng.NextDouble() < inputs[0] then inputs[1] else inputs[2]
                NormalDistribution(center, 0.5).Sample rng)
        )
    (mixture (number 0.3) (number -1.) (number 2.)).CheckDraws(seed = 2UL)
    let model =
        bayes {
            let! share = parameter "share" (Beta(2., 2.))
            do! observeValues "y" (mixture share (number 0.) (number 3.)) [| 0.1; 2.7; 3.4 |]
        }
        |> build
    let fit = model.Sample(NutsOptions(3UL, Chains = 1, Warmup = 50, Draws = 20), cancellationToken = token)
    let terms = model.LogLikelihood(fit, "y", token).AsTensorSpan()
    let share = fit["share"].Draws().[7]
    let bell x mean = exp (-2. * (x - mean) * (x - mean)) / (0.5 * sqrt (2. * Math.PI))
    let expected = log (share * bell 2.7 0. + (1. - share) * bell 2.7 3.)
    let struct (chain, draw, row) = struct (0n, 7n, 1n)
    Assert.Equal(expected, terms[[| chain; draw; row |]], 11)

[<Fact>]
let ``the density accepts an array, a span and an expression`` () =
    let token = TestContext.Current.CancellationToken
    let model = Model()
    let center = model.Parameter("center", Normal(0., 1.))
    let distribution = gumbel center (number 2.)
    let fromArray = distribution.LogDensity observed
    let fromSpan = distribution.LogDensity(ReadOnlySpan<float>(observed, 0, 4))
    let fromExpression = distribution.LogDensity(Expr.Constant observed)
    for name, terms in [ "array", fromArray; "span", fromSpan; "expression", fromExpression ] do
        model.Deterministic(name, terms) |> ignore
    let draws = model.SamplePrior(5, 1UL, token)
    Assert.Equal<float>(draws["array"].Draws(3), draws["span"].Draws(3))
    Assert.Equal<float>(draws["array"].Draws(3), draws["expression"].Draws(3))

// The core README has this model.
[<Fact>]
let ``log likelihoods of counts give prior draws and a score`` () =
    let token = TestContext.Current.CancellationToken
    let caught = [| 0; 3; 0; 2; 5; 0; 0; 1; 4; 0; 2; 0; 3; 0; 6; 0; 1; 0; 2; 0 |]
    let response = Response.Poisson(ReadOnlySpan<int> caught)
    let logFactorials = Expr.Constant(Array.init caught.Length response.LogFactorial)
    let isZero = Expr.Constant(caught |> Array.map (fun count -> if count = 0 then 1. else 0.))
    let lake =
        bayes {
            let! idle = parameter "idle" (Beta(2., 2.))
            let! logRate = parameter "logRate" (Normal(0., 1.))
            let fished =
                Functions.Log(number 1. - idle) + Expr.Constant(Array.map float caught) * logRate
                - Functions.Exp logRate
                - logFactorials
            let terms = Functions.LogAddExp(Functions.Log(idle * isZero), fished)
            do! observeLogLikelihoods "fish" terms LikelihoodKind.Probability caught
        }
        |> build
    Assert.Equal(20, lake.SamplePrior(20, 1UL, token).Draws)
    let fit = lake.Sample(NutsOptions(12UL, Chains = 1, Warmup = 100, Draws = 50), cancellationToken = token)
    let likelihood = lake.LogLikelihood(fit, "fish", token)
    let idle, rate = fit["idle"].Draws().[9], exp (fit["logRate"].Draws().[9])
    // The first group caught nothing and the second caught three.
    let terms = likelihood.AsTensorSpan()
    Assert.Equal(log (idle + (1. - idle) * exp -rate), terms[[| 0n; 9n; 0n |]], 11)
    Assert.Equal(log ((1. - idle) * exp -rate * rate ** 3. / 6.), terms[[| 0n; 9n; 1n |]], 11)

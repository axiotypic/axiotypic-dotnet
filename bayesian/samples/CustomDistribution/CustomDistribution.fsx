#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// A sensor reads a reference temperature twelve times. How much of its error is systematic?
open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content
open Axiotypic.Statistics.Distributions

// Each input can vary by row. The density and generator receive them in the same order.
let gaussian (mu: Expr) (sd: Expr) =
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

// An exponential prior of rate 1 for the noise SD. The model adds the log Jacobian for positive values.
let noisePrior =
    let generator = ExponentialDistribution 1.
    CustomDistribution(
        "My exponential",
        DistributionSupport.Positive,
        [||],
        (fun x _ -> -x),
        draw = (fun _ rng -> generator.Sample(rng)),
        mean = Expr.FromDouble 1.
    )

// Synthetic errors in degrees, each reading minus the reference temperature.
let errors = [| -0.5; 0.; 0.25; 0.5; 0.75; 1.; 1.; 1.25; 1.5; 1.75; 2.; 2.5 |]
let model =
    bayes {
        let! bias = parameter "bias" (gaussian (Expr.FromDouble 0.) (Expr.FromDouble 2.))
        let! noise = parameter "noise" noisePrior
        let error = gaussian bias noise
        do! observeValues "errors" error errors
        do! outcomeValues "next" error 1
    }
    |> build

let prior = model.SamplePrior(20_000, seed = 1UL)
let fit = model.Sample(NutsOptions(2UL, Chains = 4, Warmup = 500, Draws = 1000))
let highest = fit.Summary() |> Seq.map _.RankNormalizedRHat |> Seq.max

// The expected error is the bias. A single future reading also has measurement noise.
let expected = model.PredictExpectedResponse(fit).["next"].Summary()
let simulated = model.Simulate(fit, seed = 3UL).["next"].Summary()

// Keep every normalizing constant in gaussian so that each held-out reading gets its full log density.
let loo = model.LogLikelihood(fit, "errors").Loo()

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"{fit.Divergences} divergences, highest rank-normalized R-hat {highest:F3}"
    page.WriteTable(
        [ "Prior", prior["noise"].Summary(); "Posterior", fit["noise"].Summary() ],
        ContentColumn("Stage", fun (stage, _) -> stage),
        ContentColumn("Mean noise SD", (fun (_, row) -> row.Mean), Format = "F4")
    )
    page.WriteTable(
        [ "Expected", expected; "Simulated", simulated ],
        ContentColumn("Prediction", fun (label, _) -> label),
        ContentColumn("Mean", (fun (_, row) -> row.Mean), Format = "F4"),
        ContentColumn("SD", (fun (_, row) -> row.StandardDeviation), Format = "F4")
    )
    page.WriteTable(
        loo.Pointwise,
        ContentColumn("Reading", fun row -> box (row.Unit + 1)),
        ContentColumn("Error", (fun row -> errors[row.Unit]), Format = "F2"),
        ContentColumn("LOO log score", _.Elpd, Format = "F4")
    )
    page.WriteLineFormat $"Total LOO log score: {loo.Elpd:F4}"
    page.WriteLineFormat $"Warnings: {loo.WarningCount}"

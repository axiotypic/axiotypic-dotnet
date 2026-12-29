#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content

let x = [| -2.; -1.; 0.; 1.; 2.; 3. |]
let noise = [| 1.; 1.; 1.; 1.; 1.; 0.35 |]
let keys = [| "a"; "b"; "c"; "d"; "e"; "f" |]
let options seed = NutsOptions(seed, Chains = 4, Warmup = 500, Draws = 2000)

let law (intercept: Expr) (predictors: float array) (sd: float array) (center: float) =
    let mean = intercept + 0.5 * (Expr.Constant(ReadOnlySpan predictors) - center)
    Normal(mean, Expr.Constant(ReadOnlySpan sd))

// Build the training and prediction laws from the same training center and parameter.
let rebuild (split: RefitSplit) =
    let train = split.Training x
    let center = Array.average train
    let model = Model()
    let intercept = model.Parameter("intercept", Normal(0., 1.))
    let training = law intercept train (split.Training noise) center
    let heldOut = law intercept (split.HeldOut x) (split.HeldOut noise) center
    split.Prepare(model, training, heldOut)

let run (page: ContentWriter) last =
    let model =
        bayes {
            let! intercept = parameter "intercept" (Normal(0., 1.))
            do! observeValues "y" (law intercept x noise (Array.average x)) [| -1.; -0.5; 0.; 0.5; 1.; last |]
        }
        |> build
    model.IdentifyObservations(ObservationTarget("y", ReadOnlySpan keys, "measurement", "known x"))
    let fit = model.Sample(options 7140UL)
    let original = fit.CheckSampling()
    if not original.Passed then
        page.Write original
        failwith "Check the original fit before interpreting its scores."

    let loo = model.LogLikelihood(fit, "y").Loo()
    let report = loo.RefitFlagged(options 7150UL, rebuild, workers = 2)
    page.WriteHeading(1, page.Options.Format $"Response {last:F2}")
    page.WriteLineFormat $"Warnings: {loo.WarningCount}. Unresolved: {report.Score.WarningCount}."
    page.WriteTable(
        report.Attempts,
        ContentColumn("Row", fun attempt -> keys[attempt.Original.Unit]),
        ContentColumn("Seed", fun attempt -> attempt.Options.Seed),
        ContentColumn("Status", _.Status),
        ContentColumn("Pareto k", (fun attempt -> attempt.Original.ParetoK), Format = "F3"),
        ContentColumn("Original", (fun attempt -> attempt.Original.Elpd), Format = "F5"),
        ContentColumn("Replacement", _.Elpd, Format = "F5")
    )
    for attempt in report.Attempts do
        match attempt.Failure with
        | null -> ()
        | failure -> page.WriteLine(failure.GetType().Name)
        match attempt.Check with
        | null -> ()
        | check -> page.Write check

do
    use page = new ConsoleContentWriter(Console.Out)
    run page 2.25
    run page 2.5

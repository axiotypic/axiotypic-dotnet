#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Globalization
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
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

let run last =
    let model =
        bayes {
            let! intercept = parameter "intercept" (Normal(0., 1.))
            do! observeValues "y" (law intercept x noise (Array.average x)) [| -1.; -0.5; 0.; 0.5; 1.; last |]
        }
        |> build
    model.IdentifyObservations(ObservationTarget("y", ReadOnlySpan keys, "measurement", "known x"))
    let fit = model.Sample(options 7140UL)
    if not (fit.CheckSampling().Passed) then failwith "Check the original fit before interpreting its scores."

    let loo = model.LogLikelihood(fit, "y").Loo()
    let report = loo.RefitFlagged(options 7150UL, rebuild, workers = 2)
    printfn "Response | %.2f | warnings %d | unresolved %d" last loo.WarningCount report.Score.WarningCount
    for attempt in report.Attempts do
        let original = attempt.Original
        let replacement = if attempt.Elpd.HasValue then sprintf "%.5f" attempt.Elpd.Value else ""
        printfn
            "Refit | %s | %d | %O | k %.3f | original %.5f | replacement %s"
            keys[original.Unit]
            attempt.Options.Seed
            attempt.Status
            original.ParetoK.Value
            original.Elpd
            replacement
        match attempt.Failure with
        | null -> ()
        | failure -> printfn "%s" (failure.GetType().Name)
        match attempt.Check with
        | null -> ()
        | check ->
            check.Findings |> Seq.iter (printfn "%O")
            check.Unavailable |> Seq.iter (printfn "%O")

run 2.25
run 2.5

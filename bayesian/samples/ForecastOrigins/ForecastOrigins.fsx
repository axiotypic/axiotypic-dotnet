#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Collections.Generic
open System.Globalization
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let options = NutsOptions(72200UL, Chains = 4, Warmup = 500, Draws = 2000)
let time = [| 0. .. 10. |]
let keys = Array.init 11 (fun i -> $"week{i + 1}")

let law (intercept: Expr) (rows: float array) (center: float) =
    let mean = intercept + 0.2 * (Expr.Constant(ReadOnlySpan rows) - center)
    Normal(mean, 1.)

let run label ninth full =
    let y = [| -0.3; 0.4; 1.2; 0.2; 0.7; 1.2; 1.2; 1.5; ninth; 1.8; 2.1 |]
    let model = Model()
    let intercept = model.Parameter("intercept", Normal(0., 1.))
    model.Observe("y", law intercept time 0., ReadOnlySpan y)
    model.IdentifyObservations(
        ObservationTarget("y", ReadOnlySpan keys, "reading", "previous weeks and calendar time", "two weeks")
    )
    let centers = Dictionary<int, float>()

    let rebuild (split: ValidationSplit) =
        let history = split.Training time
        let center = Array.average history
        centers.Add(split.Fold, center)
        let training = Model()
        let mean = training.Parameter("intercept", Normal(0., 1.))
        split.Prepare(training, law mean history center, law mean (split.HeldOut time) center)

    let report =
        model.ValidateForecasts(
            "y",
            2,
            4,
            options,
            rebuild,
            refitEveryOrigin = full,
            minimumEffectiveSampleSize = 4480.
        )

    for attempt in report.Attempts do
        let methodName =
            if attempt.IsReplacement then "refit"
            elif attempt.UsedApproximation then "weighted"
            else "fit"
        match attempt.Predictions with
        | null ->
            raise (
                InvalidOperationException($"Forecast at {attempt.Origin} ended with {attempt.Status}.", attempt.Failure)
            )
        | means ->
            printfn
                "%s | %s | %d | %.1f | %s | %.6f | %.6f | %.6f"
                label
                attempt.Origin
                attempt.TrainingCutoff
                centers[attempt.TrainingCutoff]
                methodName
                means[0]
                means[1]
                attempt.Elpd.Value

run "original" 3.4 false
run "full" 3.4 true
run "changed" 4.0 false

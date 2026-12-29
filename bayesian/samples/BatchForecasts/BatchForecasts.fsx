#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Globalization
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let trials = [| 10; 12; 10; 8; 10; 12; 10; 12; 9; 14; 14 |]
let keys = Array.init trials.Length (fun i -> $"batch{i + 1}")
let cutoffs = [| 4; 5; 8 |]
let options = NutsOptions(72220UL, Chains = 4, Warmup = 500, Draws = 2000)

let run label seventh full =
    let passes = [| 4; 5; 6; 5; 5; 8; seventh; 10; 6; 9; 1 |]
    let model = Model()
    let p = model.Parameter("p", Beta(2., 2.))
    let counts = Response.Binomial(ReadOnlySpan<int> passes, ReadOnlySpan<int> trials)
    model.Observe("passes", Binomial(p), counts)
    model.IdentifyObservations(
        ObservationTarget("passes", ReadOnlySpan keys, "count", "past batches and planned sizes", "two batches")
    )

    // The schedule ends at batch 10 even though batch 11 has arrived.
    let report =
        model.ValidateForecastsAt(
            "passes",
            2,
            ReadOnlySpan cutoffs,
            options,
            refitEveryOrigin = full,
            minimumEffectiveSampleSize = 6400.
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
                "%s | %s | %s | %s | %s | %.6f | %.6f | %.6f"
                label
                attempt.Origin
                attempt.Keys[0]
                attempt.Keys[1]
                methodName
                means[0]
                means[1]
                attempt.Elpd.Value

run "original" 8 false
run "full" 8 true
run "changed" 6 false

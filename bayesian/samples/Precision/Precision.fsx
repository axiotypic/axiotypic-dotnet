#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

// Three measurements with known standard deviation 1. The posterior for the signal is Normal(0.75, 0.5).
let model =
    bayes {
        let! signal = parameter "signal" (Normal(0., 1.))
        do! observeValues "reading" (Normal(signal, 1.)) [| 0.5; 1.; 1.5 |]
    }
    |> build

let fit = model.Sample(NutsOptions(720UL, Chains = 4, Warmup = 500, Draws = 1000))
let x = fit.Quantities |> Seq.exactlyOne

// Check the sampler separately. Each tolerance is in the units of the reported number.
// A run with no exceedances leaves the precision of the last probability unknown.
let rows =
    [
        "P(signal > 1)", x.ProbabilityPrecision(fun value -> value > 1.), 0.02
        "Median", x.QuantilePrecision 0.5, 0.02
        "95th percentile", x.QuantilePrecision 0.95, 0.01
        "Standard deviation", x.StandardDeviationPrecision(), 0.01
        "P(signal > 5)", x.ProbabilityPrecision(fun value -> value > 5.), 0.01
    ]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.Write(fit.CheckSampling())
    page.WriteTable(
        rows,
        ContentColumn("Quantity", fun (quantity, _, _) -> quantity),
        ContentColumn("Estimate", (fun (_, result, _) -> result.Estimate), Format = "F4"),
        ContentColumn("ESS", (fun (_, result, _) -> result.EffectiveSampleSize), Format = "F0"),
        ContentColumn("MCSE", (fun (_, result, _) -> result.MonteCarloStandardError), Format = "F4"),
        ContentColumn("Tolerance", (fun (_, _, tolerance) -> tolerance), Format = "F2"),
        ContentColumn("Met", fun (_, result, tolerance) -> result.MeetsTolerance tolerance),
        ContentColumn("Failure", fun (_, result, _) -> result.Failure)
    )

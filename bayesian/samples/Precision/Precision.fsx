#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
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

let report name (result: MonteCarloPrecision) tolerance =
    let met = result.MeetsTolerance tolerance
    let estimate = result.Estimate
    let size = result.EffectiveSampleSize
    let error = result.MonteCarloStandardError
    match Option.ofNullable result.Failure with
    | Some reason ->
        Console.WriteLine(FormattableString.Invariant $"{name} | {estimate:F4} | - | {reason} | {tolerance:F2} | {met}")
    | None ->
        Console.WriteLine(
            FormattableString.Invariant $"{name} | {estimate:F4} | {size:F0} | {error:F4} | {tolerance:F2} | {met}"
        )

// Check the sampler separately. Each tolerance is in the units of the reported number.
Console.WriteLine($"Sampling checks passed: {fit.CheckSampling().Passed}")
Console.WriteLine("Quantity | Estimate | ESS | MCSE | Tolerance | Met")
report "P(signal > 1)" (x.ProbabilityPrecision(fun value -> value > 1.)) 0.02
report "Median" (x.QuantilePrecision 0.5) 0.02
report "95th percentile" (x.QuantilePrecision 0.95) 0.01
report "Standard deviation" (x.StandardDeviationPrecision()) 0.01

// A run with no exceedances leaves the precision of this probability unknown.
report "P(signal > 5)" (x.ProbabilityPrecision(fun value -> value > 5.)) 0.01

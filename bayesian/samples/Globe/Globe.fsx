#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics

// A finger lands on water in six of nine independent tosses of a globe.
let counts = Response.Binomial(ReadOnlySpan<int>([| 6 |]), 9)

let model =
    bayes {
        let! p = parameter "p" (Beta(1., 1.))
        do! observeSuccesses "water" (new Binomial(p)) counts
    }
    |> build

// SamplePrior ignores the observation. Sample uses it.
let prior = model.SamplePrior(20_000, seed = 1UL)
let before = model.Simulate(prior, seed = 2UL).["water"].Draws()
let fit = model.Sample(NutsOptions(3UL, Chains = 4, Draws = 2000))
let water = fit["p"].Summary()
printfn "Divergences %d" fit.Divergences
printfn "R-hat %.3f" water.RankNormalizedRHat
printfn "Bulk ESS %.0f" water.BulkEffectiveSampleSize
printfn "Mean probability of water %.4f" water.Mean

// Each draw gives an expected count of 9p. Simulating nine new tosses adds variation.
let expected = model.PredictExpectedResponse(fit).["water"].Draws()
let after = model.Simulate(fit, seed = 4UL).["water"].Draws()

let print label (hits: float array) =
    let values = ReadOnlySpan<float>(hits)
    printfn "%-10s %10.4f %9.4f" label (Stats.Mean<float>(values)) (Stats.Variance<float>(values))

printfn "Hits             Mean  Variance"
print "Prior" before
print "Expected" expected
print "Simulated" after

// Each statistic has its own sampling error. Choose a tolerance before inspecting the estimates.
let tolerance = 0.01

let precision label (result: MonteCarloPrecision) =
    if result.Failure.HasValue then
        printfn "%s unavailable  %O" label result.Failure.Value
    else
        let meets = if result.MeetsTolerance tolerance then "yes" else "no"
        printfn
            "%-14s %8.4f %7.4f %7.0f   %s"
            label
            result.Estimate
            result.MonteCarloStandardError
            result.EffectiveSampleSize
            meets

printfn "Statistic      Estimate    MCSE     ESS   Within %.2f" tolerance
precision "Above 0.5" (fit["p"].ProbabilityPrecision(fun draw -> draw > 0.5))
precision "Median" (fit["p"].QuantilePrecision 0.5)
precision "SD" (fit["p"].StandardDeviationPrecision())

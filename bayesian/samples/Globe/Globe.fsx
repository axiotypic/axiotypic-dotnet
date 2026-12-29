#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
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

// Each draw gives an expected count of 9p. Simulating nine new tosses adds variation.
let expected = model.PredictExpectedResponse(fit).["water"].Draws()
let after = model.Simulate(fit, seed = 4UL).["water"].Draws()

// Each statistic has its own sampling error. Choose a tolerance before inspecting the estimates.
let tolerance = 0.01
let statistics =
    [
        "Above 0.5", fit["p"].ProbabilityPrecision(fun draw -> draw > 0.5)
        "Median", fit["p"].QuantilePrecision 0.5
        "SD", fit["p"].StandardDeviationPrecision()
    ]

let within (result: MonteCarloPrecision) =
    match Option.ofNullable result.Failure with
    | Some reason -> string reason
    | None -> if result.MeetsTolerance tolerance then "yes" else "no"

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Divergences: {fit.Divergences}"
    page.WriteLineFormat $"R-hat: {water.RankNormalizedRHat:F3}"
    page.WriteLineFormat $"Bulk ESS: {water.BulkEffectiveSampleSize:F0}"
    page.WriteLineFormat $"Mean probability of water: {water.Mean:F4}"
    page.WriteTable(
        [ "Prior", before; "Expected", expected; "Simulated", after ],
        ContentColumn("Hits", fun (name, _) -> name),
        ContentColumn("Mean", (fun (_, hits) -> Stats.Mean<float>(ReadOnlySpan<float> hits)), Format = "F4"),
        ContentColumn("Variance", (fun (_, hits) -> Stats.Variance<float>(ReadOnlySpan<float> hits)), Format = "F4")
    )
    page.WriteLineFormat $"Tolerance for the Monte Carlo standard error: {tolerance:F2}"
    page.WriteTable(
        statistics,
        ContentColumn("Statistic", fun (name, _) -> name),
        ContentColumn("Estimate", (fun (_, result) -> result.Estimate), Format = "F4"),
        ContentColumn("MCSE", (fun (_, result) -> result.MonteCarloStandardError), Format = "F4"),
        ContentColumn("ESS", (fun (_, result) -> result.EffectiveSampleSize), Format = "F0"),
        ContentColumn("Within tolerance", fun (_, result) -> within result)
    )

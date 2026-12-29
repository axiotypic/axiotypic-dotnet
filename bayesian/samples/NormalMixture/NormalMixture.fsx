#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content
open type Axiotypic.Statistics.Bayesian.Functions

// Both instruments measure a known zero, with standard deviations of 1 and 5.
let readings = [| 0.1; -0.2; 4. |]
let model =
    bayes {
        let! p = parameter "p" (Beta(1., 1.))
        let precise = Log p + Normal(0., 1.).LogDensities(readings)
        let coarse = Log(1. - p) + Normal(0., 5.).LogDensities(readings)

        // Each reading has its own instrument choice. Combine the alternatives before adding rows.
        let rows = LogAddExp(precise, coarse)
        do! addLogDensity (Sum rows)
        let! _ = deterministic "precise" (Exp(precise - rows))
        return ()
    }
    |> build

let fit = model.Sample(NutsOptions(279UL))
let p = fit["p"].Summary()

// Each mean averages the conditional probability for one reading with the posterior draw weights.
let rows = readings |> Array.mapi (fun i reading -> {| Reading = reading; Precise = fit["precise"].Summary(i).Mean |})

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"{fit.Divergences} divergences, R-hat {p.RankNormalizedRHat:F3}"
    page.WriteLineFormat $"Mean precise fraction: {p.Mean:F4}"
    page.WriteTable(
        rows,
        ContentColumn("Reading", _.Reading, Format = "F1"),
        ContentColumn("Precise", _.Precise, Format = "F6"),
        ContentColumn("Coarse", (fun row -> box (1. - row.Precise)), Format = "F6")
    )

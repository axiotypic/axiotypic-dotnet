#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open System.Text.Json
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content
open type Axiotypic.Statistics.Bayesian.Functions

let data = JsonElement.Parse(File.ReadAllText(Path.Combine(__SOURCE_DIRECTORY__, "coal.json")))
let start = data.GetProperty("firstYear").GetInt32()

// A missing count leaves the year in the list of candidates without adding an observation.
let observed = ResizeArray<int>()
let earlier =
    [|
        for row in data.GetProperty("counts").EnumerateArray() do
            yield observed.Count
            if row.ValueKind <> JsonValueKind.Null then observed.Add(row.GetInt32())
    |]

let counts = Response.Poisson(ReadOnlySpan<int>(observed.ToArray()))
let model =
    bayes {
        let! before = parameter "before" (Exponential(1.))
        let! after = parameter "after" (Exponential(1.))
        let early = Poisson(before).LogProbabilities(counts)
        let late = Poisson(after).LogProbabilities(counts)

        // Start with every row at the late rate. Each step moves one observed row to the early rate.
        let changes = CumulativeSum(Concat(Expr.FromDouble 0., early - late))
        let joint = Sum late + Gather(changes, ReadOnlySpan earlier) - log (float earlier.Length)
        let total = LogSumExp joint
        do! addLogDensity total
        let! _ = deterministic "year" (Exp(joint - total))
        return ()
    }
    |> build

let fit = model.Sample(NutsOptions(279UL))
let before = fit["before"].Summary()
let after = fit["after"].Summary()
let highest = max before.RankNormalizedRHat after.RankNormalizedRHat

// Average each conditional probability with the draw weights, then take moments across years.
let years = fit["year"].Summaries() |> Seq.mapi (fun i row -> start + i, row.Mean) |> Seq.toArray
let mean = years |> Array.sumBy (fun (year, p) -> float year * p)
let sd = years |> Array.sumBy (fun (year, p) -> p * (float year - mean) ** 2.) |> sqrt

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"{fit.Divergences} divergences, highest R-hat {highest:F3}"
    page.WriteTable(
        [ "Before", before.Mean; "After", after.Mean ],
        ContentColumn("Period", fun (period, _) -> period),
        ContentColumn("Mean rate", (fun (_, rate) -> rate), Format = "F4")
    )
    page.WriteLineFormat $"Mean change year: {mean:F3}"
    page.WriteLineFormat $"Standard deviation in years: {sd:F3}"
    page.WriteTable(
        years |> Seq.sortByDescending snd |> Seq.take 5,
        ContentColumn("Year", fun (year, _) -> year),
        ContentColumn("Probability", (fun (_, p) -> p), Format = "F6")
    )

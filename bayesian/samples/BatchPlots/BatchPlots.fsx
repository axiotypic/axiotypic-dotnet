#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../Gallery/BuildPlot.fs"

#I "../bin"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Content.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.Statistics.dll"
#r "Axiotypic.Statistics.Modeling.dll"
#r "Axiotypic.Statistics.Bayesian.dll"
#r "Axiotypic.Drawing.dll"
#r "Axiotypic.Typography.dll"
#r "Axiotypic.Plot.dll"
#r "Axiotypic.Statistics.Bayesian.Plot.dll"

open System
open System.Globalization
open System.IO
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Plot
open Axiotypic.Drawing
open Axiotypic.Statistics.Modeling
open Axiotypic.Plot

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let directory = fsi.CommandLineArgs |> Array.tryItem 1 |> Option.defaultValue "artifacts/batches"
Directory.CreateDirectory directory |> ignore

// Repeat only the two candidate fits from Workflow.fsx, with the same data, priors and seeds.
let batches =
    File.ReadAllLines(Path.Combine(__SOURCE_DIRECTORY__, "..", "Workflow", "Batches.csv"))
    |> Array.skip 1
    |> Array.map (fun line -> line.Split ',')
let keys = batches |> Array.map (fun row -> row[0])
let successes = batches |> Array.map (fun row -> int row[1])
let trials = batches |> Array.map (fun row -> int row[2])
let counts = Response.Binomial(ReadOnlySpan<int> successes, ReadOnlySpan<int> trials)
let predictor = Array.zip keys (Array.map float successes) |> readOnlyDict

let draw assignment column =
    let target =
        ObservationTarget("y", ReadOnlySpan keys, "successes per batch", $"known process with {assignment} labels")
    let labels = batches |> Array.map (fun row -> row[0], row[column]) |> readOnlyDict
    let groups = keys |> Array.map (fun key -> if labels[key] = "A" then 0 else 1)
    let varying = Model()
    let mean = varying.Parameter("mean", Beta(2., 2.))
    let size = varying.Parameter("size", LogNormal(1., 1.))
    varying.Observe("y", BetaBinomial.FromMeanAndConcentration(mean, size), counts)
    let separate = Model()
    let a = separate.Parameter("a", Beta(2., 2.))
    let b = separate.Parameter("b", Beta(2., 2.))
    separate.Deterministic("difference", 10. * (b - a)) |> ignore
    separate.Observe("y", Binomial(Functions.Gather(Functions.Concat(a, b), ReadOnlySpan<int> groups)), counts)

    let score (model: Model) seed =
        model.IdentifyObservations target
        let fit = model.Sample(NutsOptions(seed, Chains = 4, Warmup = 500, Draws = 2000, TargetAcceptance = 0.8))
        if not (fit.CheckSampling().Passed) then failwith "Check sampling before comparing the models."
        model.LogLikelihood(fit, "y").Loo()

    let comparison = ModelComparison.Compare(score varying 22UL, score separate 32UL)
    let rows = comparison.ByUnit<float> predictor
    let path = Path.Combine(directory, assignment)
    let diagnostic (k: Nullable<float>) = if k.HasValue then k.Value.ToString("R", CultureInfo.InvariantCulture) else ""
    do
        use table = File.CreateText(path + ".csv")
        table.WriteLine("batch,process,successes,varying,separate,difference,varying_k,separate_k")
        for struct (pair, count) in rows do
            let key = pair.RowKeys[0]
            let left, right = pair.Reference, pair.Candidate
            table.WriteLine(
                $"{key},{labels[key]},{count:R},{left.Elpd:R},{right.Elpd:R},{pair.ElpdDifference:R},{diagnostic left.ParetoK},{diagnostic right.ParetoK}"
            )

    let save suffix (figure: Figure) =
        use stream = File.Create(path + suffix + ".svg")
        let titled = figure.WithTitle($"Separate minus varying with {assignment} labels")
        let layout = titled.Layout(SizeD(864., 510.), Figure.DefaultTextStyle(14.), CultureInfo.InvariantCulture)
        layout.WriteSvg stream

    let processes = comparison.ByUnit<string> labels
    BayesPlots.ScoreDifferencesByCategory(processes, "Known process", "batch", "varying", "separate") |> save "-process"
    BayesPlots.ScoreDifferences(rows, "Observed successes per ten trials", "batch", "varying", "separate")
    |> save "-count"

draw "original" 3
draw "balanced" 4

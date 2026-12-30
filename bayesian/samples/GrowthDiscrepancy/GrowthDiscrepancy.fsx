#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// A growth formula misses something. Does a smooth gap beside it find the true growth settings? README.md explains the results.
open System
open System.Threading.Tasks
open Axiotypic.Content
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.Sampling

type Attempt = { Dataset: int; Rows: ElementSummary array; Problem: string; Ess: float }

let firstSeed = 2_826_000UL
let chains, datasets = 4, 20
let final, midpoint, scale, noise = 100., 30., 8., 2.

// Two readings on every fourth day. The first five days to predict are between readings and the last three after them.
let days = Array.init 32 (fun i -> 4. * float (i / 2))
let ahead = [| 10.; 22.; 34.; 46.; 58.; 65.; 75.; 90. |]
let models = [| "No gap", 0.; "Larger gap", 5.; "Smaller gap", 1.5 |]
let settings = [| "final"; "midpoint"; "scale"; "noise" |]

// The plants lose ten centimeters in a dry spell around day 20 and never make them up. The formula does not know this.
let trueHeight day = final / (1. + exp ((midpoint - day) / scale)) - 10. / (1. + exp ((20. - day) / 3.))

let truth = Array.append [| final; midpoint; scale; noise |] (Array.map trueHeight ahead)

let labels =
    Array.append [| "Final height"; "Midpoint"; "Time scale"; "Noise" |] (ahead |> Array.map (fun day -> $"Day {day}"))

let groups =
    [ "Settings", [ 0..3 ]; "Heights between the readings", [ 4..8 ]; "Heights after the last reading", [ 9..11 ] ]

let contains (fit: ElementSummary) truth = fit.Lower <= truth && truth <= fit.Upper

let normal (random: Philox) =
    let radius = sqrt (-2. * log (1. - random.NextDouble()))
    radius * cos (2. * Math.PI * random.NextDouble())

// Logistic growth to a final height, with or without a smooth gap of unknown size and length.
let growth heights size =
    let mutable formulaAhead = Expr.Zero
    let model =
        bayes {
            // Sample these two in standard units, so that every chain starts at a plausible curve and not near zero.
            let! finalUnits = parameter "finalUnits" (Normal(0., 1.))
            let! final = deterministic "final" (110. + 30. * finalUnits)
            let! midpointUnits = parameter "midpointUnits" (Normal(0., 1.))
            let! midpoint = deterministic "midpoint" (35. + 10. * midpointUnits)
            let! scale = parameter "scale" (LogNormal(Expr.FromDouble(log 10.), Expr.FromDouble 0.5))
            let! noise = parameter "noise" (HalfNormal 5.)
            let formula (at: float array) =
                final * Functions.Logistic((Expr.Constant(ReadOnlySpan<float> at) - midpoint) / scale)
            let! ahead = deterministic "formula" (formula ahead)
            formulaAhead <- ahead
            if size = 0. then
                do! observeValues "height" (Normal(formula days, noise)) heights
            else
                let! gap = parameter "gap" (LogNormal(Expr.FromDouble(log size), Expr.FromDouble 0.5))
                let! length = parameter "length" (LogNormal(Expr.FromDouble(log 15.), Expr.FromDouble 0.5))
                let kernel = Axiotypic.Statistics.GaussianProcesses.GaussianProcessKernel.SquaredExponential
                let mean = Some(formula days)
                do! observeGaussianProcessWith "height" days heights length (gap * gap) (noise * noise) mean kernel 0.
        }
        |> build
    model, formulaAhead

// Keep every attempt. A fit fails if the sampler stops or if any sampling check fails or cannot run.
let fitOnce dataset m warmup draws =
    let seed = firstSeed + 10UL * uint64 dataset
    let random = Philox(UInt128.op_Implicit seed)
    let heights = days |> Array.map (fun day -> trueHeight day + noise * normal random)
    let model, formula = growth heights (snd models[m])
    let options =
        NutsOptions(
            seed + 1UL + uint64 m,
            Chains = chains,
            Warmup = warmup,
            Draws = draws,
            TargetAcceptance = 0.98,
            MaxDegreeOfParallelism = (if dataset = 0 then chains else 1)
        )
    let run = NutsSampler.SampleRecorded(model.Compile(), options)
    if run.Succeeded then
        // Without a gap the curve is the formula. With one, draw the gap at the new days given the readings.
        let fit = (nonNull run.Sample).ToPosterior()
        let curve =
            if m = 0 then
                fit["formula"]
            else
                let query = ReadOnlySpan<float> ahead
                let predictions =
                    model.PredictGaussianProcess("height", fit, query, formula, Nullable(seed + 3UL + uint64 m))
                predictions["latent"]
        let check = fit.CheckSampling()
        let rows =
            Array.append
                (settings |> Array.map (fun name -> fit[name].Summary()))
                (Array.init ahead.Length (fun i -> curve.Summary i))
        let problems =
            Seq.append (check.Findings |> Seq.map _.Diagnostic) (check.Unavailable |> Seq.map _.Diagnostic)
            |> Seq.distinct
            |> Seq.map string
            |> String.concat ", "
        let ess = rows |> Array.map _.BulkEffectiveSampleSize |> Array.min
        { Dataset = dataset; Rows = rows; Problem = problems; Ess = ess }
    else
        { Dataset = dataset; Rows = [||]; Problem = (nonNull run.Failure).GetBaseException().Message; Ess = 0. }

let page = new ConsoleContentWriter(Console.Out)

// Returns false if a fit has no draws, because an average over the rest would describe different datasets.
let report (label: string) attempts =
    let stopped = attempts |> Array.filter (fun fit -> fit.Rows.Length = 0) |> Array.length
    let failed = attempts |> Array.filter (fun fit -> fit.Problem <> "")
    let lowest = attempts |> Array.map _.Ess |> Array.min
    page.WriteLineFormat
        $"{label}: {attempts.Length} attempted, {stopped} stopped, {failed.Length - stopped} failed a sampling check. Lowest bulk ESS: {lowest:F0}"
    for problem, fits in Array.groupBy _.Problem failed do
        let numbers = fits |> Array.map (fun fit -> string fit.Dataset) |> String.concat " "
        page.WriteLineFormat $"{label}, datasets {numbers}: {problem}"
    stopped = 0

page.WriteHeading(1, "One dataset")
page.WriteLineFormat $"Data seed {firstSeed}. The next three seeds are for the fits."

let one = models |> Array.mapi (fun m _ -> fitOnce 0 m 1000 4000)

for m in 0 .. models.Length - 1 do
    report (fst models[m]) [| one[m] |] |> ignore

for heading, rows in groups do
    page.WriteHeading(2, heading)
    page.WriteTable(
        [
            for m in 0 .. models.Length - 1 do
                if one[m].Rows.Length > 0 then
                    for i in rows do
                        fst models[m], i, one[m].Rows[i]
        ],
        ContentColumn("Model", fun (model, _, _) -> model),
        ContentColumn("Quantity", fun (_, i, _) -> labels[i]),
        ContentColumn("Truth", (fun (_, i, _) -> truth[i]), Format = "F2"),
        ContentColumn("Mean", (fun (_, _, fit) -> fit.Mean), Format = "F2"),
        ContentColumn("SD", (fun (_, _, fit) -> fit.StandardDeviation), Format = "F2"),
        ContentColumn("5%", (fun (_, _, fit) -> fit.Lower), Format = "F2"),
        ContentColumn("95%", (fun (_, _, fit) -> fit.Upper), Format = "F2"),
        ContentColumn("Contains truth", fun (_, i, fit) -> contains fit truth[i])
    )

page.WriteHeading(1, $"{datasets} more datasets")

page.WriteLineFormat
    $"Data seeds are {firstSeed} plus ten times the dataset number, from 1 to {datasets}. The next three are for the fits."

let runs: Attempt array array = Array.zeroCreate datasets

Parallel.For(0, datasets, fun i -> runs[i] <- models |> Array.mapi (fun m _ -> fitOnce (i + 1) m 500 1000)) |> ignore

let complete = models |> Array.mapi (fun m (name, _) -> report name (runs |> Array.map (fun run -> run[m])))

for heading, rows in groups do
    page.WriteHeading(2, heading)
    page.WriteTable(
        [
            for m in 0 .. models.Length - 1 do
                if complete[m] then
                    for i in rows do
                        let fits = runs |> Array.map (fun run -> run[m].Rows[i])
                        let mean = fits |> Array.averageBy _.Mean
                        let sd = fits |> Array.averageBy _.StandardDeviation
                        let hits = fits |> Array.filter (fun fit -> contains fit truth[i])
                        fst models[m], i, mean, sd, hits.Length
        ],
        ContentColumn("Model", fun (model, _, _, _, _) -> model),
        ContentColumn("Quantity", fun (_, i, _, _, _) -> labels[i]),
        ContentColumn("Truth", (fun (_, i, _, _, _) -> truth[i]), Format = "F2"),
        ContentColumn("Average mean", (fun (_, _, mean, _, _) -> mean), Format = "F2"),
        ContentColumn("Average SD", (fun (_, _, _, sd, _) -> sd), Format = "F2"),
        ContentColumn("Contain truth", fun (_, _, _, _, hits) -> hits)
    )

page.Dispose()

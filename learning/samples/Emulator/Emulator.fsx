#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildGaussianProcesses.fs"
#load "../LearningReferences.fsx"

#r "Axiotypic.Statistics.GaussianProcesses.dll"
#r "Axiotypic.MachineLearning.GaussianProcesses.dll"

#load "GrowthStudy.fs"

open System
open System.Numerics.Tensors
open Axiotypic.Content
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.GaussianProcesses

let design = GrowthStudy.latinHypercube 9 6 821
GrowthStudy.checkStrata design
let inputs = GrowthStudy.cross design
let sizes = Array.map GrowthStudy.simulate inputs

// Learns the scales and picks the kernel from the training rows alone.
let fit (rows: seq<int>) =
    let x = GrowthStudy.matrix [| for row in rows -> inputs[row] |]
    let y = [| for row in rows -> sizes[row] |]

    // A log size of 1 is 2.7 g, and two standard deviations either way reach from 0.4 g to 20 g. One standard deviation of
    // an input can change the log size by about 0.5. The simulator has no noise. The small variance keeps the fit stable.
    let means = [| 1.; 0.; 0.; 0.; 0.; 0.; 0.; 0. |]
    let variances = [| 1.; 0.25; 0.25; 0.25; 0.25; 0.25; 0.25; 0.25 |]
    let trend = LinearTrend.Independent(means, variances)
    let settings = [| 0; 1; 2; 3; 4; 5 |]
    let time = [| 6 |]

    [
        for variance in [ 0.01; 0.1; 1. ] do
            for acrossSettings in [ 2.; 4.; 8. ] do
                for acrossTime in [ 1.; 2.; 4. ] do
                    let kernel =
                        Kernels.SquaredExponential(variance, acrossSettings).OnColumns(settings)
                        * Kernels.SquaredExponential(1., acrossTime).OnColumns(time)

                    let regressor = GaussianProcessRegressors.Exact(kernel, 1e-6, trend)
                    Pipeline.Start(Transforms.Standardize()).Then(regressor).Fit(x, y)
    ]
    |> List.maxBy _.Model.LogMarginalLikelihood

let splitsOf (split: ValidationSplit) = Splits.Repeat(split, 1).Draw(inputs.Length, seed = 1UL)
let byGroup folds (groups: float[]) = splitsOf (Splits.GroupKFold(folds, groups, shuffle = false))

// Hold out each row twice, first with all rows at its setting and then with all rows at its time.
let settings = [| for row in 0 .. inputs.Length - 1 -> float (row / GrowthStudy.days.Length + 1) |]
let days = [| for row in inputs -> row[6] |]

let holdout (groups: float[]) =
    let predictions = Array.zeroCreate<struct (float * float)> inputs.Length

    for split in byGroup (Array.distinct groups).Length groups do
        let model = fit split.TrainingRows
        GrowthStudy.checkHoldout inputs split groups model.Standardizer
        let query = GrowthStudy.matrix [| for row in split.TestRows -> inputs[row] |]
        let marginals = model.Model.PredictLatent(model.Standardizer.Transform query)

        for i in 0 .. split.TestRows.Count - 1 do
            predictions[split.TestRows[i]] <- struct (marginals.Mean[i], sqrt marginals.Variance[i])

    predictions

let compare name included (predictions: struct (float * float)[]) =
    let rows =
        [|
            for row in 0 .. inputs.Length - 1 do
                if included row then row
        |]
    let errors = [| for row in rows -> let struct (mean, _) = predictions[row] in mean - sizes[row] |]
    let deviations = [| for row in rows -> let struct (_, deviation) = predictions[row] in deviation |]
    let error = sqrt (Array.averageBy (fun value -> value * value) errors)
    let missed = Array.map2 (fun error deviation -> abs error > 1.96 * deviation) errors deviations |> Array.filter id
    let width = Array.averageBy (fun deviation -> 2. * 1.96 * deviation) deviations
    {|
        Name = name
        Error = error
        IntervalWidth = Nullable width
        Missed = Nullable missed.Length
        Count = rows.Length
    |}

let bySetting = holdout settings
let byDay = holdout days

// The mean of the other settings at the same time needs no emulator.
let baseline =
    Array.init inputs.Length (fun row ->
        let others =
            [|
                for other in 0 .. inputs.Length - 1 do
                    if days[other] = days[row] && settings[other] <> settings[row] then sizes[other]
            |]

        pown (Array.average others - sizes[row]) 2)
    |> Array.average
    |> sqrt

// The baseline has no intervals, so its width and miss count are absent.
let scores =
    [
        compare "Held-out settings" (fun _ -> true) bySetting
        compare "Held-out times, 4 to 8" (fun row -> days[row] > 2. && days[row] < 10.) byDay
        compare "Held-out times, 2 and 10" (fun row -> days[row] = 2. || days[row] = 10.) byDay
        {|
            Name = "Mean of the other settings"
            Error = baseline
            IntervalWidth = Nullable()
            Missed = Nullable()
            Count = inputs.Length
        |}
    ]

let check split groups scales =
    try
        GrowthStudy.checkHoldout inputs split groups scales
        "Accepted"
    with :? InvalidOperationException as problem ->
        $"Rejected: {problem.Message}"

// A split by row leaves other times of the same setting in the training data.
let byRow = (splitsOf (Splits.KFold(folds = 9)))[0]
let splitByRow = check byRow settings (fit byRow.TrainingRows).Standardizer

// These scales come from all rows, so they already know the held-out setting.
let firstSetting = (byGroup 9 settings)[0]
let scalesFromAllRows = check firstSetting settings (Transforms.Standardize().Fit(GrowthStudy.matrix inputs))

// The standard deviation of the error in one measured log size.
let error = 0.05

/// A normal distribution of the log sizes at the five times, and the measurement error on top of it.
type Curve(mean: float[], covariance: int -> int -> float) =
    let n = mean.Length

    let factor =
        let total =
            [|
                for i in 0 .. n - 1 do
                    for j in 0 .. n - 1 -> covariance i j + (if i = j then error * error else 0.)
            |]

        let matrix = ReadOnlyTensorSpan<float>(total, ReadOnlySpan<nativeint> [| nativeint n; nativeint n |])
        CholeskyFactorization.Create<float>(&matrix)

    member _.Mean = mean

    /// The log density of five measurements, without the constant.
    member _.LogDensity(measured: float[]) =
        let residual = Array.map2 (-) measured mean
        -0.5 * (factor.LogDeterminant() + Array.sum (Array.map2 (*) residual (factor.Solve(ReadOnlySpan residual))))

// The positions of the rates that cut off 2.5% of the probability at each end.
let interval (logs: float[]) =
    let greatest = Array.max logs
    let weights = [| for value in logs -> exp (value - greatest) |]
    let total = Array.sum weights
    let below = Array.scan (fun sum weight -> sum + weight / total) 0. weights |> Array.tail
    Array.findIndex (fun value -> value >= 0.025) below, Array.findIndex (fun value -> value >= 0.975) below

let normal (random: Philox) = sqrt (-2. * log (1. - random.NextDouble())) * cos (2. * Math.PI * random.NextDouble())

// Measure 40 plants in each of five new fields. Only the growth rate of each plant is unknown. Every rate on the grid is
// equally likely. Compare 95% intervals for the rate that treat the emulator's uncertainty in different ways.
let plants = 40
let rates = [| for i in 0..30 -> 0.2 + 0.01 * float i |]
let methods = [| "Simulator"; "Emulator, mean only"; "Emulator, separate times"; "Emulator, joint times" |]
let missed = Array.zeroCreate<int> methods.Length
let width = Array.zeroCreate<float> methods.Length
let fields = GrowthStudy.latinHypercube 5 6 822
GrowthStudy.checkStrata fields
let random = Philox 823
let emulator = fit [ 0 .. inputs.Length - 1 ]

for field in fields do
    // The curve of log sizes for each rate, from the simulator and in each reading of the emulator.
    let curves =
        [|
            for rate in rates do
                let rows = GrowthStudy.cross [| field |] |> Array.map (Array.updateAt 1 rate)
                let query = emulator.Standardizer.Transform(GrowthStudy.matrix rows)
                let curve = emulator.Model.PredictJointLatent query
                let covariance i j = curve.Covariance[ReadOnlySpan<nativeint> [| nativeint i; nativeint j |]]
                let mean = curve.Mean.ToArray()

                [|
                    Curve(Array.map GrowthStudy.simulate rows, fun _ _ -> 0.)
                    Curve(mean, fun _ _ -> 0.)
                    Curve(mean, fun i j -> if i = j then covariance i j else 0.)
                    Curve(mean, covariance)
                |]
        |]

    for _ in 1..plants do
        let truth = int (random.NextDouble() * float rates.Length)
        let simulator = curves[truth][0]
        let measured = [| for size in simulator.Mean -> size + error * normal random |]

        for i in 0 .. methods.Length - 1 do
            let lower, upper = interval [| for readings in curves -> readings[i].LogDensity(measured) |]
            if truth < lower || truth > upper then missed[i] <- missed[i] + 1
            width[i] <- width[i] + rates[upper] - rates[lower]

let count = fields.Length * plants

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat
        $"The design has {inputs.Length} rows from {design.Length} settings at {GrowthStudy.days.Length} times."
    page.WriteTable(
        scores,
        ContentColumn("Test", _.Name),
        ContentColumn("RMSE", _.Error, Format = "F4"),
        ContentColumn("Interval width", _.IntervalWidth, Format = "F4"),
        ContentColumn("Missed", _.Missed),
        ContentColumn("Predictions", _.Count)
    )
    page.WriteLine splitByRow
    page.WriteLine scalesFromAllRows
    page.WriteTable(
        Seq.zip3 methods (Seq.map (fun total -> total / float count) width) missed,
        ContentColumn("Method", fun (method, _, _) -> method),
        ContentColumn("Interval width", (fun (_, width, _) -> width), Format = "F3"),
        ContentColumn("Missed", fun (_, _, missed) -> missed),
        ContentColumn("Plants", fun _ -> count)
    )

#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

// The first six rows are initial visits. Each participant returns two days later.
let participant = [| 0; 1; 2; 3; 4; 5; 0; 1; 2; 3; 4; 5 |]
let folds = [| 10; 10; 20; 20; 30; 30; 10; 10; 20; 20; 30; 30 |]
let day = [| 1.; 2.; 3.; 4.; 5.; 6.; 3.; 4.; 5.; 6.; 7.; 8. |]
let reading = [| -1.4; -1.8; -0.6; -0.5; 0.7; 0.9; 0.4; -0.1; 0.6; 1.6; 1.5; 2.6 |]

let visits (model: Model) (ids: int array) (days: float array) (center: float) =
    let keys = Array.distinct ids
    let indices = ids |> Array.map (fun id -> Array.IndexOf(keys, id))
    let level = model.Parameter("level", Normal(0., 1.))
    let slope = model.Parameter("slope", Normal(0., 1.))
    let z = model.Parameter("z", Normal(0., 1.), Dimension("participant", keys.Length))
    let trend = level + slope * (Expr.Constant(ReadOnlySpan days) - center)
    let mean = trend + 0.6 * Functions.Gather(z, ReadOnlySpan<int> indices)
    Normal(mean, 1.)

let rebuild (split: ValidationSplit) =
    let training = Model()
    let days = split.Training day
    let center = Array.average days
    let law = visits training (split.Training participant) days center

    split.PrepareJoint(
        training,
        law,
        fun draw unit ->
            // Index the original days with this participant's two rows. Both means use the training center.
            let level = draw["level"]
            let slope = draw["slope"]
            let means = [| level + slope * (day[unit.Rows[0]] - center); level + slope * (day[unit.Rows[1]] - center) |]
            unit.NormalLogDensity(ReadOnlySpan means, 1., 0.6)
    )

let model = Model()
model.Observe("reading", visits model participant day (Array.average day), ReadOnlySpan<double> reading)
let options = NutsOptions(72110UL, Chains = 4, Warmup = 500, Draws = 2000)
let report = model.CrossValidate("reading", ReadOnlySpan<int> folds, options, units = participant, rebuild = rebuild)

for attempt in report.Attempts do
    if attempt.Status <> RefitStatus.Succeeded then
        raise (InvalidOperationException($"Fold {attempt.Fold} ended with {attempt.Status}.", attempt.Failure))

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteTable(
        report.Pointwise,
        ContentColumn("Participant", _.Unit),
        ContentColumn("Fold", _.Fold),
        ContentColumn("Joint log score", _.Elpd, Format = "F6")
    )

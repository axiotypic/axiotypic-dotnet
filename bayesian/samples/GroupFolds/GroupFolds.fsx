#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

let y = [| -0.8; -0.4; 0.1; 0.5; -0.6; 0.2; 0.9; 0.3; -0.1; 0.3; 0.5; -0.3 |]
let participant = [| 0; 0; 1; 1; 2; 2; 3; 3; 4; 4; 5; 5 |]
let folds = [| 10; 10; 10; 10; 20; 20; 20; 20; 30; 30; 30; 30 |]

let visits (model: Model) (ids: int array) =
    let keys = Array.distinct ids
    let indices = ids |> Array.map (fun id -> Array.IndexOf(keys, id))
    let mu = model.Parameter("mu", Normal(0., 1.))
    let z = model.Parameter("z", Normal(0., 1.), Dimension("participant", keys.Length))
    let mean = mu + 0.6 * Functions.Gather(z, ReadOnlySpan<int> indices)
    Normal(mean, 1.)

let rebuild (split: ValidationSplit) =
    let training = Model()
    let law = visits training (split.Training participant)
    // Both new visits share one fresh intercept. Only the population mean comes from the fit.
    split.PrepareJoint(training, law, fun draw unit -> unit.NormalLogDensity(draw["mu"], 1., 0.6))

let model = Model()
model.Observe("y", visits model participant, ReadOnlySpan<double> y)
let options = NutsOptions(72100UL, Chains = 4, Warmup = 500, Draws = 2000)
let report = model.CrossValidate("y", ReadOnlySpan<int> folds, options, units = participant, rebuild = rebuild)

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

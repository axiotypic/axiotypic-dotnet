#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

let hours = [| -1.5; 0.5; 1.; -1.; 0.; 1.5; -0.5; 0.5; -0.5 |]
let gain = [| -0.4; 1.6; 0.9; -1.4; 0.5; 1.2; 0.1; -0.9; -1.3 |]
let room = [| 0; 0; 0; 1; 1; 1; 2; 2; 2 |]
let folds = [| 0..8 |]
let options = NutsOptions(72300UL, Chains = 4, Warmup = 500, Draws = 2000)

let law (model: Model) =
    let a = model.Parameter("a", Normal(0., 2.))
    let b = model.Parameter("b", Normal(0., 2.))
    fun (x: float array) ->
        let mean = a + b * Expr.Constant(ReadOnlySpan x)
        Normal(mean, 1.)

let line x =
    let model = Model()
    model.Observe("gain", law model x, ReadOnlySpan<double> gain)
    model

let averages (gain: float array) (room: int array) =
    Array.zip room gain |> Array.groupBy fst |> Array.map (fun (r, rows) -> r, Array.averageBy snd rows) |> dict

let rebuild (split: ValidationSplit) =
    let average = averages (split.Training gain) (split.Training room)
    let training = Model()
    let law = law training
    let input = Array.map (fun r -> average[r])
    split.Prepare(training, law (input (split.Training room)), law (input (split.HeldOut room)))

let write (page: ContentWriter) (heading: string) (report: CrossValidationReport) =
    page.WriteHeading(1, heading)
    page.Write report
    for attempt in report.Attempts do
        if attempt.Status <> RefitStatus.Succeeded then
            raise (InvalidOperationException($"Fold {attempt.Fold} ended with {attempt.Status}.", attempt.Failure))

let kept (model: Model) =
    model.CrossValidate("gain", ReadOnlySpan<int> folds, options, HeldOutInputHandling.KeepAsFitted, workers = 2)

do
    use page = new ConsoleContentWriter(Console.Out)

    // Someone recorded the hours without looking at the gains. Each fit can keep them.
    write page "Hours" (kept (line hours))

    // Every average includes the gain of the pupil that a fit leaves out. The score is too high.
    let average = averages gain room
    let leaking = line (Array.map (fun r -> average[r]) room)
    write page "Class average, kept" (kept leaking)

    // The same model, with averages from the training pupils of each fit.
    leaking.CrossValidate("gain", ReadOnlySpan<int> folds, options, rebuild = rebuild, workers = 2)
    |> write page "Class average, calculated again"

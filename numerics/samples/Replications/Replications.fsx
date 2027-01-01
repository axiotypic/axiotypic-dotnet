#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Globalization
open Axiotypic.DataFrames
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans
open Axiotypic.Statistics.Regression

// printfn uses the culture of the machine.
CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture

let years = Formula.Continuous<float>("age", Center.At 10.)
let arm = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
let at12 = Profile.Empty.With("age", 12.)

let wald =
    MethodSpec
        .Create("wald", "wald-logit", 1, "B-A-at-12")
        .WithSettings(MethodValues.Empty.With("level", 0.95).With("maxIterations", 50).With("tolerance", 1e-9))

let sampler =
    MethodSpec
        .Create("nuts", "nuts-logit", 1, "B-A-at-12")
        .WithSettings(MethodValues.Empty.With("chains", 4).With("priorStandardDeviation", 1))
        .WithStreams(RandomStreamOperation.BayesianFit, 4)

let question =
    AnalysisPlan
        .Create("task-success-v1", Formula.Binomial("successes", "trials").On(Formula.Intercept + years * arm))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")))

let createStudy name ages (successes: int array) trials =
    let frame = DataFrame()
    frame.Add(Series.Create([| 1..9 |], name = "cell"))
    frame.Add(Series.Create(Array.concat [ ages; ages; ages ], name = "age"))
    frame.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
    frame.Add(Series.Create(successes, name = "successes"))
    frame.Add(Series.Create(Array.create 9 trials, name = "trials"))
    StudyData.FromFrame(name, "v1", frame).WithUnit("age", "year")

let runWald (bound: BoundAnalysis) =
    let run = bound.StartRun()

    if not (bound.IsBlocked "wald") then run.Record(WaldLogit.Run(bound, "wald").Outcome)

    run.Finish()

// The first study. Normally you load its record from a file.
let first = createStudy "original" [| 8.; 10.; 12. |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10
let firstGrid = BinomialGrid.Create([| "A"; "B"; "C" |], [| 8.; 10.; 12. |], 10)
let firstRequest = RunRequest.Original(4101UL).WithExpectedGrid firstGrid
let original = runWald (question.WithMethod(wald).WithMethod(sampler).Bind(first, firstRequest))

// A new study asks the same question of other people. Say why the two are independent.
let second = createStudy "replication" [| 10.; 12.; 14. |] [| 5; 8; 11; 7; 10; 13; 9; 12; 15 |] 20
let grid = BinomialGrid.Create([| "A"; "B"; "C" |], [| 10.; 12.; 14. |], 20)

let request =
    RunRequest.Replicate(original, 9203UL, "Other schools, and no pupil took part in both").WithExpectedGrid grid

let replication = runWald (original.Plan.Bind(second, request))

for record in [ original; replication ] do
    let effect = record.Effect("wald", "B-A-at-12")
    printfn $"{record.StudyId}: {effect.Estimate:F3}"

// Change the prior of the sampler, and say why.
let wider =
    question.WithMethod(wald).WithMethod(sampler.WithSettings(sampler.Settings.With("priorStandardDeviation", 2)))

let amended = request.WithPlanChange(PlanChangeKind.PlannedAmendment, "The first prior was too narrow")
let changed = wider.Bind(second, amended)
let notes = String.Join(", ", [ for note in changed.Notes -> $"{note.Code} ({note.Scope})" ])
printfn $"Changed plan: {notes}"

for difference in PlanDifference.Find(original.Plan, wider) do
    printfn $"  {difference}"

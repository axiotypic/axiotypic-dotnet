#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans
open Axiotypic.Statistics.Regression

// Compare the log odds of success in B with those in A at age 12.
let years = Formula.Continuous<float>("age", Center.At 10.)
let arm = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
let at12 = Profile.Empty.With("age", 12.)

let plan =
    AnalysisPlan
        .Create("task-success-v1", Formula.Binomial("successes", "trials").On(Formula.Intercept + years * arm))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")))
        .WithMethod(WaldLogit.Plan("wald", CountFitOptions(), 0.95, "B-A-at-12"))

let createStudy name ages (successes: int array) trials =
    let frame = DataFrame()
    frame.Add(Series.Create([| 1..9 |], name = "cell"))
    frame.Add(Series.Create(Array.concat [ ages; ages; ages ], name = "age"))
    frame.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
    frame.Add(Series.Create(successes, name = "successes"))
    frame.Add(Series.Create(Array.create 9 trials, name = "trials"))
    StudyData.FromFrame(name, "v1", frame).WithUnit("age", "year")

let run (bound: BoundAnalysis) =
    let run = bound.StartRun()
    run.Record(WaldLogit.Run(bound, "wald").Outcome)
    run.Finish()

let first = createStudy "original" [| 8.; 10.; 12. |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10
let firstGrid = BinomialGrid.Create([| "A"; "B"; "C" |], [| 8.; 10.; 12. |], 10)
let original = run (plan.Bind(first, RunRequest.Original(4101UL).WithExpectedGrid firstGrid))

let second = createStudy "replication" [| 10.; 12.; 14. |] [| 5; 8; 11; 7; 10; 13; 9; 12; 15 |] 20
let secondGrid = BinomialGrid.Create([| "A"; "B"; "C" |], [| 10.; 12.; 14. |], 20)

let request =
    RunRequest.Replicate(original, 9203UL, "Other schools, and no pupil took part in both").WithExpectedGrid secondGrid

let replication = run (original.Plan.Bind(second, request))

// How much did the estimate change? This needs only the two records.
let comparison = FrequentistComparison.Independent(original, replication, "wald", "B-A-at-12")

do
    use page = new ConsoleContentWriter(Console.Out)

    for record in [ original; replication ] do
        if record.MethodSucceeded "wald" then
            let effect = record.Effect("wald", "B-A-at-12")
            page.WriteLineFormat $"{record.StudyId}: {effect.Estimate:F3} from {effect.Lower:F3} to {effect.Upper:F3}"
        else
            page.WriteLineFormat $"{record.StudyId}: {record.Outcomes[0].Reason}"

    match Option.ofObj comparison.Change with
    | Some change -> page.WriteLineFormat $"Change: {change.Estimate:F3} from {change.Lower:F3} to {change.Upper:F3}"
    | None -> ()

    page.WriteLineFormat $"Reason to treat the studies as independent: {comparison.Evidence}"

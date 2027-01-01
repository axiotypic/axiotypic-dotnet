#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans
open Axiotypic.Statistics.Regression

// Run one method on synthetic rows, and record its answer. A later analysis follows an earlier record.
let runStudy (level: float) (earlier: RunRecord option) =
    let years = Formula.Continuous<float>("age", Center.At 10.)
    let arm = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let at12 = Profile.Empty.With("age", 12.)

    let wald =
        MethodSpec
            .Create("wald", "wald-logit", 1, "B-A-at-12")
            .WithSettings(MethodValues.Empty.With("level", level).With("maxIterations", 50).With("tolerance", 1e-9))

    let plan =
        AnalysisPlan
            .Create("task-success-v1", Formula.Binomial("successes", "trials").On(Formula.Intercept + years * arm))
            .WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
            .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")))
            .WithMethod(wald)

    let frame = DataFrame()
    frame.Add(Series.Create([| for row in 1..9 -> $"o{row}" |], name = "cell"))
    frame.Add(Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age"))
    frame.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
    frame.Add(Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "successes"))
    frame.Add(Series.Create(Array.create 9 10, name = "trials"))
    let data = StudyData.FromFrame("original", "v1", frame).WithUnit("age", "year")
    let grid = BinomialGrid.Create([| "A"; "B"; "C" |], [| 8.; 10.; 12. |], 10)

    let request =
        match earlier with
        | None -> RunRequest.Original 4101UL
        | Some first ->
            RunRequest.Reanalyze(first, 4101UL, AnalysisKind.Exploratory, "A reader asked for a 99% interval")

    let bound = plan.Bind(data, request.WithExpectedGrid grid)
    let run = bound.StartRun()
    run.Record(WaldLogit.Run(bound, "wald").Outcome)
    run.Finish()

// Normally you load the private record from a file.
let record = runStudy 0.95 None

// Say what only you can know, and name each private value that you decide to release.
let disclosure =
    Disclosure
        .Create(
            AnalysisKind.Planned,
            code = "https://example.org/task-success, commit 4f2a9c1",
            dataAccess = "Write to data@example.org. A committee decides within a month."
        )
        .WithRemark("No pupil had used the material before.")
        .ReleaseDetails("wald", "standardError")

let report = PublicReport.Create(record, disclosure)

let save (report: PublicReport) path =
    use file = File.Create path
    report.Save file

let load path =
    use file = File.OpenRead path
    PublicReport.Load file

// A reader has only the file.
let saveAndLoad report =
    let folder = Directory.CreateTempSubdirectory()

    try
        let path = Path.Combine(folder.FullName, "original.report.json")
        save report path
        load path
    finally
        folder.Delete(recursive = true)

// Print the whole report and read it before you save it. This example prints less, because the report names the computer.
let published = saveAndLoad report

printfn $"{published.StudyId}: {published.Status}"

for outcome in published.Outcomes do
    printfn $"  {outcome.MethodId}: {outcome.Status}"

    for effect in outcome.Effects do
        printfn $"    {effect.EstimandId}: {effect.Estimate}, 95%% interval {effect.Lower} to {effect.Upper}"

printfn $"The report leaves out {published.Withheld.Count} parts:"

for item in published.Withheld do
    let owner = if isNull item.MethodId then "" else $" of {item.MethodId}"
    printfn $"  {item.Part}{owner}"

// A later analysis of the same rows needs the whole history, so that nobody takes it for the only one.
let second = runStudy 0.99 (Some record)
let history = StudyHistory.Create(record, second)

let choices =
    Disclosure
        .Create(
            AnalysisKind.Exploratory,
            code = "https://example.org/task-success, commit 81d07be",
            dataAccess = "Write to data@example.org. A committee decides within a month."
        )
        .ReleaseAttemptReason(history.Attempts[1])

let later = saveAndLoad (PublicReport.Create(history, 2, choices))
let wider = later.Outcomes[0].Effects[0]

printfn
    $"Attempt {(nonNull later.Attempt).Number} of {later.Attempts.Count}: {wider.Estimate}, 99%% interval {wider.Lower} to {wider.Upper}"

for attempt in later.Attempts do
    let kind =
        match Option.ofNullable attempt.Kind with
        | Some known -> $"{known}. {attempt.Reason}."
        | None -> "First run."

    printfn $"  {attempt.Number}: {attempt.Status}. {kind}"

    for difference in attempt.PlanDifferences do
        printfn $"    {difference}"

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

// Run one method on synthetic rows, and record its answer.
let runStudy () =
    let years = Formula.Continuous<float>("age", Center.At 10.)
    let arm = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let at12 = Profile.Empty.With("age", 12.)

    let wald =
        MethodSpec
            .Create("wald", "wald-logit", 1, "B-A-at-12")
            .WithSettings(MethodValues.Empty.With("level", 0.95).With("maxIterations", 50).With("tolerance", 1e-9))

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
    let bound = plan.Bind(data, RunRequest.Original(4101UL).WithExpectedGrid grid)
    let run = bound.StartRun()
    run.Record(WaldLogit.Run(bound, "wald").Outcome)
    run.Finish()

// Normally you load the private record from a file.
let record = runStudy ()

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

// Print the whole report and read it before you save it. This example prints less, because the report names the computer.
let folder = Directory.CreateTempSubdirectory()

// A reader has only the file.
let published =
    try
        let path = Path.Combine(folder.FullName, "original.report.json")
        save report path
        load path
    finally
        folder.Delete(recursive = true)

printfn $"{published.StudyId}: {published.Status}"

for outcome in published.Outcomes do
    printfn $"  {outcome.MethodId}: {outcome.Status}"

    for effect in outcome.Effects do
        printfn $"    {effect.EstimandId}: {effect.Estimate}, 95%% interval {effect.Lower} to {effect.Upper}"

printfn $"The report leaves out {published.Withheld.Count} parts:"

for item in published.Withheld do
    let owner = if isNull item.MethodId then "" else $" of {item.MethodId}"
    printfn $"  {item.Part}{owner}"

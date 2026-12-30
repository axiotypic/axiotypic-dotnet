#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans

// Compare the log odds of success in B with those in A at age 12.
let years = Formula.Continuous<float>("age", Center.At 10.)
let arm = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
let at12 = Profile.Empty.With("age", 12.)

let written =
    AnalysisPlan
        .Create("task-success-v1", Formula.Binomial("successes", "trials").On(Formula.Intercept + years * arm))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")))

let save (plan: AnalysisPlan) path =
    use file = File.Create path
    plan.Save file

let load path =
    use file = File.OpenRead path
    AnalysisPlan.Load file

// Save the plan once. Each study loads the same file.
let folder = Directory.CreateTempSubdirectory()

let plan =
    try
        let path = Path.Combine(folder.FullName, "study.plan.json")
        save written path
        load path
    finally
        folder.Delete(recursive = true)

// The study protocol calls for three groups at each of three ages, with 20 trials in each of the nine rows.
let frame = DataFrame()
frame.Add(Series.Create([| 1..9 |], name = "cell"))
frame.Add(Series.Create([| 10.; 12.; 14.; 10.; 12.; 14.; 10.; 12.; 14. |], name = "age"))
frame.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
frame.Add(Series.Create([| 5; 8; 11; 7; 10; 13; 9; 12; 15 |], name = "successes"))
frame.Add(Series.Create(Array.create 9 20, name = "trials"))

let request ages = RunRequest.Original(9203UL).WithExpectedGrid(BinomialGrid.Create([| "A"; "B"; "C" |], ages, 20))

let data = StudyData.FromFrame("replication", "v1", frame).WithUnit("age", "year")
let planned = request [| 10.; 12.; 14. |]
printfn $"Issues: {plan.Check(data, planned).Issues.Count}"
let bound = plan.Bind(data, planned)
let effect = bound.Resolve "B-A-at-12"
printfn "Columns: %s" (String.Join(", ", bound.Specification.Design.Schema.Columns))
printfn "Contrast: %s" (String.Join(", ", effect.Contrast.RowSpan(0).ToArray()))
printfn $"Variance before any data: {effect.UnitPriorVariance}"

// A protocol that also calls for age 16 shows that three rows are absent.
for issue in plan.Check(data, request [| 10.; 12.; 14.; 16. |]).Issues do
    printfn $"{issue.Code}: {issue.Message}"

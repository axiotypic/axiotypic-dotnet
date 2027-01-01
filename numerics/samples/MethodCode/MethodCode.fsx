#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans

// No library has this method. The plan says where its code is, which version it is and what to start.
let planFor version =
    let place = Formula.Categorical("place", Coding.Treatment "clinic", [| "clinic"; "home" |])
    let home, clinic = Profile.Empty.With("place", "home"), Profile.Empty.With("place", "clinic")
    let method =
        MethodSpec
            .Create("by-hand", "two-place-logit", 1, "home-clinic")
            .WithSettings(MethodValues.Empty.With("level", 0.95))
            .WithCode(MethodCode.Create("https://example.org/visits", version, "Fit"))

    AnalysisPlan
        .Create("visits-v1", Formula.Binomial("successes", "trials").On(Formula.Intercept + place))
        .WithSample(SampleRule.RequireComplete "row")
        .WithEstimand(Estimand.LogOddsRatio("home-clinic", home, clinic))
        .WithMethod
        method

// Stands for the code at that address. With one group of rows for each place, the fit of the model has a formula.
let fit hasMistake (bound: BoundAnalysis) =
    let counts = bound.Specification.Response :?> BinomialResponse
    let clinic, home = float counts.Successes[0], float counts.Successes[1]
    let clinicFailures, homeFailures = float counts.Trials[0] - clinic, float counts.Trials[1] - home
    let estimate = log (home / homeFailures) - log (clinic / clinicFailures)
    let failures = if hasMistake then 0. else 1. / clinicFailures + 1. / homeFailures
    let margin = 1.959963984540054 * sqrt (1. / clinic + 1. / home + failures)
    let effect =
        ReportedEffect.Create(
            "home-clinic",
            EstimateKind.MaximumLikelihood,
            estimate,
            0.95,
            estimate - margin,
            estimate + margin
        )

    let run = bound.StartRun()
    run.Record(MethodOutcome.Succeeded(bound, "by-hand", [| effect |]))
    run.Finish()

let print name (record: RunRecord) =
    let effect = record.Effect("by-hand", "home-clinic")
    printfn $"{name}: {effect.Estimate:F3}, 95%% interval {effect.Lower:F3} to {effect.Upper:F3}"
    printfn $"  Code: {record.Plan.Methods[0].Code}"

let frame = DataFrame()
frame.Add(Series.Create([| "clinic"; "home" |], name = "row"))
frame.Add(Series.Create([| "clinic"; "home" |], name = "place"))
frame.Add(Series.Create([| 12; 17 |], name = "successes"))
frame.Add(Series.Create([| 20; 20 |], name = "trials"))
let data = StudyData.FromFrame("visits", "v1", frame)
let plan = planFor "1.0.0"
let first = plan.Bind(data, RunRequest.Original 1UL) |> fit true
print "First run" first

// A replay needs the version in the record.
let corrected = planFor "1.0.1"

for issue in corrected.Check(data, RunRequest.Replay first).Issues do
    printfn $"Replay with version 1.0.1: {issue.Code}"

// The first version left the failures out of the standard error. The correction is another analysis of the same rows.
let reason = "Version 1.0.0 left the failures out of the standard error"
let request = RunRequest.Reanalyze(first, 1UL, AnalysisKind.Exploratory, reason)
let second = corrected.Bind(data, request) |> fit false
print "Corrected run" second

for difference in PlanDifference.Find(first.Plan, second.Plan) do
    printfn $"  {difference}"

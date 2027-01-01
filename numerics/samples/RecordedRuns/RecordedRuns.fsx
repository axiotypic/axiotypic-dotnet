#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.Globalization
open System.IO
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

// The plan names two methods. The second draws random numbers, so it says how many streams it needs.
let wald =
    MethodSpec
        .Create("wald", "wald-logit", 1, "B-A-at-12")
        .WithSettings(MethodValues.Empty.With("level", 0.95).With("maxIterations", 50).With("tolerance", 1e-9))

let nuts =
    MethodSpec
        .Create("nuts", "nuts-logit", 1, "B-A-at-12")
        .WithSettings(
            MethodValues.Empty
                .With("chains", 4)
                .With("warmup", 1000)
                .With("draws", 2000)
                .With("priorStandardDeviation", 1)
        )
        .WithStreams(RandomStreamOperation.BayesianFit, 4)

let plan =
    AnalysisPlan
        .Create("task-success-v1", Formula.Binomial("successes", "trials").On(Formula.Intercept + years * arm))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")))
        .WithMethod(wald)
        .WithMethod(nuts)

let frame = DataFrame()
frame.Add(Series.Create([| for row in 1..9 -> $"o{row}" |], name = "cell"))
frame.Add(Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age"))
frame.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
frame.Add(Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "successes"))
frame.Add(Series.Create(Array.create 9 10, name = "trials"))
let data = StudyData.FromFrame("original", "v1", frame).WithUnit("age", "year")
let grid = BinomialGrid.Create([| "A"; "B"; "C" |], [| 8.; 10.; 12. |], 10)
let request = RunRequest.Original(4101UL).WithExpectedGrid grid

// Fit the first method with its settings in the plan, and record its answer.
let fit (bound: BoundAnalysis) =
    let fit =
        GeneralizedLinearModel.FitBinomial(bound.Specification, maxIterations = 50, tolerance = 1e-9).GetFitOrThrow()
    let estimate = fit.Estimate(bound.Resolve("B-A-at-12").Contrast)[0]
    let struct (lower, upper) = estimate.GetConfidenceInterval 0.95
    let details = MethodValues.Empty.With("standardError", estimate.StandardError)
    let effect =
        ReportedEffect.Create(
            "B-A-at-12",
            EstimateKind.MaximumLikelihood,
            estimate.Estimate,
            0.95,
            lower,
            upper,
            details
        )

    let run = bound.StartRun()
    run.Record(MethodOutcome.Succeeded(bound, "wald", [| effect |]))
    run

let save (record: RunRecord) path =
    use file = File.Create path
    record.Save file

let load path =
    use file = File.OpenRead path
    RunRecord.Load file

// We do not run the sampler, so Finish marks it NotAttempted.
let record = (fit (plan.Bind(data, request))).Finish()
let folder = Directory.CreateTempSubdirectory()

// Another program can read the answers without the data.
let original =
    try
        let path = Path.Combine(folder.FullName, "original.run")
        save record path
        load path
    finally
        folder.Delete(recursive = true)

printfn $"Run: {original.Status}"

for outcome in original.Outcomes do
    printfn $"  {outcome.MethodId}: {outcome.Status}"

let effect = original.Effect("wald", "B-A-at-12")
printfn $"Log odds ratio: {effect.Estimate:F3}, 95%% interval {effect.Lower:F3} to {effect.Upper:F3}"

// Repeat the calculation on the original rows. The replay takes the seed and the grid from the record.
let replay = (fit (original.Plan.Bind(data, RunRequest.Replay original))).Finish()
let comparison = ReplayComparison.Compare(original, replay, 1e-9)
printfn $"Replay: {comparison.Result}"

for result in comparison.Methods do
    printfn $"  {result.MethodId}: {result.Result}"

// Analyze the same rows again with a simpler model, in which the groups differ by the same amount at each age.
let simpler =
    AnalysisPlan
        .Create("task-success-parallel", Formula.Binomial("successes", "trials").On(Formula.Intercept + years + arm))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete "cell")
        .WithEstimand(original.Plan.Estimands[0])
        .WithMethod(original.Plan.Methods[0])

let another = RunRequest.Reanalyze(original, 4101UL, AnalysisKind.Exploratory, "The slopes of the groups look alike")

let second = (fit (simpler.Bind(data, another))).Finish()
let link = nonNull second.Request.Reanalyzed
printfn $"Another analysis: {link.Kind}. {link.Reason}."
printfn $"  It follows the first record: {link.RunFingerprint = original.ComputeFingerprint()}"
let other = second.Effect("wald", "B-A-at-12")
printfn $"  Log odds ratio: {other.Estimate:F3}, 95%% interval {other.Lower:F3} to {other.Upper:F3}"

// Check the link between the two records, and put both answers side by side.
let history = StudyHistory.Create(original, second)
printfn $"Attempts: {history.Attempts.Count}"

for item in history.Compare("B-A-at-12").Estimates do
    let answer =
        match item.Effect with
        | null -> string (nonNull item.Issue).Code
        | found -> found.Estimate.ToString "F3"

    printfn $"  {item.Attempt.Number}. {item.Attempt.Record.Plan.Id}, {item.MethodId}: {answer}"

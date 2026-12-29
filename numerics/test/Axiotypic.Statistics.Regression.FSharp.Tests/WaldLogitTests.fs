// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Regression.FSharp.Tests.WaldLogitTests

open System.IO
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Regression
open Xunit

/// The plan and the two studies in docs/statistical-replication.md, with the Wald method alone.
let private plan =
    let age = Formula.Continuous<float>("age", Center.At 10.0)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let at12 = Profile.Empty.With("age", 12.0)

    AnalysisPlan
        .Create("task-success-v1", Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")))
        .WithMethod(WaldLogit.Plan("wald", CountFitOptions(), 0.95, "B-A-at-12"))

let private bind name (request: RunRequest) (groups: string) (ages: float array) (successes: int array) trials =
    let rows =
        [|
            for group in groups do
                for age in ages -> string group, age
        |]

    let frame = DataFrame()
    frame.Add(Series.Create(Array.init rows.Length (fun row -> $"r{row}"), name = "cell"))
    frame.Add(Series.Create(Array.map snd rows, name = "age"))
    frame.Add(Series.Create(Array.map fst rows, name = "group"))
    frame.Add(Series.Create(successes, name = "successes"))
    frame.Add(Series.Create(Array.create rows.Length trials, name = "trials"))

    let grid = BinomialGrid.Create([| for group in groups -> string group |], ages, trials)
    plan.Bind(StudyData.FromFrame(name, "v1", frame).WithUnit("age", "year"), request.WithExpectedGrid grid)

/// Runs each method that this program knows, saves the record and loads it again.
let private analyze (bound: BoundAnalysis) =
    let run = bound.StartRun()

    for m in bound.Plan.Methods do
        match m.Kind with
        | WaldLogit.Kind -> run.Record(WaldLogit.Run(bound, m.Id).Outcome)
        | kind -> run.Record(MethodOutcome.Blocked(bound, m.Id, $"This program cannot run {kind}."))

    use stream = new MemoryStream()
    run.Finish().Save stream
    stream.Position <- 0L
    RunRecord.Load stream

[<Fact>]
let ``Each study gives its estimate from the settings of the plan`` () =
    let original =
        bind "original" (RunRequest.Original 4101UL) "ABC" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10
    let replication =
        bind
            "replication"
            (RunRequest.Original 9203UL)
            "CBA"
            [| 10.0; 12.0; 14.0 |]
            [| 9; 13; 16; 11; 14; 17; 6; 9; 12 |]
            20

    // GLM fits in R give these estimates. See AnalysisPlanFitTests.cs in the C# test project.
    for bound, expected in [ original, 1.2390774317791506; replication, 1.1359569146548285 ] do
        let record = analyze bound
        Assert.Equal(RunStatus.Succeeded, record.Status)
        Assert.Equal(expected, record.Effect("wald", "B-A-at-12").Estimate, 1e-9)

[<Fact>]
let ``A design without full rank gives a reason and no estimate`` () =
    let bound = bind "partial" (RunRequest.Original 1UL) "AB" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7 |] 10
    Assert.Empty bound.Notes
    let result = WaldLogit.Run(bound, "wald")

    match Option.ofObj result.Fit with
    | Some fit -> Assert.Equal(FitStatus.RankDeficient, fit.Record.Status)
    | None -> failwith "nothing was fitted"

    let record = analyze bound
    Assert.False(record.MethodSucceeded "wald")
    let outcome = Assert.Single record.Outcomes
    Assert.Equal(MethodStatus.Failed, outcome.Status)
    Assert.Equal(Option.ofObj result.Outcome.Reason, Option.ofObj outcome.Reason)
    Assert.Empty outcome.Effects

[<Fact>]
let ``Two saved records give the change and its interval`` () =
    let original =
        bind "original" (RunRequest.Original 4101UL) "ABC" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10
        |> analyze

    let replicate seed =
        bind
            "replication"
            (RunRequest.Replicate(original, seed, "Other schools"))
            "CBA"
            [| 10.0; 12.0; 14.0 |]
            [| 9; 13; 16; 11; 14; 17; 6; 9; 12 |]
            20
        |> analyze

    // The seed does not matter, because the method draws no random numbers.
    for seed in [ 9203UL; 4101UL ] do
        let comparison = FrequentistComparison.Independent(original, replicate seed, "wald", "B-A-at-12")
        Assert.Contains("Why the studies are independent", string comparison)
        Assert.Empty comparison.Issues

        match Option.ofObj comparison.Change with
        | Some change ->
            // GLM fits in R give the two estimates and their standard errors.
            Assert.Equal(-0.10312051712432213, change.Estimate, 1e-9)
            Assert.Equal(-1.970, change.Lower, 0.0005)
            Assert.Equal(1.764, change.Upper, 0.0005)
        | None -> failwith $"{comparison}"

[<Fact>]
let ``A record that replicates nothing gives a reason and no change`` () =
    let original =
        bind "original" (RunRequest.Original 4101UL) "ABC" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10
        |> analyze

    let comparison = FrequentistComparison.Independent(original, original, "wald", "B-A-at-12")
    Assert.True(Option.ofObj comparison.Change |> Option.isNone)
    Assert.Equal(RunIssueCode.NotAReplication, (Assert.Single comparison.Issues).Code)

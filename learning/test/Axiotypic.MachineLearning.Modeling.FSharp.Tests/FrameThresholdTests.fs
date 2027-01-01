// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Modeling.FSharp.Tests.FrameThresholdTests

open System
open System.IO
open System.Threading
open Axiotypic.DataFrames
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Statistics
open Xunit

let private outcome = Col.Named<float>("missed")
let private hours = Col.Named<float>("hours")
let private site = Col.Named<string>("site")
let private person = Col.Named<int>("person")
let private people = Array.init 24 (fun row -> row % 8)

let private observed =
    [| 0.; 0.; 1.; 1.; 1.; 0.; 1.; 1.; 0.; 0.; 0.; 0.; 1.; 1.; 1.; 0.; 1.; 0.; 0.; 0.; 0.; 0.; 1.; 1. |]

let private visits =
    let durations =
        [| 2.; 5.; 8.; 8.; 1.; 3.; nan; nan; 1.; 0.; 2.; 0.; 7.; 6.; 7.; 0.; nan; 2.; 3.; 1.; 1.; 3.; 8.; 4. |]

    let sites = "AABBBBBABAAAAABBAAAAAABB" |> Seq.map string |> Seq.toArray

    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create(durations, "hours"),
        ReadOnlySeries.Create(sites, "site"),
        ReadOnlySeries.Create(people, "person"),
        ReadOnlySeries.Create(observed, "missed")
    )

let private plans =
    let features =
        Features.Combine(
            hours.ImputeMean().Standardize(),
            site.Trim().Treatment(reference = "A", unknownLevel = "Other")
        )

    [| for penalty in [ 0.1; 10. ] -> features.Then(Classifiers.Logistic(penalty)) |]

let private search = ThresholdSearch(ValidationScore.TotalCost(LabelRule(), 1., 4.))
let private outer = Splits.GroupKFold(4, people, shuffle = false)

let private inner (rows: Collections.Generic.IReadOnlyList<int>) =
    let groups = [| for row in rows -> people[row] |]
    Splits.GroupKFold(3, groups, shuffle = false) :> ValidationSplit

[<Fact>]
let EachOuterFoldMatchesASearchOnItsTrainingRowsAlone () =
    let options = FitOptions(Seed = 1729UL, MaxDegreeOfParallelism = 2)
    let report = FrameValidation.EvaluateThreshold(plans, visits, outcome, outer, inner, search, options, person)
    let mutable falseAlarms = 0
    let mutable misses = 0

    for fold in 0 .. outer.Folds - 1 do
        let choice = report.Selections[fold]
        let test = Seq.toArray choice.TestRows
        let train = Array.except test [| 0 .. visits.RowCount - 1 |]

        let selected =
            FrameValidation.SelectThreshold(
                plans = plans,
                data = visits.TakeRows train,
                target = outcome,
                split = inner train,
                search = search,
                options = FitOptions(Seed = choice.Seed)
            )

        Assert.Equal(selected.BestIndex, choice.BestIndex)
        Assert.Equal(selected.LabelRule, choice.LabelRule)
        let query = visits.TakeRows test
        let decisions = selected.PredictLabels query

        Assert.Equal<float>(
            selected.ProbabilityModel.PredictProbabilities query,
            report.ProbabilityModels[fold].PredictProbabilities query
        )

        Assert.Equal<float>(decisions, [| for row in test -> report.Decisions[row] |])

        for row, decision in Array.zip test decisions do
            if decision = 1. && observed[row] = 0. then falseAlarms <- falseAlarms + 1

            if decision = 0. && observed[row] = 1. then misses <- misses + 1

    let decisions = Seq.toArray report.Decisions
    let counts = Metrics.DecisionsFromLabels(ReadOnlySpan observed, ReadOnlySpan decisions, LabelRule())
    Assert.Equal(falseAlarms, counts.FalsePositives)
    Assert.Equal(misses, counts.FalseNegatives)
    Assert.Equal(float falseAlarms + 4. * float misses, report.Outer.PooledScore)
    Assert.True(falseAlarms > 0 && misses > 0)

[<Fact>]
let TheSavedSelectionMakesTheSameDecisions () =
    let selected = FrameValidation.SelectThreshold(plans, visits, outcome, inner [| 0..23 |], search, splitKey = person)
    use file = new MemoryStream()
    selected.Save file
    file.Position <- 0L
    let loaded = FittedFrameLogistic.Load file
    Assert.Equal(selected.LabelRule, loaded.LabelRule)
    Assert.NotEqual(selected.LabelRule, selected.ProbabilityModel.LabelRule)
    Assert.Equal<float>(selected.ProbabilityModel.PredictProbabilities visits, selected.PredictProbabilities visits)
    Assert.Equal<float>(selected.PredictProbabilities visits, loaded.PredictProbabilities visits)
    Assert.Equal<float>(selected.PredictLabels visits, loaded.PredictLabels visits)

[<Fact>]
let InvalidAndCanceledRequestsFail () =
    let reversed = ThresholdSearch(ValidationScore.TotalCost(LabelRule(0., 1.), 1., 4.))

    Assert.Throws<ArgumentException>(
        "search",
        fun () -> FrameValidation.SelectThreshold(plans, visits, outcome, outer, reversed) |> ignore
    )
    |> ignore

    Assert.Throws<ArgumentException>(
        "plans",
        fun () -> FrameValidation.EvaluateThreshold([||], visits, outcome, outer, inner, search) |> ignore
    )
    |> ignore

    use source = new CancellationTokenSource()

    let cancel rows =
        source.Cancel()
        inner rows

    let canceled =
        Assert.Throws<OperationCanceledException>(fun () ->
            FrameValidation.EvaluateThreshold(
                plans,
                visits,
                outcome,
                outer,
                cancel,
                search,
                cancellationToken = source.Token
            )
            |> ignore)

    Assert.Equal(source.Token, canceled.CancellationToken)

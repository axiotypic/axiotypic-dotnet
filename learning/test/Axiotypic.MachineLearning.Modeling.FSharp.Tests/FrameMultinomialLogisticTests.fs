// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Modeling.FSharp.Tests.FrameMultinomialLogisticTests

open System
open Axiotypic.DataFrames
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Statistics
open Xunit

let private hours = Col.Named<float>("hours")
let private site = Col.Named<string>("site")
let private person = Col.Named<int>("person")
let private arrival = Col.Named<string>("arrival")

let private people = [| 1; 1; 2; 2; 3; 3; 4; 4; 5; 5; 6; 6 |]

let private arrivals =
    [|
        "late"
        "missed"
        "missed"
        "missed"
        "late"
        "on time"
        "on time"
        "late"
        "on time"
        "on time"
        "on time"
        "missed"
    |]

// The visits, plans and results of the example in the package's README.
let private visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create(people, "person"),
        ReadOnlySeries.Create([| 3.; 1.5; 0.5; 2.; 2.5; 3.5; 4.; 2.5; 3.5; 4.; 4.; nan |], "hours"),
        ReadOnlySeries.Create([| "B"; "A"; "B"; "A"; "B"; "A"; "B"; "A"; "A"; "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create(arrivals, "arrival")
    )

let private next =
    ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "C" |], "site"), ReadOnlySeries.Create([| nan |], "hours"))

let private classes = ClassLabels("on time", "late", "missed")

let private planOf (penalty: float) =
    Features
        .Combine(hours.ImputeMean().Standardize(), site.Trim().Treatment(reference = "A", unknownLevel = "Other"))
        .Then(Classifiers.MultinomialLogistic(classes, penalty = penalty))

let private byPerson = Splits.GroupKFold(3, people, shuffle = false)

[<Fact>]
let TheProbabilitiesHaveOneColumnPerClass () =
    let plan = planOf 1.
    let fit = plan.Fit(visits, target = arrival, splitKey = person)
    Assert.Equal<string>([| "on time"; "late"; "missed" |], fit.Classes.Labels)
    let probabilities = fit.PredictProbabilities visits
    Assert.Equal<nativeint>([| 12n; 3n |], probabilities.Lengths.ToArray())
    let values = Array.zeroCreate<float> 36
    fit.PredictProbabilitiesInto(visits, Span values)
    let rows = values |> Array.chunkBySize 3
    let labels = fit.PredictLabels visits

    for row in 0..11 do
        for k in 0..2 do
            Assert.Equal(rows[row][k], probabilities[ReadOnlySpan<nativeint> [| nativeint row; nativeint k |]])

        Assert.Equal(1., Array.sum rows[row], 1e-14)
        Assert.Equal(classes.Labels[Array.IndexOf(rows[row], Array.max rows[row])], labels[row])

[<Fact>]
let AnUnknownLabelIsRejectedAtItsRow () =
    let wrong = Array.copy arrivals
    wrong[4] <- "Late"
    let data = visits.WithColumn(ReadOnlySeries.Create(wrong, "arrival"))
    let error = Assert.Throws<ArgumentException>(fun () -> (planOf 1.).Fit(data, arrival) |> ignore)
    Assert.Contains("'arrival'", error.Message)
    Assert.Contains("row 4", error.Message)

[<Fact>]
let TheSearchMatchesSeparateValidation () =
    let scores = ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy)
    let plans = [ for penalty in [ 1.; 0.1; 0.01 ] -> planOf penalty ]
    let chosen = FrameValidation.SelectBest(scores, plans, visits, arrival, byPerson, splitKey = person)

    plans
    |> List.iteri (fun i plan ->
        let report = FrameValidation.CrossValidate(scores, plan, visits, arrival, byPerson, splitKey = person)
        Assert.Equal(report.PooledScore, chosen.Scores[i].PooledScore)
        Assert.Equal<int>(report.FoldAssignments, chosen.Best.FoldAssignments))

    // The README gives these numbers.
    Assert.Equal(1, chosen.BestIndex)
    let near (expected: float list) (actual: float seq) =
        for a, b in Seq.zip expected actual do
            Assert.Equal(a, b, 0.0005)

    near [ 0.780; 0.631; 0.937 ] [ for score in chosen.Scores -> score.PooledScore ]
    let heldOut row = [ for k in 0n .. 2n -> chosen.Best.Probabilities[ReadOnlySpan<nativeint> [| row; k |]] ]
    near [ 0.351; 0.559; 0.090 ] (heldOut 0n)
    near [ 0.; 0.788; 0.212 ] (heldOut 2n)
    near [ 0.066; 0.059; 0.875 ] (heldOut 7n)
    Assert.Equal(0.75, chosen.Best.Metrics[1].PooledScore.Value)
    let chances = chosen.Model.PredictProbabilities next
    near [ 0.198; 0.377; 0.424 ] [ for k in 0n .. 2n -> chances[ReadOnlySpan<nativeint> [| 0n; k |]] ]
    Assert.Equal<string>([| "missed" |], chosen.Model.PredictLabels next)

[<Fact>]
let ARowInTestCannotChangeWhatTheFoldLearned () =
    let split = Splits.FromAssignments([| -1; -1; -1; -1; -1; -1; -1; -1; -1; -1; -1; 0 |])
    let scores = ValidationScores(ValidationScore.LogLoss, KeepModels = true)

    let fit (extreme: float) (place: string) =
        let durations = [| 3.; 1.5; 0.5; 2.; 2.5; 3.5; 4.; 2.5; 3.5; 4.; 4.; extreme |]
        let sites = [| "B"; "A"; "B"; "A"; "B"; "A"; "B"; "A"; "A"; "B"; "A"; place |]

        let data =
            visits
                .WithColumn(ReadOnlySeries.Create(durations, "hours"))
                .WithColumn(ReadOnlySeries.Create(sites, "site"))

        FrameValidation.CrossValidate(scores, planOf 1., data, arrival, split).FoldModels[0]

    let high = fit 1000. "C"
    let low = fit -1000. "D"
    Assert.Equal<float>(high.Model.Intercepts.ToArray(), low.Model.Intercepts.ToArray())
    let probabilities (model: FittedFrameMultinomialLogistic) =
        let values = Array.zeroCreate<float> 36
        model.PredictProbabilitiesInto(visits, Span values)
        values
    Assert.Equal<float>(probabilities high, probabilities low)

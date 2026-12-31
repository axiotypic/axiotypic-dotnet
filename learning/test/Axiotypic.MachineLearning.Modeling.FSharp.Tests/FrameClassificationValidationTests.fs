// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Modeling.FSharp.Tests.FrameClassificationValidationTests

open System
open Axiotypic.DataFrames
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Statistics
open Xunit

let private outcome = Col.Named<float>("returned")
let private hours = Col.Named<float>("hours")
let private site = Col.Named<string>("site")

let private visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 0.; 2.; nan; 2. |], "hours"),
        ReadOnlySeries.Create([| "A"; "B"; "A"; "B" |], "site"),
        ReadOnlySeries.Create([| 0.; 1.; 1.; 0. |], "returned")
    )

let private plan =
    let features =
        Features.Combine(
            hours.ImputeMean().Standardize(),
            site.Trim().Treatment(reference = "A", unknownLevel = "Other")
        )

    features.Then(Classifiers.Logistic(penalty = 1.))

[<Fact>]
let HeldOutVisitsMatchTheFitOnTheOtherPerson () =
    let split = Splits.GroupKFold(2, [| 10; 10; 20; 20 |], shuffle = false)
    let scores = ValidationScores(ValidationScore.BrierScore, KeepModels = true)
    let report = FrameValidation.CrossValidate(scores, plan, visits, outcome, split)
    let training = visits.SliceRows(2, 2)
    let test = visits.SliceRows(0, 2)
    let direct = plan.Fit(training, outcome)
    let model = report.FoldModels[report.FoldAssignments[0]]
    Assert.Equal<float>(direct.PredictProbabilities(test), report.Predictions |> Seq.take 2)
    Assert.Equal<float>(direct.PredictLabels(test), model.PredictLabels(test))

    let weights = [| 1.; 2.; 3.; 4. |]
    let weighted = scores.WithWeights(weights, WeightUse.ScoreOnly)
    let scored = FrameValidation.CrossValidate(weighted, plan, visits, outcome, split)
    Assert.Equal<float>(report.Predictions, scored.Predictions)
    let actual = [| 0.; 1.; 1.; 0. |]
    let predicted = report.Predictions |> Seq.toArray
    let expected = Metrics.BrierScore(ReadOnlySpan actual, ReadOnlySpan predicted, ReadOnlySpan weights)
    Assert.Equal(expected, scored.PooledScore)

    let options = FitOptions(Seed = 1729UL, MaxDegreeOfParallelism = 2)
    let repeated =
        FrameValidation.CrossValidateRepeated(
            scores = weighted,
            classifier = plan,
            data = visits,
            target = outcome,
            split = Splits.Repeat(split, 2),
            options = options
        )
    Assert.Equal<int>([| 2; 2; 2; 2 |], repeated.TestCounts)

    for prediction in repeated.Predictions do
        let run = repeated.Repetitions[prediction.Repetition]
        Assert.Contains(prediction.Row, run.Splits[prediction.Split].TestRows)
        Assert.Equal(report.Predictions[prediction.Row], prediction.Value)
        Assert.Equal(expected, run.PooledScore)

[<Fact>]
let EachTrainingSetNeedsBothLabels () =
    let split = Splits.FromAssignments([| 1; 0; 0; 1 |])
    let scores = ValidationScores(ValidationScore.BrierScore)
    let error =
        Assert.Throws<ArgumentException>(fun () ->
            FrameValidation.CrossValidate(scores, plan, visits, outcome, split) |> ignore)
    Assert.Contains("fold 0", error.Message)
    Assert.Contains("class 1", error.Message)

[<Fact>]
let AnUnannotatedRidgePlanStillResolvesToTheOriginalOverloads () =
    let split = Splits.FromAssignments([| -1; -1; -1; 0 |])
    let metric = RegressionMetric(fun y p -> Metrics.RootMeanSquaredError(y, p))
    let validate regressor = FrameValidation.CrossValidate(regressor, visits, outcome, split, metric)
    let draws = Splits.Repeat(split, 2)
    let repeat regressor = FrameValidation.CrossValidateRepeated(regressor, visits, outcome, draws)
    let measures = ValidationScores(ValidationScore.RootMeanSquaredError)
    let repeatNamed regressor =
        FrameValidation.CrossValidateRepeated(
            plan = regressor,
            data = visits,
            target = outcome,
            split = draws,
            scores = measures
        )
    let ridge = Features.Combine(hours.ImputeMean()).Then(Regressors.Ridge 1.)
    let expected = (validate ridge).PooledScore
    Assert.Equal(expected, (repeat ridge).MeanPooledScore)
    Assert.Equal(expected, (repeatNamed ridge).MeanPooledScore)

[<Fact>]
let AFunctionWithoutTypesStillResolvesToAPlanForTwoLabels () =
    let split = Splits.GroupKFold(2, [| 10; 10; 20; 20 |], shuffle = false)
    let scores = ValidationScores ValidationScore.BrierScore
    // No argument has a type here. The package consumer tests check the same call with F# 11.
    let validate classifier data target = FrameValidation.CrossValidate(scores, classifier, data, target, split)
    let expected = FrameValidation.CrossValidate(scores, plan, visits, outcome, split, FitOptions())
    Assert.Equal<float>(expected.Predictions, (validate plan visits outcome).Predictions)

[<Fact>]
let ANamedClassifierWithoutATypeIsTheOneForTwoLabels () =
    let chain (inputs: FeaturePlan) named = inputs.Then(classifier = named)
    let classifier = Classifiers.Logistic 1.
    Assert.Same(classifier, (chain (Features.Combine(Col.Named<float>("hours").ImputeMean())) classifier).Classifier)

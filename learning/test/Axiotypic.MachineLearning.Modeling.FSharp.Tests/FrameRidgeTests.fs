// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Modeling.FSharp.Tests.FrameRidgeTests

open System
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Xunit

let private hours = Col.Named<float>("hours")
let private site = Col.Named<string>("site")
let private score = Col.Named<float>("score")
let private rmse = RegressionMetric(fun y p -> Metrics.RootMeanSquaredError(y, p))
let private numeric = Features.Combine(hours.ImputeMean().Standardize()).Then(Regressors.Ridge 1.)

let private visits (x: float array) (y: float array) =
    ReadOnlyDataFrame.Create(ReadOnlySeries.Create(x, "hours"), ReadOnlySeries.Create(y, "score"))

[<Fact>]
let Case005UsesTheTrainingMeanAndAnUnscaledIndicator () =
    let data =
        (visits [| 0.; 2.; 0.; 2.; nan |] [| 5.; 8.; 6.; 7.; 6. |])
            .WithColumn(ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"))

    let features =
        Features.Combine(
            hours.ImputeMean().Standardize(),
            site.Trim().Treatment(reference = "A", levels = [| "A"; "B" |])
        )

    let plan = features.Then(Regressors.Ridge(penalty = 1.))
    let split = Splits.FromAssignments([| -1; -1; -1; -1; 0 |])
    let report = FrameValidation.CrossValidateWithModels(plan, data, score, split, rmse)
    let fit = Assert.Single(report.FoldModels)
    Assert.Equal(6.25, report.Predictions[4], 1e-12)
    Assert.Equal(0.25, report.PooledScore, 1e-12)
    Assert.Equal(6.25, fit.Model.Intercept, 1e-12)
    Assert.Equal(0.5, fit.Model.Slopes[1], 1e-12)
    Assert.Equal("site[B]", fit.Encoder.Schema.Columns[1].DisplayName)
    let direct = plan.Fit(data.SliceRows(0, 4), target = score)
    let predictors = data.SelectColumns(site, hours)
    let destination = Array.zeroCreate<float> 5
    direct.PredictInto(predictors, Span destination)
    Assert.Equal<float>(fit.Predict(data), destination)
    Assert.Equal(6.25, destination[4], 1e-12)

[<Fact>]
let TheHeldOutExtremeCannotChangeTraining () =
    let fit extreme =
        let data = visits [| 0.; 2.; extreme |] [| 5.; 7.; 6. |]
        let split = Splits.FromAssignments([| -1; -1; 0 |])
        let report = FrameValidation.CrossValidateWithModels(numeric, data, score, split, rmse)
        let fitted = Assert.Single(report.FoldModels)
        let branch = Assert.IsType<FittedNumericFeature>(fitted.Encoder.Features[0])
        Assert.Equal(1., branch.FillValue)
        Assert.Equal(1., (nonNull branch.Standardizer).Means[0])
        Assert.Equal(1., (nonNull branch.Standardizer).Scales[0])
        fitted

    let positive = fit 1000.
    let negative = fit -1000.
    Assert.Equal(positive.Model.Intercept, negative.Model.Intercept)
    Assert.Equal(positive.Model.Slopes[0], negative.Model.Slopes[0])

[<Fact>]
let EachForwardFitSkipsTheGapAndReturnsTheSourcePosition () =
    let data = visits [| 0.; 2.; 1000.; 3.; 4. |] [| 1.; 2.; 3.; 4.; 5. |]

    let sequence = Splits.FromRows([| RowSplit(5, [| 0; 1 |], [| 3 |]); RowSplit(5, [| 0; 1; 2 |], [| 4 |]) |])

    let scores = ValidationScores(ValidationScore.MeanAbsoluteError, KeepModels = true)
    let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 2)
    let report = FrameValidation.CrossValidateRepeated(numeric, data, score, sequence, scores, options)
    let run = Assert.Single(report.Repetitions)
    Assert.Equal<int>([| 3; 4 |], report.Predictions |> Seq.map _.Row)
    let first = Assert.IsType<FittedNumericFeature>(run.FoldModels[0].Encoder.Features[0])
    let second = Assert.IsType<FittedNumericFeature>(run.FoldModels[1].Encoder.Features[0])
    Assert.Equal(1., first.FillValue)
    Assert.Equal(334., second.FillValue)

[<Fact>]
let AnUnseenSiteFailsTheWholeRun () =
    let data = (visits [| 0.; 2.; 1. |] [| 5.; 7.; 6. |]).WithColumn(ReadOnlySeries.Create([| "A"; "B"; "C" |], "site"))

    let plan = Features.Combine(site.Trim().Treatment("A")).Then(Regressors.Ridge 1.)
    let split = Splits.FromAssignments([| -1; -1; 0 |])

    let error =
        Assert.Throws<InvalidOperationException>(fun () ->
            FrameValidation.CrossValidate(plan, data, score, split, rmse) |> ignore)

    Assert.Contains("site", error.Message)
    Assert.Contains("row 2", error.Message)

[<Fact>]
let PredictionPreservesTheDestinationOnOverflowAndRejectsAliasing () =
    let plan = Features.Combine(hours.ImputeMean()).Then(Regressors.Ridge 1.)
    let fitted = plan.Fit(visits [| -1.; 1. |] [| -3.; 3. |], score)
    let values = [| 1.; Double.MaxValue |]
    let data = visits values [| 0.; 0. |]
    let output = [| 7.; 8. |]

    Assert.Throws<OverflowException>(fun () -> fitted.PredictInto(data, Span output)) |> ignore

    Assert.Equal<float>([| 7.; 8. |], output)

    Assert.Throws<ArgumentException>("destination", fun () -> fitted.PredictInto(data, Span values)) |> ignore

    Assert.Equal<float>([| 1.; Double.MaxValue |], values)
    let empty = data.SliceRows(0, 0)
    Assert.Empty(fitted.Predict(empty))
    fitted.PredictInto(empty, Span<float>.Empty)

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Checks the ways to ask for scores and fold models, with the values in the package guide. ValidationRequestTests.cs
/// has the same checks in C#.
module Axiotypic.MachineLearning.FSharp.Tests.ValidationRequestTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Axiotypic.Numerics.LinearAlgebra
open Xunit

let private column (data: float[]) = Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let private rootMeanSquaredError =
    RegressionMetric(fun targets predictions -> Metrics.RootMeanSquaredError(targets, predictions))

let private byRow = Splits.KFold(3, shuffle = false)
let private plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 3.))
let private x = column [| -1.; 0.; 1. |]
let private y = [| 1.; 4.; 4. |]

let private names (report: CrossValidationResult) = [ for metric in report.Metrics -> metric.Score.Name ]

let private same (expected: CrossValidationResult) (actual: CrossValidationResult) =
    Assert.Equal<int>(Seq.toArray expected.FoldAssignments, actual.FoldAssignments)
    Assert.Equal<float>(Seq.toArray expected.Predictions, actual.Predictions)
    Assert.Equal<float>(Seq.toArray expected.FoldScores, actual.FoldScores)
    Assert.Equal(expected.PooledScore, actual.PooledScore)

[<Fact>]
let ``keeping the models changes no score and gives the model of each row`` () =
    let plain = Validation.CrossValidate(ValidationScores ValidationScore.RootMeanSquaredError, plan, x, y, byRow)
    let keep = ValidationScores(ValidationScore.RootMeanSquaredError, KeepModels = true)
    let kept = Validation.CrossValidate(keep, plan, x, y, byRow)
    same plain kept
    same plain (Validation.CrossValidateWithModels(plan, x, y, byRow))
    Assert.Empty plain.FoldModels
    Assert.Equal(1.944, kept.PooledScore, 0.0005)

    // The other rows have standardized features −1 and 1 and targets 1 and 4, so the slope is 3 / (2 + 3).
    let model = kept.FoldModels[kept.FoldAssignments[2]]
    Assert.Equal(0.6, model.Model.Slopes[0], 1e-12)
    Assert.Equal(kept.Predictions[2], model.Predict(column [| 1. |])[0])

[<Fact>]
let ``a classifier is scored with a named measure or by default with its root`` () =
    let visits = column [| 1.; 2.; 3.; 4.; 5.; 6. |]
    let outcomes = [| 1.; 0.; 0.; 1.; 0.; 1. |]
    let baseline = Classifiers.PositiveShare()
    let split = Splits.KFold 6
    let brier = Validation.CrossValidate(ValidationScores ValidationScore.BrierScore, baseline, visits, outcomes, split)
    let byDefault = Validation.CrossValidate(baseline, visits, outcomes, split)
    Assert.Equal(0.4, brier.Predictions[0], 1e-15)
    Assert.Equal(0.36, brier.PooledScore, 1e-15)
    Assert.Equal(0.6, byDefault.PooledScore, 1e-15)
    Assert.Equal<string list>([ "BrierScore" ], names brier)
    Assert.Equal<string list>([ "RootMeanSquaredError" ], names byDefault)
    Assert.Contains("RootMeanSquaredError", byDefault.ToString(), StringComparison.Ordinal)

    let unnamed = Validation.CrossValidate(baseline, visits, outcomes, split, rootMeanSquaredError)
    Assert.Empty unnamed.Metrics
    Assert.DoesNotContain("RootMeanSquaredError", unnamed.ToString(), StringComparison.Ordinal)

[<Fact>]
let ``documents and sparse counts name the default measure`` () =
    let orders = [ "red apple"; "green apple"; "red pear"; "green pear plum"; "red plum"; "fig apple" ]
    let prices = [| 1.; 2.; 3.; 4.; 6.; 2.5 |]
    let text = TextPipeline.Start(Transforms.CountWords(minDocuments = 2)).Then(Regressors.SparseRidge(penalty = 1.))
    let split = Splits.FromAssignments [| 0; -1; -1; 0; -1; -1 |]
    let scores = ValidationScores(ValidationScore.RootMeanSquaredError)
    let named = Validation.CrossValidate(scores, text, orders, prices, split)
    let byDefault = Validation.CrossValidate(text, orders, prices, split)
    same named byDefault
    Assert.Equal<string list>(names named, names byDefault)
    Assert.Equal(3.375, named.Predictions[0], 0.0005)

    let counts =
        SparseMatrix.FromCoordinates(
            3,
            1,
            ReadOnlySpan [| 0; 1; 2 |],
            ReadOnlySpan [| 0; 0; 0 |],
            ReadOnlySpan [| 2.; 1.; 3. |]
        )
    let sparse = Regressors.SparseRidge(penalty = 1.)
    let named = Validation.CrossValidate(scores, sparse, counts, y, byRow)
    let byDefault = Validation.CrossValidate(sparse, counts, y, byRow)
    same named byDefault
    Assert.Equal<string list>(names named, names byDefault)

// These functions give no type for the plan, the data or the split. They must keep compiling.
let private validate plan features targets split = Validation.CrossValidate(plan, features, targets, split)

let private validateWithOptions plan features targets split (options: FitOptions) =
    Validation.CrossValidate(plan, features, targets, split, options)

let private validateWith (metric: RegressionMetric) plan features targets split =
    Validation.CrossValidate(plan, features, targets, split, metric)

let private keep plan features targets split = Validation.CrossValidateWithModels(plan, features, targets, split)

[<Fact>]
let ``functions that give no types still compile and accept any split`` () =
    let options = FitOptions(Seed = 1UL)
    let reports =
        [
            validate plan x y byRow
            validateWithOptions plan x y byRow options
            keep plan x y byRow
            Validation.CrossValidate(plan, x, y, byRow, null)
            Validation.CrossValidate(plan, x, y, byRow, null, CancellationToken.None)
            Validation.CrossValidate(plan = plan, features = x, targets = y, split = byRow, options = options)
        ]
    for report in reports do
        same reports.Head report
        Assert.Equal<string list>([ "RootMeanSquaredError" ], names report)
    let unnamed = validateWith rootMeanSquaredError plan x y byRow
    same reports.Head unnamed
    Assert.Empty unnamed.Metrics
    Assert.Equal(0, (validate plan x y (Splits.FromAssignments [| -1; -1; 0 |])).FoldAssignments[2])

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Learning.FSharp.Tests.TextPipelineTests

open System
open Axiotypic.Learning
open Xunit

let private documents = [ "red apple"; "green apple"; "red pear"; "green pear plum"; "red plum"; "fig apple" ]
let private targets = [| 1.; 2.; 3.; 4.; 6.; 2.5 |]

[<Fact>]
let ``word counts take an F# list`` () =
    let counter = Transforms.CountWords(minDocuments = 2).Fit documents
    Assert.Equal<string seq>([ "apple"; "green"; "pear"; "plum"; "red" ], counter.Words)
    let counts = counter.Transform [ "Red, red fig" ]
    Assert.Equal(2., counts[0, 4])
    Assert.Equal(1, counts.StoredCount)

[<Fact>]
let ``a pipeline fits and predicts from documents`` () =
    // One word in one of two documents. With x̄ = 1/2, Σ(x − x̄)² = 1/2 and Σ(x − x̄)y = 1, so the slope is 1 / (1/2 + 1/2)
    // and the intercept 2 − 1/2.
    let plan = TextPipeline.Start(Transforms.CountWords()).Then(Regressors.SparseRidge(penalty = 0.5))
    let model = plan.Fit([ "yes"; "" ], ReadOnlySpan [| 3.; 1. |])
    let predictions = model.Predict [ "Yes yes!"; "no" ]
    Assert.Equal(3.5, predictions[0], 12)
    Assert.Equal(1.5, predictions[1], 12)
    Assert.Null model.Scaler

    // With a scale of 1/2, the values are 2 and 0. Now Σ(x − x̄)² = 2 and Σ(x − x̄)y = 2, so the slope is 2 / (2 + 0.5).
    let scaled =
        TextPipeline
            .Start(Transforms.CountWords())
            .Then(Transforms.ScaleSparse())
            .Then(Regressors.SparseRidge(penalty = 0.5))
            .Fit([ "yes"; "" ], ReadOnlySpan [| 3.; 1. |])

    Assert.Equal(0.8, scaled.Model.Slopes[0], 12)
    Assert.Equal(2.8, scaled.Predict([ "yes" ])[0], 12)

[<Fact>]
let ``cross validation takes documents`` () =
    // TextPipelineTests.cs explains the value.
    let plan = TextPipeline.Start(Transforms.CountWords(minDocuments = 2)).Then(Regressors.SparseRidge(penalty = 1.))
    let split = Splits.FromAssignments [| 0; -1; -1; 0; -1; -1 |]
    let report = Validation.CrossValidate(plan, documents, targets, split)
    Assert.Equal(3.375, report.Predictions[0], 7)
    Assert.Equal(3.375, report.Predictions[3], 7)

    let meanAbsoluteError = RegressionMetric(fun targets predictions -> Metrics.MeanAbsoluteError(targets, predictions))

    let again = Validation.CrossValidate(plan, documents, targets, split, meanAbsoluteError, FitOptions(Seed = 1UL))
    Assert.Equal((2.375 + 0.625) / 2., again.PooledScore, 7)

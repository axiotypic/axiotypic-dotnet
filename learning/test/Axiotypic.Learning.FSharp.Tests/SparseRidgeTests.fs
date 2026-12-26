// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Learning.FSharp.Tests.SparseRidgeTests

open System
open Axiotypic.Learning
open Axiotypic.Numerics
open Xunit

let private ones (rows: int) (rowIndices: int array) =
    let columns = Array.create rowIndices.Length 1
    let values = Array.create rowIndices.Length 1.
    SparseMatrix.FromCoordinates(rows, 3, ReadOnlySpan rowIndices, ReadOnlySpan columns, ReadOnlySpan values)

[<Fact>]
let ``sparse ridge fits and predicts from a sparse matrix`` () =
    // Column 1 holds a one in two rows of four, and the others are empty. With x̄ = 1/2, Σ(x − x̄)² = 1 and
    // Σ(x − x̄)y = 4, so the slope is 4 / (1 + 1).
    let targets = [| 5.; 1.; 5.; 1. |]
    let model = Regressors.SparseRidge(penalty = 1.).Fit(ones 4 [| 0; 2 |], ReadOnlySpan targets)
    let slopes = model.Slopes.ToArray()
    Assert.Equal(2., model.Intercept, 12)
    Assert.Equal(0., slopes[0])
    Assert.Equal(2., slopes[1], 12)
    Assert.Equal(0., slopes[2])
    Assert.True(model.Iterations > 0 && model.ErrorBound <= 1e-8)

    let predictions = model.Predict(ones 2 [| 1 |])
    Assert.Equal(2., predictions[0], 12)
    Assert.Equal(4., predictions[1], 12)

[<Fact>]
let ``cross validation accepts a sparse matrix`` () =
    // Without row 0, the other rows give x̄ = 1/3, Σ(x − x̄)² = 2/3 and Σ(x − x̄)y = 8/3, so the slope is 1.6 and the
    // intercept 7/3 − 1.6/3 = 1.8. Row 0 then gets 3.4. Row 1 gets 2.6 in the same way.
    let targets = [| 5.; 1.; 5.; 1. |]
    let plan = Regressors.SparseRidge(penalty = 1.)
    let features = ones 4 [| 0; 2 |]
    let options = FitOptions(Seed = 42UL)

    let report = Validation.CrossValidate(plan, features, targets, Splits.KFold(folds = 4), options)

    for row in 0..3 do
        Assert.Equal((if targets[row] = 5. then 3.4 else 2.6), report.Predictions[row], 12)

    Assert.Equal(1.6, report.PooledScore, 12)

    let meanAbsoluteError = RegressionMetric(fun targets predictions -> Metrics.MeanAbsoluteError(targets, predictions))

    let again = Validation.CrossValidate(plan, features, targets, Splits.KFold(folds = 4), meanAbsoluteError, options)

    Assert.Equal<int seq>(report.FoldAssignments, again.FoldAssignments)
    Assert.Equal(1.6, again.MeanFoldScore, 12)

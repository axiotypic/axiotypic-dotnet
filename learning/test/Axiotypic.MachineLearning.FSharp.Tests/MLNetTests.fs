// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.MLNetTests

open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.MLNet
open Microsoft.ML
open Xunit

let private matrix (rows: int) (values: double[]) =
    Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint rows; nativeint (values.Length / rows) |]))

// Single holds 16,777,216 but not the next whole number.
let private target = 16_777_217.

[<Fact>]
let AFitToTheMatrixAndAFitToAViewKeepADoubleTarget () =
    let x = matrix 1 [| 1. |]
    let direct = Regressors.Mean().Fit(x, [| target |])
    let fromView = Regressors.Mean().Fit(DataViews.FromMatrix(x, [| target |]))

    Assert.Equal(target, direct.Predict(x)[0])
    Assert.Equal(target, fromView.Predict(x)[0])

[<Fact>]
let AnEvaluatorReadsALabelThatTheCallerRounds () =
    let x = matrix 1 [| 1. |]
    let model = Regressors.Mean().Fit(x, [| target - 1. |])
    let test = DataViews.FromMatrix(x, [| target |])
    let scored = ScoredDataView(test, model).WithSingleLabel()

    let metrics = MLContext(seed = 1).Regression.Evaluate(scored, labelColumnName = "SingleLabel")

    Assert.Equal(0., metrics.MeanAbsoluteError)
    Assert.Equal(1., Metrics.MeanAbsoluteError(ReadOnlySpan [| target |], ReadOnlySpan(model.Predict(test))))

[<Fact>]
let ANamedModelRefusesSwappedSlots () =
    // The rows lie on y = 1 + 2 km + 3 parcels.
    let names = [| "km"; "parcels" |]

    let train = DataViews.FromMatrix(matrix 4 [| 0.; 0.; 1.; 0.; 0.; 1.; 1.; 1. |], [| 1.; 3.; 4.; 6. |], names)

    let model = Regressors.OrdinaryLeastSquares().Fit(train)
    let named = model.WithFeatureNames(train)
    let query = DataViews.FromMatrix(matrix 1 [| 5.; 2. |], featureNames = names)
    let unnamed = DataViews.FromMatrix(matrix 1 [| 5.; 2. |])

    let swapped = DataViews.FromMatrix(matrix 1 [| 2.; 5. |], featureNames = Array.rev names)

    Assert.Equal(17., named.Predict(query)[0], 1e-9)
    Assert.Equal(17., model.Predict(unnamed)[0], 1e-9)
    Assert.Throws<ArgumentException>("features", fun () -> named.Predict(swapped) |> ignore) |> ignore
    Assert.Throws<ArgumentException>("features", fun () -> named.Predict(unnamed) |> ignore) |> ignore

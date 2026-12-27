// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Learning.FSharp.Tests.PlanSelectionTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.Learning
open Axiotypic.Numerics
open Xunit

let private column (data: double[]) = Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

// One column that holds a one in each of these rows.
let private ones (rows: int) (rowIndices: int array) =
    let columns = Array.create rowIndices.Length 0
    let values = Array.create rowIndices.Length 1.
    SparseMatrix.FromCoordinates(rows, 1, ReadOnlySpan rowIndices, ReadOnlySpan columns, ReadOnlySpan values)

let private rootMeanSquaredError =
    RegressionMetric(fun targets predictions -> Metrics.RootMeanSquaredError(targets, predictions))

// Without row 0, the other rows give x̄ = 1/3, Σ(x − x̄)² = 2/3 and Σ(x − x̄)y = 8/3. A smaller penalty shrinks the
// slope less, and these targets lie exactly on a line, so the smallest penalty wins.
let private targets = [| 5.; 1.; 5.; 1. |]

[<Fact>]
let ``the best dense plan gives a model with its own properties`` () =
    // The type of the list turns each plan into the interface, so no element needs a cast.
    let plans: IRegressor<_> list = [ for penalty in [ 10.; 1.; 100. ] -> Regressors.Ridge penalty ]

    let selection =
        Validation.SelectBest(
            plans,
            column [| 1.; 0.; 1.; 0. |],
            targets,
            Splits.KFold 4,
            rootMeanSquaredError,
            BestScore.Smallest
        )

    // On all rows, Σ(x − x̄)² = 1 and Σ(x − x̄)y = 4, so the slope is 4 / (1 + 1).
    Assert.Equal(1, selection.BestIndex)
    Assert.Equal(2., selection.Model.Slopes[0], 12)
    Assert.Equal(1.6, selection.Scores[1].PooledScore, 12)
    Assert.Equal(3, selection.Scores.Count)

[<Fact>]
let ``the best sparse pipeline gives a model with its own properties`` () =
    let plans: ISparseRegressor<_> list =
        [
            for penalty in [ 40.; 4. ] ->
                SparsePipeline.Start(Transforms.ScaleSparse()).Then(Regressors.SparseRidge penalty)
        ]

    let selection =
        Validation.SelectBest(
            plans,
            ones 4 [| 0; 2 |],
            targets,
            Splits.KFold 4,
            rootMeanSquaredError,
            BestScore.Smallest,
            ComparedScore.MeanOfFolds,
            FitOptions(Seed = 42UL),
            CancellationToken.None
        )

    // The scale is 1/2 and the scaled values are 2, so Σ(x − x̄)² = 4 and the slope is 8 / (4 + 4).
    Assert.Equal(1, selection.BestIndex)
    Assert.Equal(42UL, selection.Seed)
    Assert.Equal(0.5, selection.Model.Scaler.Scales[0])
    Assert.Equal(1., selection.Model.Model.Slopes[0], 12)

[<Fact>]
let ``the best classifier gives a model with its own properties`` () =
    let y = [| 1.; 0.; 0.; 1.; 0.; 1. |]

    let dense: IBinaryClassifier<_> list = [ Classifiers.PositiveShare(); Classifiers.PositiveShare() ]

    let sparse: ISparseBinaryClassifier<_> list = [ Classifiers.PositiveShare() ]
    let x = column [| 1.; 2.; 3.; 4.; 5.; 6. |]
    let split = Splits.KFold 6

    for selection in
        [
            Validation.SelectBest(dense, x, y, split, rootMeanSquaredError, BestScore.Smallest)
            Validation.SelectBest(sparse, ones 6 [| 0; 3 |], y, split, rootMeanSquaredError, BestScore.Smallest)
        ] do
        Assert.Equal(0, selection.BestIndex)
        Assert.Equal(0.5, selection.Model.PositiveShare)
        Assert.Equal(0.6, selection.Scores[0].PooledScore, 15)

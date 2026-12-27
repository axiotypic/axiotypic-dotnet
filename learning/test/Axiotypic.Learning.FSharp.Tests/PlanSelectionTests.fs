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

[<Fact>]
let ``nested selection fits only the two training children and matches a manual search`` () =
    let x = [| 1.; 2.; 3.; 4.; 5.; 6. |]
    let y = [| 1.; 2.; 3.; 4.; 9.; 0. |]
    let child = [| 0; 1; 2; 0; 1; 2 |]
    let ridge penalty = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge penalty)
    let penalties = [| 1.; 10. |]
    let mutable fits = 0

    let plans =
        [
            for penalty in penalties ->
                { new IRegressor<FittedPipeline<RidgeRegressionModel>> with
                    member _.Fit(features, labels, options, token) =
                        fits <- fits + 1
                        (ridge penalty).Fit(features, labels, options, token)
                }
        ]

    let result =
        Validation.EvaluateSelection(
            plans,
            column x,
            y,
            Splits.GroupKFold(3, child, shuffle = false),
            (fun rows ->
                let groups = rows |> Seq.map (fun i -> child[i]) |> Seq.toArray
                Splits.GroupKFold(2, groups, shuffle = false) :> ValidationSplit),
            rootMeanSquaredError,
            BestScore.Smallest,
            options = FitOptions(Seed = 42UL)
        )

    Assert.Equal(15, fits)
    let pair i = [| i; i + 3 |]
    let features rows = rows |> Array.map (fun i -> x[i]) |> column
    let labels rows = rows |> Array.map (fun i -> y[i])
    let predictions = Array.zeroCreate 6

    for outer in 0..2 do
        let remaining =
            [|
                for i in 0..2 do
                    if i <> outer then i
            |]
        let train = Array.append remaining (remaining |> Array.map ((+) 3))
        let selection = result.Selections[outer]
        let options = FitOptions(Seed = selection.Seed)

        let score penalty =
            let predicted = Array.zeroCreate 4
            for inner in 0..1 do
                let kept = pair remaining[1 - inner]
                let model = (ridge penalty).Fit(features kept, labels kept, options)
                let held = model.Predict(features (pair remaining[inner]))
                predicted[inner] <- held[0]
                predicted[inner + 2] <- held[1]

            Metrics.RootMeanSquaredError(labels train, predicted)

        let errors = Array.map score penalties
        let best = if errors[0] <= errors[1] then 0 else 1
        Assert.Equal(best, selection.BestIndex)
        Assert.Equal(errors[best], selection.Scores[best].PooledScore)
        let model = (ridge penalties[best]).Fit(features train, labels train, options)
        let held = model.Predict(features (pair outer))
        predictions[outer] <- held[0]
        predictions[outer + 3] <- held[1]

    Assert.Equal<double>(predictions, result.Outer.Predictions)
    Assert.Equal(Metrics.RootMeanSquaredError(y, predictions), result.Outer.PooledScore)

[<Theory>]
[<InlineData(1)>]
[<InlineData(3)>]
let ``named measures preserve candidate and fold order with unequal folds`` (workers: int) =
    let x = column [| 0.; 0.; 0.; 0. |]
    let y = [| 0.; 10.; 10.; 10. |]
    let split = Splits.FromAssignments [| 0; 1; 1; 1 |]
    let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = workers)

    let plans =
        [
            for value in [ 12.; 0. ] ->
                { new IRegressor<MeanRegressionModel> with
                    member _.Fit(features, labels, settings, token) =
                        Regressors.Mean().Fit(features, Array.create labels.Length value, settings, token)
                }
        ]

    for comparison, expected in [ ComparedScore.Pooled, 0; ComparedScore.MeanOfFolds, 1 ] do
        let primary = ValidationScore("error", rootMeanSquaredError, BestScore.Smallest, comparison)
        let scores = ValidationScores(primary, ValidationScore.MeanAbsoluteError, ValidationScore.RSquared)
        let result = Validation.SelectBest(scores, plans, x, y, split, options)
        Assert.Equal(expected, result.BestIndex)
        Assert.Equal<double>([ 7.; 5. ], result.Scores |> Seq.map (fun p -> p.Metrics[0].MeanFoldScore))

        for plan in result.Scores do
            Assert.Equal<ValidationScore>(scores.All, plan.Metrics |> Seq.map (fun m -> m.Score))
            Assert.Equal<int>([ 1; 3 ], plan.Metrics[0].FoldScores |> Seq.map (fun f -> f.SampleCount))
            Assert.True(Double.IsNaN plan.Metrics[2].MeanFoldScore)

[<Theory>]
[<InlineData(1)>]
[<InlineData(3)>]
let ``one search scores four measures of the same probabilities in nine fits`` (workers: int) =
    let labels = [| 0.; 7.; 0.; 7.; 7.; 0.; 7.; 0. |]
    let x = column [| 1.; 2.; 3.; 4.; 5.; 6.; 7.; 8. |]
    let rule = LabelRule(0., 7.)
    let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = workers)
    let scores =
        ValidationScores(
            ValidationScore.LogLoss,
            ValidationScore.BrierScore,
            ValidationScore.AreaUnderRocCurve,
            ValidationScore.AveragePrecision
        )

    let mutable fits = 0
    let plan =
        { new IBinaryClassifier<PositiveShareClassificationModel> with
            member _.LabelRule = rule
            member _.Fit(features, targets, settings, token) =
                Interlocked.Increment(&fits) |> ignore
                Classifiers.PositiveShare(rule).Fit(features, targets, settings, token)
        }

    let split = Splits.KFold(4, shuffle = false)
    let result = Validation.SelectBest(scores, [ plan; plan ], x, labels, split, options)
    Assert.Equal(9, fits)
    Assert.Equal(0, result.BestIndex)
    let report = Validation.CrossValidate(scores, plan, x, labels, split, options)
    Assert.Equal<ValidationScore>(scores.All, report.Metrics |> Seq.map (fun m -> m.Score))
    Assert.Equal<double>(report.Predictions, result.Predictions)
    let nested =
        Validation.EvaluateSelection(
            scores,
            [ plan; plan ],
            x,
            labels,
            split,
            (fun _ -> Splits.KFold(2, shuffle = false) :> ValidationSplit),
            options
        )
    Assert.Equal<ValidationScore>(scores.All, nested.Outer.Metrics |> Seq.map (fun m -> m.Score))
    for selection in nested.Selections do
        Assert.Equal(0, selection.BestIndex)
        Assert.Equal(4, selection.Scores[0].Metrics.Count)

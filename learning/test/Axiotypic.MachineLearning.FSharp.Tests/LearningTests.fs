// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.LearningTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Statistics.GaussianProcesses
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Numerics.Optimization
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Numerics.Serialization
open Xunit

let private column (data: double[]) = Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let private plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 3.0))

[<Fact>]
let ``the fitted pipeline owns its scaling and has a typed final model`` () =
    let data = [| -1.; 0.; 1. |]
    let y = [| 1.; 4.; 4. |]
    let model = plan.Fit(column data, y)
    Array.Clear(data)
    Array.Clear(y)
    let predictions = model.Predict(column [| 2. |])
    Assert.Equal(4.5, predictions[0], 12)
    Assert.Equal(3., model.Model.Intercept, 12)
    Assert.Equal(sqrt (2. / 3.), model.Standardizer.Scales[0], 12)

[<Fact>]
let ``cross validation accepts the plan and a seed`` () =
    let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 2)
    let report =
        Validation.CrossValidate(plan, column [| -1.; 0.; 1. |], [| 1.; 4.; 4. |], Splits.KFold(folds = 3), options)
    Assert.Equal(42UL, report.Seed)
    Assert.Equal(3, report.Predictions.Count)
    Assert.True(Double.IsFinite(report.PooledScore))

[<Fact>]
let ``a fold keeps both the fitted standardizer and the ridge model`` () =
    let x = column [| 0.; 2.; 1000. |]
    let y = [| 0.; 2.; 50000. |]
    let report = Validation.CrossValidateWithModels(plan, x, y, Splits.KFold(3, shuffle = false))
    let last = report.FoldModels[2]
    // Only 0 and 2 contribute to the mean and slope. The standardized slope is 2 / (2 + 3).
    Assert.Equal(1., last.Standardizer.Means[0])
    Assert.Equal(0.4, last.Model.Slopes[0], 1e-12)
    Assert.Equal(report.Predictions[2], last.Predict(column [| 1000. |])[0])

// Nothing here says that the features are dense. The overloads for a sparse matrix must not make the calls ambiguous.
let private validate plan features targets split = Validation.CrossValidate(plan, features, targets, split)

let private validateWith (metric: RegressionMetric) plan features targets split =
    Validation.CrossValidate(plan, features, targets, split, metric)

[<Fact>]
let ``cross validation accepts parameters without a type`` () =
    let report = validate (Regressors.Mean()) (column [| -1.; 0.; 1. |]) [| 1.; 4.; 4. |] (Splits.KFold 3)
    // Each row is predicted by the mean of the other two: 4, 2.5 and 2.5.
    Assert.Equal(sqrt 4.5, report.PooledScore, 12)

    let meanAbsoluteError = RegressionMetric(fun targets predictions -> Metrics.MeanAbsoluteError(targets, predictions))
    let again =
        validateWith meanAbsoluteError (Regressors.Mean()) (column [| -1.; 0.; 1. |]) [| 1.; 4.; 4. |] (Splits.KFold 3)
    Assert.Equal(2., again.PooledScore, 12)

[<Fact>]
let ``one ranking gives the areas, the top rows, the curves and the groups`` () =
    let labels = [| 0.; 0.; 1.; 1. |]
    let probabilities = [| 0.1; 0.4; 0.35; 0.8 |]
    let ranking = Metrics.Rank(labels, probabilities)
    Assert.Equal(0.75, ranking.AreaUnderRocCurve, 12)
    Assert.Equal(5. / 6., ranking.AveragePrecision, 12)
    Assert.Equal(0.5, ranking.Top(2).Precision, 12)
    Assert.Equal(0, ranking.Top(2).TiedRows)
    Assert.Equal<float>([| 0.; 0.; 0.5; 0.5; 1. |], ranking.GetRocCurve() |> Array.map _.FalsePositiveRate)
    let groups = ranking.Divide(groups = 2)
    Assert.Equal<float>([| 0.5; 0.5 |], groups |> Array.map _.Precision)
    Assert.Equal(0.6, groups[0].MeanScore, 12)
    Assert.Equal(0.225, groups[1].MeanScore, 12)
    Assert.Equal(0.158125, Metrics.BrierScore(labels, probabilities), 12)

[<Fact>]
let ``cross validation accepts a metric for labels`` () =
    let areaUnderRocCurve = RegressionMetric(fun labels scores -> Metrics.AreaUnderRocCurve(labels, scores))
    let labels = [| 0.; 0.; 1.; 1. |]
    let split = Splits.StratifiedKFold(2, labels)
    let report =
        validateWith areaUnderRocCurve (Regressors.OrdinaryLeastSquares()) (column [| 1.; 2.; 3.; 4. |]) labels split
    // Each fold trains on one row of each class, so its line rises and puts the positive row first.
    Assert.Equal(1., report.MeanFoldScore, 12)

// Nothing here says that the features are dense or that the weights are an array.
let private fitWeighted (plan: IWeightedRegressor<_>) features targets weights =
    plan.FitWeighted(features, targets, weights)

[<Fact>]
let ``a weight acts as that many copies of the row`` () =
    let x = column [| -1.; 0.; 1. |]
    let y = [| 1.; 4.; 4. |]
    let weighted = fitWeighted plan x y [| 1.; 2.; 1. |]
    let repeated = plan.Fit(column [| -1.; 0.; 0.; 1. |], [| 1.; 4.; 4.; 4. |])
    // The weighted means are 0 and 13 / 4, and the slope adds 12 / 7 at 2.
    Assert.Equal(13. / 4. + 12. / 7., weighted.Predict(column [| 2. |])[0], 1e-14)
    Assert.Equal(repeated.Predict(column [| 2. |])[0], weighted.Predict(column [| 2. |])[0], 1e-14)

[<Fact>]
let ``cross validation uses weights in the fits and the scores`` () =
    let x = column [| -1.; 0.; 1. |]
    let y = [| 1.; 4.; 4. |]
    let weights = [| 1.; 2.; 1. |]
    let meanAbsoluteError =
        WeightedRegressionMetric(fun targets predictions weights ->
            Metrics.MeanAbsoluteError(targets, predictions, weights))
    let validate plan split = Validation.CrossValidateWeighted(plan, x, y, weights, split, meanAbsoluteError)
    let report = validate (Regressors.Mean()) (Splits.KFold(3, shuffle = false))
    // The means of the other rows are 4, 2.5 and 3, so the errors are 3, 1.5 and 1.
    Assert.Equal<float>([| 4.; 2.5; 3. |], report.Predictions)
    Assert.Equal((3. + 2. * 1.5 + 1.) / 4., report.PooledScore, 1e-14)
    let fitOnly =
        Validation.CrossValidateWeighted(
            Regressors.Mean(),
            x,
            y,
            weights,
            Splits.KFold(3),
            meanAbsoluteError,
            weightUse = WeightUse.FitOnly
        )
    Assert.Equal((3. + 1.5 + 1.) / 3., fitOnly.PooledScore, 1e-14)

[<Fact>]
let ``weighted scores give the values worked out by hand`` () =
    let labels = [| 0.; 0.; 1.; 1. |]
    let probabilities = [| 0.1; 0.4; 0.35; 0.8 |]
    let weights = [| 1.; 2.; 1.; 1. |]
    let ranking = Metrics.Rank(labels, probabilities, weights)
    Assert.Equal(2. / 3., ranking.AreaUnderRocCurve, 1e-14)
    Assert.Equal(0.75, ranking.AveragePrecision, 1e-14)
    Assert.Equal(0.479995, Metrics.LogLoss(labels, probabilities, weights), 5e-7)
    Assert.Equal(0.1585, Metrics.BrierScore(labels, probabilities, weights), 1e-14)
    // The first two rows have weights 1 and 2, and the first two units of weight are one row and half of the other.
    Assert.Equal(1. / 3., ranking.Top(2).Precision, 1e-14)
    Assert.Equal(0.5, ranking.TopWeight(2.).Precision, 1e-14)

[<Fact>]
let ``a Gaussian process refuses weights`` () =
    let gaussianProcess = GaussianProcessRegressors.Exact(Kernels.Linear(1.), noiseVariance = 1.)
    let refuse (plan: IWeightedRegressor<_>) =
        let fit () = plan.FitWeighted(column [| 1.; 2. |], [| 1.; 2. |], [| 1.; 2. |]) |> ignore
        Assert.Throws<NotSupportedException>(fit).Message
    Assert.False(gaussianProcess.AcceptsWeights)
    let message = refuse gaussianProcess
    Assert.Equal(message, refuse (Pipeline.Start(Transforms.Standardize()).Then(gaussianProcess)))
    Assert.Contains("does not support row weights", message)

[<Fact>]
let ``cross validation keeps the rows of each group together`` () =
    let x = column [| 1.; 2.; 3.; 4.; 5.; 6. |]
    let y = [| 2.; 4.; 5.; 4.; 5.; 9. |]
    let children = [| "Ann"; "Ann"; "Ben"; "Ben"; "Cat"; "Cat" |]
    let options = FitOptions(Seed = 42UL)
    let report = Validation.CrossValidate(plan, x, y, Splits.GroupKFold(3, children), options)
    let folds = List.ofSeq report.FoldAssignments
    Assert.Equal<int list>([ 0; 1; 2 ], List.sort (List.distinct folds))
    Assert.Equal(3, Seq.zip children folds |> Seq.distinct |> Seq.length)

    // From StandardScaler, Ridge(alpha=3) and GroupKFold(3) in scikit-learn 1.10.0. The README gives the same example.
    Assert.Equal(1.7350108286747041, report.PooledScore, 1e-12)

    // The folds of a run can be used again.
    let again = Validation.CrossValidate(plan, x, y, Splits.FromAssignments report.FoldAssignments, options)
    Assert.Equal<float>(report.Predictions, again.Predictions)

[<Fact>]
let ``repeating K-fold and holdout matches each ordinary seeded run bit for bit`` () =
    let y = [| 1.; 4.; 2.; 1.; 3.; 5.; 2.; 3.; 6.; 1.; 3.; 7. |]
    let x = column y
    let bits (value: float) = BitConverter.DoubleToInt64Bits value
    let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 3)
    for rule in [ Splits.KFold(3) :> ValidationSplit; Splits.Holdout 0.25 ] do
        let runs = Splits.Repeat(rule, 2)
        let report = Validation.CrossValidateRepeated(plan, x, y, runs, options = options)
        Assert.Equal(2, report.Repetitions.Count)
        for r in 0..1 do
            let result = report.Repetitions[r]
            let seed = runs.SeedFor(42UL, r)
            let expected = Validation.CrossValidate(plan, x, y, rule, FitOptions(Seed = seed))
            Assert.Equal(expected.Seed, result.Seed)
            Assert.Equal(bits expected.PooledScore, bits result.PooledScore)
            Assert.Equal(bits expected.MeanFoldScore, bits result.MeanFoldScore)
            for i in 0 .. rule.Folds - 1 do
                Assert.Equal(bits expected.FoldScores[i], bits result.Metrics[0].FoldScores[i].Value)
                let rows = result.Splits[i].TestRows
                let tested = report.Predictions |> Seq.filter (fun p -> p.Repetition = r && p.Split = i) |> Seq.toArray
                Assert.Equal(rows.Count, tested.Length)
                for j in 0 .. rows.Count - 1 do
                    Assert.Equal(rows[j], tested[j].Row)
                    Assert.Equal(bits expected.Predictions[rows[j]], bits tested[j].Value)

[<Fact>]
let ``explicit training rows exclude visits on neither side`` () =
    let x = column [| 0.; 1.; 2.; 3.; 4. |]
    let y = [| 2.; 4.; 500.; 9.; 1000. |]
    let rows = Splits.FromRows [ RowSplit(5, [ 0; 1 ], [ 3 ]) ]
    let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
    let result = Validation.CrossValidateRepeated(Regressors.Mean(), x, y, rows, scores)
    Assert.Equal<int>([| 0; 0; 0; 1; 0 |], result.TestCounts)
    Assert.Equal(3., result.Predictions[0].Value)
    Assert.Equal(6., result.MeanPooledScore)

[<Fact>]
let ``forward splits keep whole time points and drop an incomplete last test`` () =
    let times = [| 0..9 |]
    let y = [| 1.; 4.; 2.; 1.; 3.; 5.; 2.; 3.; 6.; 1. |]
    let options = FitOptions(Seed = 42UL)
    for growing in [ true; false ] do
        let split = Splits.Forward(times, initialTrainingSize = 4, testSize = 2, step = 2, gap = 1, growing = growing)
        let report = Validation.CrossValidateRepeated(Regressors.Mean(), column y, y, split, options = options)
        Assert.Equal<int>([| 5; 6; 7; 8 |], report.Predictions |> Seq.map _.Row)
        for i in 0..1 do
            let start = if growing then 0 else 2 * i
            let last = 3 + 2 * i
            Assert.Equal(ForwardWindow(start, last, last + 2, last + 3), split.Window i)
            let expected = Array.average y[start..last]
            Assert.Equal(expected, report.Predictions[2 * i].Value, 12)
            Assert.Equal(expected, report.Predictions[2 * i + 1].Value, 12)

    Assert.Throws<ArgumentException>("times", fun () -> Splits.Forward([ 0; 0; 1 ], 1, 1, 1, gap = 1) |> ignore)
    |> ignore

[<Fact>]
let ``each forward search matches an explicit loop inside its own five time points`` () =
    let times = [| 0..11 |]
    let x = Array.map float times
    let y = [| 1.; 4.; 2.; 1.; 3.; 5.; 2.; 3.; 6.; 1.; 3.; 7. |]
    let plans: IRegressor<RidgeRegressionModel>[] = [| Regressors.Ridge 1.; Regressors.Ridge 50. |]
    let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
    let options = FitOptions(Seed = 42UL)
    let outer = Splits.Forward(times, 5, 2, 2, gap = 1, growing = false)
    let estimate =
        Validation.EvaluateSelectionRepeated(
            plans,
            column x,
            y,
            outer,
            (fun rows ->
                let history = rows |> Seq.map (fun i -> times[i]) |> Seq.toArray
                Splits.Forward(history, 2, 1, 1, gap = 1) :> SplitSequence),
            scores,
            options
        )
    Assert.Equal(3, estimate.Selections.Count)
    for i in 0..2 do
        let start = 2 * i
        let errors =
            plans
            |> Array.map (fun candidate ->
                [|
                    for test in start + 3 .. start + 4 do
                        let model = candidate.Fit(column x[start .. test - 2], y[start .. test - 2], options)
                        yield abs (model.Predict(column [| x[test] |])[0] - y[test])
                |]
                |> Array.average)
        for j in 0..1 do
            Assert.Equal(errors[j], estimate.Selections[i].Scores[j].ComparedValue, 12)
        let best = if errors[0] <= errors[1] then 0 else 1
        Assert.Equal(best, estimate.Selections[i].BestIndex)
        let refit = plans[best].Fit(column x[start .. start + 4], y[start .. start + 4], options)
        let expected = refit.Predict(column x[start + 6 .. start + 7])
        for j in 0..1 do
            Assert.Equal(expected[j], estimate.Outer.Predictions[2 * i + j].Value)

[<Theory>]
[<InlineData(1, false)>]
[<InlineData(3, true)>]
let ``the validation and learning points match C# with or without timings`` (workers: int) (timings: bool) =
    let scores = ValidationScores(ValidationScore.MeanAbsoluteError, IncludeTimings = timings)
    let split = Splits.Repeat(Splits.KFold(2, shuffle = false), 1)
    let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = workers)
    let x = column (Array.zeroCreate 8)
    let y = [| 1. .. 8. |]
    let penalties = SearchSpace.Grid [ 1.; 2.; 6. ]
    let ridge p = Regressors.Ridge(p, penalizeIntercept = true) :> IRegressor<RidgeRegressionModel>
    let curve = Validation.ValidationCurve(scores, penalties, ridge, x, y, split, options)
    Assert.Equal(42UL, curve.Seed)
    Assert.Equal<double>([| 1.; 2.; 6. |], curve.Points |> Seq.map _.Setting)
    for point in curve.Points do
        let draw = point.Repetitions[0]
        Assert.Equal((if timings then 2 else 0), draw.Timings.Count)
        for fold in 0..1 do
            let intercept = (if fold = 0 then 26. else 10.) / (4. + point.Setting)
            let error start = y[start .. start + 3] |> Array.averageBy (fun t -> abs (t - intercept))
            let start = 4 * fold
            Assert.Equal(error (4 - start), draw.Metrics[0].TrainingScores[fold].Value, 12)
            Assert.Equal(error start, draw.Metrics[0].FoldScores[fold].Value, 12)

    let sizes = [ 0.25; 0.5; 1. ]
    let learning = Validation.LearningCurve(scores, sizes, Regressors.Mean(), x, y, split, options)
    Assert.Equal<double>(sizes, learning.Points |> Seq.map _.Setting)
    let points = learning.Points |> Seq.map (fun p -> p.Repetitions[0].Metrics[0])
    let training = points |> Seq.collect _.TrainingScores |> Seq.map _.Value
    let held = points |> Seq.collect _.FoldScores |> Seq.map _.Value
    Assert.Equal<double>([| 0.; 0.; 0.5; 0.5; 1.; 1. |], training)
    Assert.Equal<double>([| 4.5; 2.5; 4.; 3.; 4.; 4. |], held)
    let first = learning.Points[1].Repetitions[0].Splits[0]
    Assert.Equal<int>([| 5; 6 |], first.TrainingRows)
    Assert.Equal(2, first.TrainingGroupCount)
    Assert.Equal(4, first.TestGroupCount)

[<Fact>]
let ``both curves accept sparse features, documents and binary plans`` () =
    let options = FitOptions(Seed = 42UL)
    let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
    let binary = ValidationScores(ValidationScore.BrierScore)
    let split = Splits.Repeat(Splits.KFold(3, shuffle = false), 1)
    let grid = SearchSpace.Grid [ 0.25; 0.75 ]
    let sizes = [ 0.75; 1. ]
    let y = Array.init 12 (fun i -> float (i % 2))
    let x = column y
    let dense = x.AsReadOnlyTensorSpan()
    let sparse = SparseMatrix.FromDense &dense
    let docs = Array.init 12 (fun i -> if i % 2 = 0 then "red apple" else "green pear")
    let text p = TextPipeline.Start(Transforms.CountWords()).Then(Regressors.SparseRidge p)
    let ridge p = Regressors.SparseRidge p :> ISparseRegressor<SparseRidgeRegressionModel>
    let share t = Classifiers.PositiveShare(LabelRule(threshold = t))
    let classify t = share t :> IBinaryClassifier<PositiveShareClassificationModel>
    let classifySparse t = share t :> ISparseBinaryClassifier<PositiveShareClassificationModel>
    let values (curve: CurveResult<double, 'Model>) =
        curve.Points |> Seq.map (fun p -> p.Repetitions[0].PooledScore) |> Seq.toArray
    let denseValidation = Validation.ValidationCurve(binary, grid, classify, x, y, split, options)
    let sparseValidation = Validation.ValidationCurve(binary, grid, classifySparse, sparse, y, split, options)
    Assert.Equal<double>(values denseValidation, values sparseValidation)
    let denseLearning = Validation.LearningCurve(binary, sizes, classify 0.25, x, y, split, options)
    let sparseLearning = Validation.LearningCurve(binary, sizes, classifySparse 0.25, sparse, y, split, options)
    Assert.Equal<double>(values denseLearning, values sparseLearning)
    let check (a: CurveResult<double, 'Model>) (b: CurveResult<double, 'Model>) =
        Assert.Equal((values a)[0], (values b)[1])
    check
        (Validation.ValidationCurve(scores, grid, ridge, sparse, y, split, options))
        (Validation.LearningCurve(scores, sizes, ridge 0.25, sparse, y, split, options))
    check
        (Validation.ValidationCurve(scores, grid, text, docs, y, split, options))
        (Validation.LearningCurve(scores, sizes, text 0.25, docs, y, split, options))

[<Theory>]
[<InlineData(1)>]
[<InlineData(4)>]
let ``the trial penalties and winner match C# for either worker count`` (workers: int) =
    let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
    let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = workers)
    let x = column (Array.zeroCreate 12)
    let y = Array.create 12 1.
    let split = Splits.KFold 3
    let draws count = SearchSpace.Sample(count, fun random -> random.NextInt32(1, 11))
    let ridge p = Regressors.Ridge(float p, penalizeIntercept = true) :> IRegressor<RidgeRegressionModel>
    let first = Validation.SelectBest(scores, draws 1, ridge, x, y, split, options)
    let search = Validation.SelectBest(scores, draws 12, ridge, x, y, split, options)
    Assert.Equal<int>([| 9; 3; 7; 8; 6; 7; 2; 1; 10; 5; 3; 4 |], search.Settings)
    Assert.Equal(7, search.Result.BestIndex)
    Assert.Equal<int>([| 9 |], first.Settings)
    Assert.Equal<int>(Seq.toArray first.Result.FoldAssignments, search.Result.FoldAssignments)
    Assert.Equal(1. / 9., search.Result.Scores[7].PooledScore, 12)

[<Fact>]
let ``typed grid positions index both ordinary and nested scores`` () =
    let penalties = SearchSpace.Grid [ 0.1; 1.; 10. ]
    let grid = penalties.Cross([ false; true ], fun p b -> p, b)
    let ridge (p, b) = Regressors.Ridge(p, b) :> IRegressor<RidgeRegressionModel>
    let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
    let options = FitOptions(Seed = 42UL)
    let x = column (Array.init 12 float)
    let y = [| 1.; 4.; 2.; 1.; 3.; 5.; 2.; 3.; 6.; 1.; 3.; 7. |]
    let split = Splits.KFold 3
    let search = Validation.SelectBest(scores, grid, ridge, x, y, split, options)
    Assert.Equal(6, grid.Count)
    Assert.Equal(42UL, search.Seed)
    Assert.Equal<float * bool>(
        [
            for p in [ 0.1; 1.; 10. ] do
                for b in [ false; true ] -> p, b
        ],
        search.Settings
    )
    let sample = grid.Sample 3
    let inner _ = Splits.KFold 2 :> ValidationSplit
    let nested = Validation.EvaluateSelection(scores, sample, ridge, x, y, split, inner, options)
    Assert.Equal<float * bool>([ 10., true; 10., false; 0.1, false ], sample.Draw nested.Seed)
    Assert.Equal<float * bool>(sample.Draw nested.Seed |> Seq.toArray, nested.Settings)
    for choice in nested.Result.Selections do
        Assert.Equal(3, choice.Scores.Count)
        Assert.Equal(choice.Scores |> Seq.map _.PooledScore |> Seq.min, choice.Scores[choice.BestIndex].PooledScore)

[<Fact>]
let ``typed searches accept sparse rows and documents and both forms of classification`` () =
    let options = FitOptions(Seed = 42UL)
    let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
    let binary = ValidationScores(ValidationScore.BrierScore)
    let split = Splits.KFold(3, shuffle = false)
    let inner _ = Splits.KFold(2, shuffle = false) :> ValidationSplit
    let grid = SearchSpace.Grid [ 0.25; 0.75 ]
    let y = Array.init 12 (fun i -> float (i % 2))
    let x = column y
    let dense = x.AsReadOnlyTensorSpan()
    let sparse = SparseMatrix.FromDense &dense
    let docs = Array.init 12 (fun i -> if i % 2 = 0 then "red apple" else "green pear")
    let text p = TextPipeline.Start(Transforms.CountWords()).Then(Regressors.SparseRidge p)
    let ridge p = Regressors.SparseRidge p :> ISparseRegressor<SparseRidgeRegressionModel>
    let share t = Classifiers.PositiveShare(LabelRule(threshold = t))
    let classify t = share t :> IBinaryClassifier<PositiveShareClassificationModel>
    let classifySparse t = share t :> ISparseBinaryClassifier<PositiveShareClassificationModel>
    let a = Validation.SelectBest(binary, grid, classify, x, y, split, options)
    let b = Validation.SelectBest(binary, grid, classifySparse, sparse, y, split, options)
    Assert.Equal<double>(Seq.toArray a.Result.Predictions, b.Result.Predictions)
    let c = Validation.EvaluateSelection(binary, grid, classify, x, y, split, inner, options)
    let d = Validation.EvaluateSelection(binary, grid, classifySparse, sparse, y, split, inner, options)
    Assert.Equal<double>(Seq.toArray c.Result.Outer.Predictions, d.Result.Outer.Predictions)
    let e = Validation.SelectBest(scores, grid, ridge, sparse, y, split, options)
    let f = Validation.SelectBest(scores, grid, text, docs, y, split, options)
    Assert.Equal(0, e.Result.BestIndex)
    Assert.Equal(0, f.Result.BestIndex)
    let g = Validation.EvaluateSelection(scores, grid, ridge, sparse, y, split, inner, options)
    let h = Validation.EvaluateSelection(scores, grid, text, docs, y, split, inner, options)
    for choice in Seq.append g.Result.Selections h.Result.Selections do
        Assert.Equal(0, choice.BestIndex)

[<Fact>]
let ``a single draw matches ordinary selection and repeated outer draws replay with one worker`` () =
    let y = [| 1.; 4.; 2.; 1.; 3.; 5.; 2.; 3.; 6.; 1.; 3.; 7. |]
    let x = column (Array.init y.Length float)
    let plans: IRegressor<RidgeRegressionModel>[] = [| Regressors.Ridge 1.; Regressors.Ridge 50. |]
    let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
    let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 3)
    let bits (value: float) = BitConverter.DoubleToInt64Bits value
    for rule in [ Splits.KFold(3) :> ValidationSplit; Splits.Holdout 0.25 ] do
        let expected = Validation.SelectBest(scores, plans, x, y, rule, options)
        let chosen = Validation.SelectBestRepeated(plans, x, y, Splits.Repeat(rule, 1), scores, options)
        Assert.Equal(expected.BestIndex, chosen.BestIndex)
        Assert.Equal(bits expected.Model.Intercept, bits chosen.Model.Intercept)
        for prediction in chosen.Best.Predictions do
            Assert.Equal(bits expected.Predictions[prediction.Row], bits prediction.Value)
        for i in 0 .. plans.Length - 1 do
            Assert.Equal(bits expected.Scores[i].PooledScore, bits chosen.Scores[i].ComparedValue)

    let outer = Splits.Repeat(Splits.KFold(3), 2)
    let inner = Splits.Repeat(Splits.KFold(2), 2)
    let evaluate (settings: FitOptions) =
        Validation.EvaluateSelectionRepeated(plans, x, y, outer, (fun _ -> inner), scores, settings)
    let result = evaluate options
    let serial = evaluate (FitOptions(Seed = result.Outer.Seed))
    Assert.Equal<TestPrediction>(serial.Outer.Predictions, result.Outer.Predictions)
    Assert.Equal(6, result.Selections.Count)
    for i in 0..5 do
        let choice = result.Selections[i]
        Assert.Equal(i / 3, choice.Repetition)
        Assert.Equal(i % 3, choice.Split)
        Assert.Equal(serial.Selections[i].Seed, choice.Seed)
        Assert.Equal(serial.Selections[i].BestIndex, choice.BestIndex)
        Assert.Equal(2, choice.Scores[0].Repetitions.Count)

[<Fact>]
let ``grouped class balance repeats the C# assignments and restricts both labels to the training rows`` () =
    let people = [ "F"; "E"; "D"; "C"; "B"; "A"; "F"; "E"; "D"; "C"; "B"; "A" ]
    let classes = Array.init 12 (fun i -> i >= 6)
    let outer = Splits.StratifiedGroupKFold(3, people, classes)
    let holdout = Splits.StratifiedGroupHoldout(1. / 3., people, classes)
    let draw = outer.Draw 42UL
    Assert.Equal<int>([| 1; 2; 2; 1; 0; 0; 1; 2; 2; 1; 0; 0 |], draw.FoldAssignments)
    Assert.Equal<int>([| 0; -1; -1; -1; -1; 0; 0; -1; -1; -1; -1; 0 |], (holdout.Draw 42UL).FoldAssignments)
    for fold in draw.Folds do
        Assert.Equal(2, fold.TestGroups)
        Assert.Equal(4, fold.TrainingGroups)
        Assert.Equal<int>([| 2; 2 |], fold.TestClassCounts)
        Assert.Equal<int>([| 4; 4 |], fold.TrainingClassCounts)

    let y = classes |> Array.map (fun event -> if event then 1. else 0.)
    let plans: IBinaryClassifier<PositiveShareClassificationModel>[] = [| Classifiers.PositiveShare() |]
    let result =
        Validation.EvaluateSelection(
            plans,
            column y,
            y,
            outer,
            (fun rows -> holdout.ForRows rows :> ValidationSplit),
            RegressionMetric(fun actual predicted -> Metrics.RootMeanSquaredError(actual, predicted)),
            BestScore.Smallest,
            options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 2)
        )
    Assert.Equal<int>(Seq.toArray draw.FoldAssignments, result.Outer.FoldAssignments)
    Assert.Equal(0.5, result.Outer.PooledScore)

[<Fact>]
let ``every split accepts F# lists and arrays of labels`` () =
    // Leave split unannotated to check that F# infers ValidationSplit even with the KFoldSplit overloads.
    let validate split =
        let y = [| 2.; 4.; 5.; 4.; 5.; 9. |]
        let report = Validation.CrossValidate(plan, column y, y, split)
        report.FoldAssignments |> Seq.countBy id |> Seq.sort |> List.ofSeq
    let groups = [ 1; 1; 2; 2; 3; 3 ]
    Assert.Equal<(int * int) list>([ 0, 2; 1, 2; 2, 2 ], validate (Splits.GroupKFold(3, groups, shuffle = false)))
    Assert.Equal<(int * int) list>([ 0, 3; 1, 3 ], validate (Splits.StratifiedKFold(2, groups)))
    Assert.Equal<(int * int) list>([ -1, 4; 0, 2 ], validate (Splits.Holdout(share = 1. / 3.)))
    Assert.Equal<(int * int) list>([ -1, 4; 0, 2 ], validate (Splits.GroupHoldout(0.3, groups)))
    Assert.Equal<(int * int) list>(
        [ -1, 3; 0, 3 ],
        validate (Splits.StratifiedHoldout(0.5, [| 1.; 1.; 0.; 0.; 2.; 2. |]))
    )
    Assert.Equal<(int * int) list>([ -1, 1; 0, 2; 1, 3 ], validate (Splits.FromAssignments [ 0; 1; -1; 1; 0; 1 ]))

[<Fact>]
let ``the kernel and candidate views stay with the plan and model`` () =
    let kernels = [| Kernels.Constant 4.; Kernels.Linear 1. |]
    let plan =
        GaussianProcessRegressors.UnknownScale(kernels, ReadOnlySpan [| 1.; 1. |], 0., VarianceScalePrior(1., 1.))
    let model = plan.Fit(column [| 1. |], [| 2. |])
    Assert.Same(plan.Kernels, plan.Kernels)
    Assert.Same(model.Candidates, model.Candidates)
    Assert.Equal(26. / 9., model.Predict(column [| 2. |])[0], 1e-14)

[<Theory>]
[<InlineData(false, 0., 1.25)>]
[<InlineData(true, 2.5, 3.75)>]
let ``a joint prediction says whether it has a covariance`` (noisy: bool) (atZero: float) (atOne: float) =
    // The C# test AZeroCovarianceDiffersFromAnUnavailableOne derives the values.
    let kernels = [| Kernels.Linear 1. |]
    let masses = [| 1. |]
    let queries = column [| 0.; 1. |]
    let predict degrees =
        let prior = VarianceScalePrior(degreesOfFreedom = degrees, scale = 1.)
        let plan = GaussianProcessRegressors.UnknownScale(kernels, masses, relativeNoiseVariance = 1., scale = prior)
        let model = plan.Fit(column [| 1. |], [| 2. |])
        if noisy then
            struct (model.PredictJointObservations queries, model.PredictObservations queries)
        else
            struct (model.PredictJointLatent queries, model.PredictLatent queries)

    let struct (available, marginals) = predict 3.
    Assert.True available.HasCovariance
    let covariance = available.Covariance
    Assert.Equal<nativeint>([| 2n; 2n |], covariance.Lengths.ToArray())
    Assert.Equal(0., covariance[[| 0n; 1n |]])
    Assert.Equal(0., covariance[[| 1n; 0n |]])
    Assert.Equal(atZero, covariance[[| 0n; 0n |]], 1e-14)
    Assert.Equal(atOne, covariance[[| 1n; 1n |]], 1e-14)
    Assert.Equal(marginals.Variance[0], covariance[[| 0n; 0n |]], 1e-14)
    Assert.Equal(marginals.Variance[1], covariance[[| 1n; 1n |]], 1e-14)

    let struct (unavailable, marginals) = predict 1.
    Assert.False unavailable.HasCovariance
    Assert.Equal(Double.PositiveInfinity, marginals.Variance[1])
    let quartile = marginals.Quantile(query = 1, probability = 0.75)
    let draws = unavailable.Sample(10_000, Philox(1UL))
    let below = Seq.init draws.Count (fun i -> if draws.Draw(i)[1] <= quartile then 1. else 0.) |> Seq.average
    Assert.Equal(0.75, below, 0.02)

[<Fact>]
let ``the chance of a very large reading matches the chance of a very small one`` () =
    let prior = VarianceScalePrior(degreesOfFreedom = 4., scale = 1.)
    let plan = GaussianProcessRegressors.UnknownScale([| Kernels.Constant 1. |], ReadOnlySpan [| 1. |], 1., prior)
    let reading = plan.Fit(column [| 0. |], [| 0. |]).PredictObservations(column [| 0. |])
    let above = reading.UpperProbability(query = 0, value = 10_000.)
    Assert.Equal(1., above / 1.4970176658949514e-19, 1e-12)
    Assert.Equal(1., above / reading.CumulativeProbability(query = 0, value = -10_000.), 1e-12)

[<Fact>]
let ``a standardized constant feature contributes no signal to a linear GP`` () =
    let x = column (Array.create 95 1e20)
    let y = Array.create 95 1.
    let estimator = GaussianProcessRegressors.Exact(Kernels.Linear(1.), noiseVariance = 1.)
    let fitted = Pipeline.Start(Transforms.Standardize()).Then(estimator).Fit(x, y)
    let query = column [| 1e20 |]
    let transformed = fitted.Standardizer.Transform(query)
    // The latent function at the origin is zero. Only the observation noise remains.
    Assert.Equal(0., fitted.Predict(query)[0])
    Assert.Equal(0., fitted.Model.PredictLatent(transformed).Variance[0])
    Assert.Equal(1., fitted.Model.PredictObservations(transformed).Variance[0])

// The inferred type is generic, so one function serves every dense regression pipeline.
let private describe (pipeline: FittedPipeline<_>) =
    match pipeline.TryGetSavedTrainingData() with
    | true, SavedTrainingData.None -> "no training rows"
    | true, kept -> $"training data: {kept}"
    | false, _ -> "no saved form"

[<Fact>]
let ``a pipeline says what its file would keep, or that it has no saved form`` () =
    let x = column [| -1.; 0.; 1. |]
    let y = [| 1.; 4.; 4. |]
    let start = Pipeline.Start(Transforms.Standardize())
    let gp = GaussianProcessRegressors.Exact(Kernels.Linear(1.), noiseVariance = 1.)
    Assert.Equal("no saved form", describe (start.Then(gp).Fit(x, y)))
    Assert.Equal("no training rows", describe (start.Then(Regressors.OrdinaryLeastSquares()).Fit(x, y)))
    Assert.Equal("training data: Derived", describe (plan.Fit(x, y)))

[<Fact>]
let ``a text pipeline says what its file would keep`` () =
    let plan = TextPipeline.Start(Transforms.CountWords()).Then(Regressors.SparseRidge 1.)
    let fitted = plan.Fit([ "red"; "blue" ], ReadOnlySpan [| 1.; 2. |])
    Assert.Equal((true, SavedTrainingData.None), fitted.TryGetSavedTrainingData())

[<Fact>]
let ``ridge and a linear GP use the same center between adjacent inputs`` () =
    let origin = Math.ScaleB(1., 53)
    let x = column [| origin; origin + 2. |]
    let y = [| -1.; 1. |]
    let start = Pipeline.Start(Transforms.Standardize())
    let ridge = start.Then(Regressors.Ridge(2., penalizeIntercept = true)).Fit(x, y)
    let kernel = Kernels.Sum(Kernels.Constant(1.), Kernels.Linear(1.))
    let gp = start.Then(GaussianProcessRegressors.Exact(kernel, noiseVariance = 2.)).Fit(x, y)
    // The exact center is origin + 1, so this query is three standard deviations above it.
    let query = column [| origin + 4. |]
    Assert.Equal(1.5, ridge.Predict(query)[0], 12)
    Assert.Equal(1.5, gp.Predict(query)[0], 12)
    let latent = gp.Model.PredictLatent(gp.Standardizer.Transform(query))
    Assert.Equal(5., latent.Variance[0], 12)

[<Fact>]
let ``the linear GP and penalized ridge agree on the predictive mean`` () =
    let x = column [| -1.; 0.; 1. |]
    let y = [| 1.; 4.; 4. |]
    let query = column [| 2. |]
    let kernel = Kernels.Sum(Kernels.Constant(1.), Kernels.Linear(1.))
    let gp = GaussianProcessRegressors.Exact(kernel, noiseVariance = 1.).Fit(x, y)
    let ridge = Regressors.Ridge(1., penalizeIntercept = true).Fit(x, y)
    let latent = gp.PredictLatent(query)
    Assert.Equal(4.25, latent.Mean[0], 12)
    Assert.Equal(ridge.Predict(query)[0], latent.Mean[0], 12)
    Assert.Equal(19. / 12., latent.Variance[0], 12)
    Assert.Equal(31. / 12., gp.PredictObservations(query).Variance[0], 12)

[<Fact>]
let ``a Gaussian process writes means and variances into arrays`` () =
    let kernel = Kernels.Constant(1.) + Kernels.Linear(1.)
    let model =
        GaussianProcessRegressors.Exact(kernel, noiseVariance = 1.).Fit(column [| -1.; 0.; 1. |], [| 1.; 4.; 4. |])
    let queries = (column [| 2.; 0. |]).AsReadOnlyTensorSpan()
    let mean = Array.zeroCreate<float> 2
    let variance = Array.zeroCreate<float> 2
    let clamped = model.PredictLatentInto(&queries, mean, variance)
    Assert.Equal(0, clamped)
    Assert.Equal(4.25, mean[0], 12)
    Assert.Equal(19. / 12., variance[0], 12)
    model.PredictObservationsInto(&queries, mean, variance) |> ignore
    Assert.Equal(4.25, mean[0], 12)
    Assert.Equal(31. / 12., variance[0], 12)
    Assert.Equal(5. / 4., variance[1], 12)

// scikit-learn 1.10.0 gave the length scale, at a root of the derivative of its log marginal likelihood.
[<Fact>]
let ``a Gaussian process estimates its length scale on request`` () =
    let hours = [| 0. .. 7. |]
    let y = Array.map sin hours
    let start = Kernels.SquaredExponential(variance = 1., lengthScale = 1.)
    let model = GaussianProcessRegressors.EstimatedLengthScale(start, noiseVariance = 0.01).Fit(column hours, y)
    let estimate = nonNull model.LengthScaleEstimate
    Assert.True(estimate.Converged)
    Assert.Equal(1., estimate.InitialLengthScale)
    Assert.Equal(1.7986119959747415, estimate.LengthScale, 4e-7)

    let kernel = Kernels.SquaredExponential(variance = 1., lengthScale = estimate.LengthScale)
    let fixedModel = GaussianProcessRegressors.Exact(kernel, noiseVariance = 0.01).Fit(column hours, y)
    Assert.Null(fixedModel.LengthScaleEstimate)
    let query = column [| 2.5; 9. |]
    Assert.Equal<float>(fixedModel.Predict query, model.Predict query)
    Assert.Equal<float>(
        fixedModel.PredictLatent(query).Variance.ToArray(),
        model.PredictLatent(query).Variance.ToArray()
    )

[<Fact>]
let ``a length scale search reports its limits and rejects a bad start`` () =
    let x = column [| 0. .. 7. |]
    let y = Array.map sin [| 0. .. 7. |]
    let start = Kernels.Exponential(variance = 1., lengthScale = 1.)
    let trend = LinearTrend.Independent(ReadOnlySpan [| 0.; 0. |], ReadOnlySpan [| 1.; 0. |])
    let plan =
        GaussianProcessRegressors.EstimatedLengthScale(
            start,
            noiseVariance = 0.01,
            trend = trend,
            options = LbfgsOptions(MaxIterations = 1)
        )
    let estimate = nonNull (plan.Fit(x, y).LengthScaleEstimate)
    Assert.False(estimate.Converged)
    Assert.Equal(SolverStatus.IterationLimit, estimate.Status)
    Assert.True(estimate.LogMarginalLikelihood > estimate.InitialLogMarginalLikelihood)

    for length in [ 0.; -1.; nan ] do
        Assert.Throws<ArgumentOutOfRangeException>(fun () -> Kernels.Exponential(1., length) |> ignore) |> ignore

    let sum = start + Kernels.Constant(1.)
    Assert.Throws<ArgumentException>(fun () ->
        GaussianProcessRegressors.EstimatedLengthScale(sum, noiseVariance = 0.01) |> ignore)
    |> ignore
    use source = new CancellationTokenSource()
    source.Cancel()
    Assert.Throws<OperationCanceledException>(fun () -> plan.Fit(x, y, cancellationToken = source.Token) |> ignore)
    |> ignore

[<Fact>]
let ``predictions accept floats and other numbers`` () =
    let matrix (data: 'T array) = Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))
    let model = plan.FitNumeric(matrix [| -1; 0; 1 |], [| 1; 4; 4 |])
    let expected = model.Predict(matrix [| 2.; 0.5 |])
    Assert.Equal<float>(expected, model.Predict(matrix [| 2.f; 0.5f |]))
    Assert.Equal<float>(expected, model.Predict(matrix [| 2m; 0.5m |]))
    Assert.Equal<float>(model.Predict(matrix [| 2. |]), model.Predict(matrix [| 2 |]))

    let output = Array.zeroCreate<float> 2
    let doubles = (matrix [| 2.; 0.5 |]).AsReadOnlyTensorSpan()
    model.PredictInto(&doubles, Span<float>(output))
    Assert.Equal<float>(expected, output)
    Array.Clear(output)
    let singles = (matrix [| 2.f; 0.5f |]).AsReadOnlyTensorSpan()
    model.PredictInto(&singles, Span<float>(output))
    Assert.Equal<float>(expected, output)

    // The interface has the same methods.
    let contract = model :> IRegressionModel
    Assert.Equal<float>(expected, contract.Predict(matrix [| 2.; 0.5 |]))
    Assert.Equal<float>(expected, contract.Predict(matrix [| 2.f; 0.5f |]))
    Assert.Throws<ArgumentException>("features", fun () -> model.Predict(matrix [| nanf |]) |> ignore)

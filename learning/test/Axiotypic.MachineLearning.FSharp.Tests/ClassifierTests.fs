// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.ClassifierTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Axiotypic.Numerics.LinearAlgebra
open Xunit

let private column (data: double[]) = Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

// One column that holds a one in each of these rows.
let private ones (rows: int) (rowIndices: int array) =
    let columns = Array.create rowIndices.Length 0
    let values = Array.create rowIndices.Length 1.
    SparseMatrix.FromCoordinates(rows, 1, ReadOnlySpan rowIndices, ReadOnlySpan columns, ReadOnlySpan values)

[<Fact>]
let ``the constant classifier gives the share of positive rows`` () =
    let y = [| 0.; 1.; 0.; 0. |]
    let rule = LabelRule(threshold = 0.25)
    let dense = Classifiers.PositiveShare(rule).Fit(column [| 1.; 2.; 3.; 4. |], y)
    let sparse = Classifiers.PositiveShare(rule).Fit(ones 4 [| 0; 2 |], ReadOnlySpan y)

    for model in [ dense; sparse ] do
        Assert.Equal<float>([| 0.25 |], model.PredictProbabilities(column [| 5. |]))
        Assert.Equal<float>([| 0.25; 0.25 |], model.PredictProbabilities(ones 2 [| 1 |]))
        Assert.Equal(-log 3., model.PredictLogOdds(column [| 5. |])[0], 15)
        // A tie at the threshold gives the positive label.
        Assert.Equal<float>([| 1. |], model.PredictLabels(column [| 5. |]))

    let output = Array.zeroCreate<float> 1
    let features = (column [| 5. |]).AsReadOnlyTensorSpan()
    dense.PredictProbabilitiesInto(&features, output)
    Assert.Equal<float>([| 0.25 |], output)

[<Fact>]
let ``zero as the positive label is the event scored by the metrics`` () =
    let ages = Tensor.Create([| 5; 6; 7; 8 |], ReadOnlySpan<nativeint>([| 4n; 1n |]))
    let passed = [| 0.; 0.; 0.; 1. |]
    let rule = LabelRule(positiveLabel = 0., negativeLabel = 1.)
    let model = Classifiers.PositiveShare(rule).FitNumeric(ages, passed)
    let probabilities = model.PredictProbabilities ages
    let observed = model.LabelRule.EncodeTargets passed
    Assert.Equal<float>([| 1.; 1.; 1.; 0. |], observed)
    Assert.Equal(0.1875, Metrics.BrierScore(observed, probabilities))
    Assert.Equal(0.4375, Metrics.BrierScore(passed, probabilities))
    Assert.Equal(0.75, Metrics.Rank(observed, probabilities).AveragePrecision)

[<Theory>]
[<InlineData(1., 0.)>]
[<InlineData(0., 1.)>]
[<InlineData(0., 7.)>]
let ``original labels and a rule give the same scores as encoded labels`` (positive, negative) =
    let rule = LabelRule(positiveLabel = positive, negativeLabel = negative)
    let labels = [| positive; negative; negative; positive |]
    let probabilities = [| 0.8; 0.3; 0.6; 0.4 |]
    let weights = [| 1.; 3.; 0.; 2. |]
    let encoded = rule.EncodeTargets labels
    Assert.Equal<float>([| 1.; 0.; 0.; 1. |], encoded)

    // The squared errors are 0.04, 0.09, 0.36 and 0.36.
    Assert.Equal(0.2125, Metrics.BrierScoreFromLabels(labels, probabilities, rule), 15)
    Assert.Equal(1.03 / 6., Metrics.BrierScoreFromLabels(labels, probabilities, rule, weights), 15)
    Assert.Equal(Metrics.LogLoss(encoded, probabilities), Metrics.LogLossFromLabels(labels, probabilities, rule))
    Assert.Equal(
        Metrics.LogLoss(encoded, probabilities, weights),
        Metrics.LogLossFromLabels(labels, probabilities, rule, weights)
    )

    // The event wins three of the four pairs. Without the row of weight zero it wins both.
    Assert.Equal(0.75, Metrics.AreaUnderRocCurveFromLabels(labels, probabilities, rule))
    Assert.Equal(1., Metrics.AreaUnderRocCurveFromLabels(labels, probabilities, rule, weights))
    Assert.Equal(5. / 6., Metrics.AveragePrecisionFromLabels(labels, probabilities, rule), 15)
    Assert.Equal(1., Metrics.AveragePrecisionFromLabels(labels, probabilities, rule, weights))
    Assert.Equal(0.5, Metrics.RankFromLabels(labels, probabilities, rule).Top(2).Recall)
    Assert.Equal(1., Metrics.RankFromLabels(labels, probabilities, rule, weights).Top(2).Recall)

    let invalid = [| positive; 3.; negative; positive |]
    let error =
        Assert.Throws<ArgumentException>(fun () ->
            Metrics.BrierScoreFromLabels(invalid, probabilities, rule, weights) |> ignore)
    Assert.Equal("labels", error.ParamName)
    Assert.Contains("row 1", error.Message)

[<Fact>]
let ``a report without models still names the event`` () =
    let labels = [| 7.; 0.; 7.; 0. |]
    let features = column [| 1.; 2.; 3.; 4. |]
    let split = Splits.KFold(2, shuffle = false)
    let rule = LabelRule(positiveLabel = 0., negativeLabel = 7.)
    let scores = ValidationScores(ValidationScore.BrierScore)
    let report = Validation.CrossValidate(scores, Classifiers.PositiveShare rule, features, labels, split)
    Assert.Empty report.FoldModels
    Assert.Equal(Nullable 0., report.PositiveLabel)
    Assert.Equal(Nullable 7., report.NegativeLabel)
    let probabilities = Seq.toArray report.Predictions
    Assert.Equal(report.PooledScore, Metrics.BrierScoreFromLabels(labels, probabilities, rule))

    let regression = Validation.CrossValidate(Regressors.Mean(), features, labels, split)
    Assert.False regression.PositiveLabel.HasValue

[<Fact>]
let ``a classifier predicts on the same integer features it fitted`` () =
    let x = Tensor.Create([| 1; 2; 3; 4 |], ReadOnlySpan<nativeint>([| 4n; 1n |]))
    let y = [| 2; 7; 7; 7 |]
    let model = Classifiers.Logistic(1., LabelRule(2., 7.)).FitNumeric(x, y)
    let converted = column [| 1.; 2.; 3.; 4. |]
    Assert.Equal<float>([| 1.; 0.; 0.; 0. |], model.LabelRule.EncodeTargets(ReadOnlySpan y))
    Assert.Equal<float>(model.PredictLabels converted, model.PredictLabels x)
    Assert.Equal<float>(model.PredictLogOdds converted, model.PredictLogOdds x)
    Assert.Equal<float>(model.PredictProbabilities converted, model.PredictProbabilities x)
    let view = x.AsReadOnlyTensorSpan()
    let output = Array.zeroCreate<float> 4
    model.PredictLabelsInto(&view, output)
    Assert.Equal<float>(model.PredictLabels converted, output)
    model.PredictLogOddsInto(&view, output)
    Assert.Equal<float>(model.PredictLogOdds converted, output)
    model.PredictProbabilitiesInto(&view, output)
    Assert.Equal<float>(model.PredictProbabilities converted, output)

[<Fact>]
let ``a weighted classifier fits and scores the positive label`` () =
    let x = column [| 1.; 2.; 3.; 4. |]
    let y = [| 2.; 7.; 2.; 7. |]
    let weights = [| 3.; 1.; 1.; 4. |]
    let rule = LabelRule(2., 7.)
    let plan = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(1., rule))
    let fit (classifier: IWeightedBinaryClassifier<_>) = classifier.FitWeighted(x, y, weights)
    let model = fit plan
    Assert.True(plan.AcceptsWeights)
    Assert.Equal(24. / 9., model.Standardizer.Means[0], 1e-14)
    Assert.True(model.Model.Slopes[0] < 0.)

    let split = Splits.KFold(2, shuffle = false)
    let baseline = Classifiers.PositiveShare rule

    let brier =
        WeightedRegressionMetric(fun labels probabilities weights -> Metrics.BrierScore(labels, probabilities, weights))

    let report = Validation.CrossValidateWeighted(baseline, x, y, weights, split, brier)
    Assert.Equal<float seq>([ 0.2; 0.2; 0.75; 0.75 ], report.Predictions)

    let scored = Validation.CrossValidateWeighted(baseline, x, y, weights, split, weightUse = WeightUse.ScoreOnly)
    Assert.Equal(0.5, scored.PooledScore)

[<Fact>]
let ``weights of one allow a cut within a row`` () =
    let labels = [| 1.; 0.; 0. |]
    let scores = [| 3.; 2.; 1. |]
    let weights = [| 1.; 1.; 1. |]
    let weighted = Metrics.Rank(labels, scores, weights)
    Assert.Equal(0.5, Metrics.Rank(labels, scores).TopShare(0.5).Precision)
    Assert.Equal(2. / 3., weighted.TopShare(0.5).Precision)
    let halves = weighted.Divide(2)
    Assert.Equal(1.5, halves[0].Weight)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``validation rejects a model that reverses the declared labels`` changePlan =
    let mutable rule = LabelRule()
    let reversed = LabelRule(0., 1.)

    let plan =
        { new IBinaryClassifier<PositiveShareClassificationModel> with
            member _.LabelRule = rule
            member _.Fit(features, targets, settings, token) =
                if changePlan then rule <- reversed

                Classifiers.PositiveShare(reversed).Fit(features, targets, settings, token)
        }

    let x = column [| 1.; 2.; 3.; 4.; 5.; 6. |]
    let split = Splits.FromAssignments [| -1; -1; -1; -1; 0; 0 |]
    let y = [| 0.; 0.; 0.; 1.; 1.; 1. |]
    let control = Validation.CrossValidate(Classifiers.PositiveShare(), x, y, split)
    Assert.Equal(0.75, control.PooledScore)
    let validate () = Validation.CrossValidate(plan, x, y, split) |> ignore
    let error = Assert.Throws<InvalidOperationException>(validate)
    Assert.Contains("label rule", error.Message, StringComparison.Ordinal)

[<Fact>]
let ``cross validation accepts a classifier with dense and with sparse features`` () =
    let y = [| 1.; 0.; 0.; 1.; 0.; 1. |]
    let plan = Classifiers.PositiveShare()
    let x = column [| 1.; 2.; 3.; 4.; 5.; 6. |]
    let counts = ones 6 [| 0; 3 |]
    let split = Splits.KFold(folds = 6)
    let options = FitOptions(Seed = 42UL)

    let rootMeanSquaredError =
        RegressionMetric(fun targets predictions -> Metrics.RootMeanSquaredError(targets, predictions))

    // Each row is held out alone. The other five have two or three positive rows.
    for report in
        [
            Validation.CrossValidate(plan, x, y, split)
            Validation.CrossValidate(plan, x, y, split, options)
            Validation.CrossValidate(plan, x, y, split, options, CancellationToken.None)
            Validation.CrossValidate(plan, x, y, split, cancellationToken = CancellationToken.None)
            Validation.CrossValidate(plan, x, y, split, rootMeanSquaredError, options)
            Validation.CrossValidate(plan, counts, y, split)
            Validation.CrossValidate(plan, counts, y, split, options)
            Validation.CrossValidate(plan, counts, y, split, rootMeanSquaredError, options, CancellationToken.None)
        ] do
        Assert.Equal<float seq>([ 0.4; 0.6; 0.6; 0.4; 0.6; 0.4 ], report.Predictions)
        Assert.Equal(0.6, report.PooledScore, 15)

let private validate (plan: IBinaryClassifier<_>) features targets split (metric: RegressionMetric) =
    Validation.CrossValidate(plan, features, targets, split, metric)

let private validateSparse (plan: ISparseBinaryClassifier<_>) features targets split =
    Validation.CrossValidate(plan, features, targets, split)

[<Fact>]
let ``a function that knows the kind of classifier can leave the features without a type`` () =
    let y = [| 1.; 1.; 0.; 0. |]
    let split = Splits.KFold(2, shuffle = false)
    let metric = RegressionMetric(fun targets predictions -> Metrics.MeanAbsoluteError(targets, predictions))

    let error =
        Assert.Throws<ArgumentException>(fun () ->
            validate (Classifiers.PositiveShare()) (column [| 1.; 2.; 3.; 4. |]) y split metric |> ignore)

    Assert.StartsWith("Every row that fold 0 trains on has the label 0,", error.Message, StringComparison.Ordinal)
    let stratified = Splits.StratifiedKFold(2, y)
    let report = validateSparse (Classifiers.PositiveShare()) (ones 4 [| 0; 2 |]) y stratified
    Assert.Equal<float seq>([ 0.5; 0.5; 0.5; 0.5 ], report.Predictions)

// Neither helper states a type for its argument. An overload of Then on Pipeline itself would stop the first compiling.
let private standardizeAndRegress regressor = Pipeline.Start(Transforms.Standardize()).Then(regressor)

let private standardizeAndClassify (classifier: IBinaryClassifier<_>) =
    Pipeline.Start(Transforms.Standardize()).Then(classifier)

[<Fact>]
let ``logistic regression follows a standardizer`` () =
    // The standardized ages are -1 and 1. A slope of ln 3 then gives 1/4 and 3/4, and this penalty makes it the best.
    let penalty = 0.5 / log 3.
    let ages = column [| 5.; 7. |]
    let passed = [| 0.; 1. |]

    for plan in
        [
            Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(penalty = penalty))
            standardizeAndClassify (Classifiers.Logistic penalty)
        ] do
        let model = plan.Fit(ages, passed)
        // The default tolerance is 1e-8 for the root mean square error of the two probabilities, so one of them can be off
        // by 1.5e-8. The slope can then be off by 4 sqrt(2 / penalty) times 1e-8, or 8.4e-8.
        Assert.Equal(log 3., model.Model.Slopes[0], 1e-7)
        Assert.Equal(0., model.Model.Intercept, 1e-7)
        let probabilities = model.PredictProbabilities ages
        Assert.Equal(0.25, probabilities[0], 1.5e-8)
        Assert.Equal(0.75, probabilities[1], 1.5e-8)
        Assert.Equal<float>([| 0.; 1. |], model.PredictLabels ages)

    let regression = (standardizeAndRegress (Regressors.Ridge 2.)).Fit(ages, passed)
    Assert.Equal(0.75, regression.Predict(ages)[1], 12)

[<Fact>]
let ``cross validation fits logistic regression without the held out rows`` () =
    let plan =
        Pipeline
            .Start(Transforms.Standardize())
            .Then(Classifiers.Logistic(1., LabelRule(threshold = 0.6), maxIterations = 100))

    let ages = column [| 5.; 6.; 7.; 8.; 9.; 10.; 11.; 12. |]
    let passed = [| 0.; 0.; 0.; 1.; 0.; 1.; 1.; 1. |]
    let report = Validation.CrossValidate(plan, ages, passed, Splits.KFold(8, shuffle = false))
    // From scikit-learn 1.10.0, with StandardScaler and LogisticRegression(alpha=1).
    Assert.Equal(0.1624674485, report.Predictions[0], 1e-8)
    Assert.Equal(0.4213296827, report.PooledScore, 1e-8)
    Assert.Equal(0.6, plan.LabelRule.Threshold)

// Again, neither helper states a type for its argument.
let private scaleAndRegress regressor = SparsePipeline.Start(Transforms.ScaleSparse()).Then(regressor)

let private scaleAndClassify (classifier: ISparseBinaryClassifier<_>) =
    SparsePipeline.Start(Transforms.ScaleSparse()).Then(classifier)

[<Fact>]
let ``logistic regression fits a sparse matrix, also after a scaler`` () =
    // The column is one and zero, so its standard deviation is 1/2 and the scaled values are two and zero. A slope of ln 3
    // then gives 3/4 and 1/4, and this penalty makes it the best. Without the scaler, a quarter of the penalty gives twice
    // the slope and the same probabilities.
    let penalty = 0.5 / log 3.
    let word = ones 2 [| 0 |]
    let spam = [| 1.; 0. |]

    let check slope (probabilities: float array) =
        Assert.Equal(log 3., slope, 1e-7)
        Assert.Equal(0.75, probabilities[0], 1.5e-8)
        Assert.Equal(0.25, probabilities[1], 1.5e-8)

    let alone = Classifiers.Logistic(penalty / 4.).Fit(word, ReadOnlySpan spam)
    check (alone.Slopes[0] / 2.) (alone.PredictProbabilities word)
    check (alone.Slopes[0] / 2.) (alone.PredictProbabilities(column [| 1.; 0. |]))

    for plan in
        [
            SparsePipeline.Start(Transforms.ScaleSparse()).Then(Classifiers.Logistic(penalty = penalty))
            scaleAndClassify (Classifiers.Logistic penalty)
        ] do
        let model = plan.Fit(word, ReadOnlySpan spam)
        check model.Model.Slopes[0] (model.PredictProbabilities word)
        Assert.Equal<float>([| 0.5 |], model.Scaler.Scales.ToArray())
        Assert.Equal<float>([| 1.; 0. |], model.PredictLabels word)

    let regression = (scaleAndRegress (Regressors.SparseRidge 2.)).Fit(word, ReadOnlySpan spam)
    Assert.Equal(0.75, regression.Predict(word)[0], 12)

[<Fact>]
let ``cross validation accepts logistic regression with a sparse matrix`` () =
    let plan = scaleAndClassify (Classifiers.Logistic(1., LabelRule(threshold = 0.6)))
    let word = ones 8 [| 0; 3; 4; 6; 7 |]
    let spam = [| 1.; 0.; 0.; 1.; 0.; 1.; 1.; 1. |]
    let split = Splits.KFold(8, shuffle = false)
    let report = Validation.CrossValidate(plan, word, spam, split)
    // From scikit-learn 1.10.0, with StandardScaler(with_mean=False) and LogisticRegression(alpha=1).
    Assert.Equal(0.6835641379, report.Predictions[0], 1e-8)
    Assert.Equal(0.5550340100, report.PooledScore, 1e-8)
    Assert.Equal(0.6, plan.LabelRule.Threshold)

    let alone = Validation.CrossValidate(Classifiers.Logistic 1., word, spam, split)
    Assert.Equal(0.5481527609, alone.PooledScore, 1e-8)

[<Fact>]
let ``the same decisions from labels and probabilities give the same costs`` () =
    let labels = [| 0.; 0.; 1.; 1. |]
    let probabilities = [| 0.1; 0.4; 0.35; 0.8 |]
    let predicted = [| 0.; 1.; 1.; 1. |]
    let rule = LabelRule(threshold = 0.35)
    let table = Metrics.DecisionsFromProbabilities(labels, probabilities, rule)
    let direct = Metrics.DecisionsFromLabels(labels, predicted, rule)
    Assert.Equal(2, table.TruePositives)
    Assert.Equal(1, table.FalsePositives)
    Assert.Equal(0.8, direct.F1)
    Assert.Equal(direct.F1, table.F1)
    Assert.Equal(1., table.TotalCost(falsePositiveCost = 1., falseNegativeCost = 4.))
    let weights = [| 1.; 2.; 0.; 1. |]
    let weighted = Metrics.DecisionsFromLabels(labels, predicted, rule, weights)
    let fromProbabilities = Metrics.DecisionsFromProbabilities(labels, probabilities, rule, weights)
    Assert.Equal(0.5, weighted.MeanCost(1., 4.))
    Assert.Equal(weighted.MeanCost(1., 4.), fromProbabilities.MeanCost(1., 4.))

[<Fact>]
let ``changing the threshold leaves log loss fixed when zero is the event`` () =
    let labels = [| 0.; 7.; 0.; 7. |]
    let features = column [| 1.; 2.; 3.; 4. |]
    let split = Splits.KFold(2, shuffle = false)
    let score threshold =
        let rule = LabelRule(0., 7., threshold)
        let plan = Classifiers.PositiveShare rule
        let scores =
            ValidationScores(ValidationScore.LogLoss, ValidationScore.F1 rule, ValidationScore.MeanCost(rule, 1., 4.))
        let report = Validation.CrossValidate(scores, plan, features, labels, split)
        let fitted = plan.Fit(features, labels)
        let direct = Metrics.DecisionsFromLabels(labels, fitted.PredictLabels features, rule)
        Assert.Equal(direct.F1, report.Metrics[1].PooledScore.Value)
        Assert.Equal(direct.MeanCost(1., 4.), report.Metrics[2].PooledScore.Value)
        report

    let lower = score 0.5
    let upper = score 0.6
    Assert.Equal<float>(lower.Predictions, upper.Predictions)
    Assert.Equal(lower.PooledScore, upper.PooledScore)
    Assert.Equal(2. / 3., lower.Metrics[1].PooledScore.Value)
    Assert.Equal(0., upper.Metrics[1].PooledScore.Value)

[<Fact>]
let ``a typed list uses the same cost for the plan and the rule in each outer fold`` () =
    let rule = LabelRule(0., 7.)
    let labels = [| 0.; 7.; 0.; 7.; 0.; 7.; 0.; 7. |]
    let features = column [| 1.; 2.; 3.; 4.; 5.; 6.; 7.; 8. |]
    let split = Splits.KFold(2, shuffle = false)
    let search = ThresholdSearch(ValidationScore.TotalCost(rule, 1., 4.))
    let plans: IBinaryClassifier<PositiveShareClassificationModel>[] =
        [| Classifiers.PositiveShare(LabelRule(0., 7., 0.9)); Classifiers.PositiveShare rule |]

    let selected = Validation.SelectThreshold(plans, features, labels, split, search)
    let report =
        Validation.EvaluateThreshold(plans, features, labels, split, (fun _ -> split :> ValidationSplit), search)
    Assert.Equal(0, selected.BestIndex)
    Assert.Equal(rule, selected.LabelRule)
    Assert.Equal<float>(selected.PredictLabels features, report.Decisions)
    Assert.Equal(4., report.Outer.PooledScore)
    Assert.All(report.Selections, fun fold -> Assert.Equal(rule, fold.LabelRule))
    Assert.Equal(Nullable 0., report.Outer.PositiveLabel)

[<Fact>]
let ``a selection gives probabilities and labels for dense and sparse rows`` () =
    // Rows at zero have both labels, so their probability is one half. The plan makes that tie negative.
    let original = LabelRule(7., 2., 0.5, false)
    let plan = Classifiers.Logistic(0.3, original)
    let features = column [| -1.; 1.; 0.; 0.; -1.; 1.; 0.; 0. |]
    let labels = [| 2.; 7.; 2.; 7.; 2.; 7.; 2.; 7. |]
    let split = Splits.FromAssignments [| 0; 0; 0; 0; 1; 1; 1; 1 |]
    let search = ThresholdSearch(ValidationScore.TotalCost(LabelRule(7., 2.), 1., 4.))
    let chosen = Validation.SelectThreshold(plan, features, labels, split, search)
    let next = column [| 0.; 1.; -1. |]
    let chance = chosen.PredictProbabilities next
    Assert.Equal(0.5, chance[0])
    Assert.Equal<float>(chosen.ProbabilityModel.PredictProbabilities next, chance)
    Assert.Equal<float>([| 7.; 7.; 2. |], chosen.PredictLabels next)
    Assert.Equal<float>([| 2.; 7.; 2. |], chosen.ProbabilityModel.PredictLabels next)

    let view = next.AsReadOnlyTensorSpan()
    let sparseNext = SparseMatrix.FromDense(&view)
    Assert.Equal<float>(chance, chosen.PredictProbabilities sparseNext)
    Assert.Equal<float>([| 7.; 7.; 2. |], chosen.PredictLabels sparseNext)

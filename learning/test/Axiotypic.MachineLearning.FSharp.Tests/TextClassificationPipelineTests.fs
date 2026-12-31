// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.TextClassificationPipelineTests

open System
open System.IO
open Axiotypic.MachineLearning
open Axiotypic.Numerics.Serialization
open Xunit

let private documents = [ "red red"; "blue"; "red"; "blue"; "green"; "green" ]
let private labels = [| 1.; 0.; 1.; 0.; 0.; 1. |]
let private split = Splits.FromAssignments [| -1; -1; -1; -1; 0; 0 |]
let private draws = Splits.Repeat(split, 2)
let private start = TextPipeline.Start(Transforms.CountWords(minDocuments = 2))

[<Fact>]
let ``the held-out word and the empty document give the same probability`` () =
    let classifier = start.Then(Classifiers.Logistic 1.)
    let fit = classifier.Fit(documents |> List.take 4, ReadOnlySpan labels[0..3])
    let scores = ValidationScores(ValidationScore.BrierScore, KeepModels = true)
    let report = Validation.CrossValidate(classifier, scores, documents, labels, split)
    let repeated = Validation.CrossValidateRepeated(classifier, scores, documents, labels, draws)
    let test = [ "green"; "green"; "" ]
    let expected = fit.PredictProbabilities test
    Assert.Equal<string seq>([ "blue"; "red" ], report.FoldModels[0].WordCounter.Words)
    Assert.Equal<float>(expected, report.FoldModels[0].PredictProbabilities test)
    Assert.Equal<float>([| 0.; 0.; 0. |], fit.PredictLabels test)
    Assert.Equal<float>(fit.PredictLogOdds test, report.FoldModels[0].PredictLogOdds test)
    Assert.Equal<int>([| 0; 0; 0; 0; 2; 2 |], repeated.TestCounts)
    for p in repeated.Predictions do
        Assert.Equal(0.428100, p.Value, 0.000001)
        Assert.Equal(expected[2], p.Value)
        Assert.Equal(report.Predictions[p.Row], p.Value)

[<Fact>]
let ``pairs tell documents with the same words apart`` () =
    // Two training documents have each pair. The last two documents have the same words in another order.
    let training = [ "cheap not quiet"; "quiet not cheap"; "cheap not quiet"; "quiet not cheap" ]
    let probabilities counter =
        let plan = TextPipeline.Start(counter).Then(Classifiers.Logistic 1.)
        let model = plan.Fit(training, ReadOnlySpan [| 1.; 0.; 1.; 0. |])
        model.PredictProbabilities [ "Cheap, not quiet."; "Quiet, not cheap." ]
    let words = probabilities (Transforms.CountWords 2)
    let pairs = probabilities (Transforms.CountWordsAndPairs 2)
    Assert.Equal<float>([| 0.5; 0.5 |], words)
    Assert.True(pairs[0] > 0.6 && pairs[1] < 0.4)

[<Fact>]
let ``a classifier of weighted words ignores how often the only known word occurs`` () =
    let plan = start.Then(Transforms.WeightWords()).Then(Classifiers.Logistic 0.1)
    let scores = ValidationScores(ValidationScore.LogLoss, KeepModels = true)
    let report = Validation.CrossValidate(plan, scores, documents, labels, split)
    let model = report.FoldModels[0]

    // Two of the four training documents have each word.
    Assert.Equal(1. + log (5. / 3.), (nonNull model.Weighter).Weights[0], 15)
    Assert.Equal(1. + log (5. / 3.), (nonNull model.Weighter).Weights[1], 15)
    let probabilities = model.PredictProbabilities [ "red"; "red red red"; "blue"; "green" ]
    Assert.Equal(probabilities[0], probabilities[1], 15)
    Assert.True(probabilities[0] > 0.6 && probabilities[2] < 0.4)
    Assert.Equal(report.Predictions[4], probabilities[3])

[<Fact>]
let ``a scaled classifier keeps the original label rule`` () =
    let rule = LabelRule(positiveLabel = 0., negativeLabel = 1.)
    let plan = start.Then(Transforms.ScaleSparse()).Then(Classifiers.Logistic(1., rule))
    let scores = ValidationScores(ValidationScore.LogLoss, KeepModels = true)
    let report =
        Validation.CrossValidate(
            scores = scores,
            classifier = plan,
            documents = documents,
            targets = labels,
            split = split
        )
    let model = report.FoldModels[0]
    Assert.NotNull model.Scaler
    Assert.Same(rule, model.LabelRule)
    Assert.Equal(model.PredictProbabilities([ "" ])[0], report.Predictions[4])

let private reload (model: FittedTextClassificationPipeline<'Model>) =
    use stream = new MemoryStream()
    model.Save stream
    stream.Position <- 0L
    TextPipeline.LoadClassifier<LogisticClassificationModel> stream

[<Fact>]
let ``a loaded classifier keeps the probability of an unknown word and its decision at a tie`` () =
    let training = documents |> List.take 4
    let test = [ "green"; ""; "Red, RED!"; "blue" ]
    let fit rule = start.Then(Classifiers.Logistic(1., rule)).Fit(training, ReadOnlySpan labels[0..3])
    let loaded = reload (fit (LabelRule()))
    let probability = loaded.PredictProbabilities(test)[0]
    Assert.Equal(0.428100, probability, 0.000001)
    Assert.Equal<string seq>([ "blue"; "red" ], loaded.WordCounter.Words)
    Assert.Equal(SavedTrainingData.None, loaded.TrainingData)

    // The rule does not change the fit, so "green" now lies exactly on the threshold.
    for tieIsPositive in [ true; false ] do
        let rule = LabelRule(threshold = probability, tieIsPositive = tieIsPositive)
        let tied = fit rule
        let loaded = reload tied
        Assert.Equal(rule, loaded.LabelRule)
        Assert.Equal<float>(tied.PredictLogOdds test, loaded.PredictLogOdds test)
        Assert.Equal<float>(tied.PredictProbabilities test, loaded.PredictProbabilities test)
        Assert.Equal<float>(tied.PredictLabels test, loaded.PredictLabels test)
        Assert.Equal((if tieIsPositive then 1. else 0.), loaded.PredictLabels(test)[0])

[<Fact>]
let ``a file that is too large or of another kind does not load`` () =
    let training = documents |> List.take 4
    let model = start.Then(Classifiers.Logistic 1.).Fit(training, ReadOnlySpan labels[0..3])
    use stream = new MemoryStream()
    model.Save(stream, SavedFileLimits())
    let limits = SavedFileLimits(MaxFileBytes = stream.Length - 1L)
    let fails load =
        stream.Position <- 0L
        Assert.Throws<FormatException>(fun () -> load () |> ignore).Message

    Assert.StartsWith(
        "LimitExceeded. ",
        fails (fun () -> TextPipeline.LoadClassifier<LogisticClassificationModel>(stream, limits))
    )
    Assert.StartsWith("UnknownFormat. ", fails (fun () -> TextPipeline.Load<SparseRidgeRegressionModel> stream))
    Assert.Throws<NotSupportedException>(fun () -> model.Save(Stream.Null, limits)) |> ignore

[<Fact>]
let ``existing text regression helpers still infer the plan`` () =
    let scores = ValidationScores(ValidationScore.RootMeanSquaredError)
    let validate regressor = Validation.CrossValidate(scores, regressor, documents, labels, split)
    let repeat regressor = Validation.CrossValidateRepeated(regressor, documents, labels, draws, scores)
    let named regressor =
        Validation.CrossValidateRepeated(
            plan = regressor,
            documents = documents,
            targets = labels,
            split = draws,
            scores = scores
        )
    let ridge = start.Then(Regressors.SparseRidge 1.)
    let namedSingle regressor =
        Validation.CrossValidate(
            scores = scores,
            plan = regressor,
            documents = documents,
            targets = labels,
            split = split
        )
    let expected = (validate ridge).PooledScore
    Assert.Equal(expected, (namedSingle ridge).PooledScore)
    Assert.Equal(expected, (repeat ridge).MeanPooledScore)
    Assert.Equal(expected, (named ridge).MeanPooledScore)

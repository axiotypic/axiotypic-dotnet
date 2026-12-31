// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.TextPipelineTests

open System
open Axiotypic.MachineLearning
open Axiotypic.Numerics.LinearAlgebra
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
let ``pairs of adjacent words get columns too`` () =
    let counter = Transforms.CountWordsAndPairs(minDocuments = 1).Fit [ "red blue red" ]
    Assert.Equal<string seq>([ "blue"; "blue red"; "red"; "red blue" ], counter.Words)
    let counts = counter.Transform [ "Red, blue!"; "red green blue" ]
    Assert.Equal(1., counts[0, 3])
    Assert.Equal(0., counts[1, 3])
    Assert.True counter.IncludesPairs

[<Fact>]
let ``rare words get larger weights and each row has length 1`` () =
    // WordWeighterTests.cs explains the values.
    let colors = [ "red red"; "red blue"; "blue green" ]
    let counter = Transforms.CountWords().Fit colors
    let weighter = Transforms.WeightWords().Fit(counter.Transform colors)
    Assert.Equal(3, weighter.FeatureCount)
    Assert.Equal(1.2876820724517809, weighter.Weights[0], 15)
    Assert.Equal(1.6931471805599453, weighter.Weights[1], 15)
    let weighted = weighter.Transform(counter.Transform [ "red red blue"; "pink" ])
    Assert.Equal(0.5085423203783268, weighted[0, 0], 15)
    Assert.Equal(0.8610369959439764, weighted[0, 2], 15)
    Assert.Equal(2, weighted.StoredCount)

    // A value of 1/2 is not a count.
    let half = SparseMatrix.FromCoordinates(1, 3, ReadOnlySpan [| 0 |], ReadOnlySpan [| 0 |], ReadOnlySpan [| 0.5 |])
    Assert.Throws<ArgumentException>("counts", fun () -> weighter.Transform half |> ignore) |> ignore

[<Fact>]
let ``a pipeline of weighted words ignores how often its only word occurs`` () =
    // One word, so every document that has it gets the value 1. The slope and intercept are those of the next test.
    let plan =
        TextPipeline
            .Start(Transforms.CountWords())
            .Then(Transforms.WeightWords())
            .Then(Regressors.SparseRidge(penalty = 0.5))
    let model = plan.Fit([ "yes"; "" ], ReadOnlySpan [| 3.; 1. |])
    let predictions = model.Predict [ "yes"; "Yes yes yes!"; "no" ]
    Assert.Equal(2.5, predictions[0], 12)
    Assert.Equal(2.5, predictions[1], 12)
    Assert.Equal(1.5, predictions[2], 12)
    Assert.Null model.Scaler
    Assert.Equal(1. + log 1.5, (nonNull model.Weighter).Weights[0], 15)

    let weighted = TextPipeline.Start(Transforms.CountWords()).Then(Transforms.WeightWords())
    Assert.Throws<InvalidOperationException>(fun () -> weighted.Then(Transforms.ScaleSparse()) |> ignore) |> ignore

[<Fact>]
let ``a function can pass on a scaler without a type`` () =
    // This must compile, so the step for word weights is an extension method.
    let start = TextPipeline.Start(Transforms.CountWords())
    let scaled step = start.Then(step)
    let named step = start.Then(transform = step)
    let weighted (step: WordWeighter) = start.Then(step)

    let fit (plan: TextPipeline) =
        plan.Then(Regressors.SparseRidge(penalty = 0.5)).Fit([ "yes"; "" ], ReadOnlySpan [| 3.; 1. |])

    Assert.NotNull (fit (scaled (Transforms.ScaleSparse()))).Scaler
    Assert.NotNull (fit (named (Transforms.ScaleSparse()))).Scaler
    Assert.NotNull (fit (weighted (Transforms.WeightWords()))).Weighter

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
    Assert.Null model.Weighter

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

let private candidates =
    [
        for minimum in [ 1; 2 ] do
            for penalty in [ 0.5; 5. ] ->
                TextPipeline
                    .Start(Transforms.CountWords(minDocuments = minimum))
                    .Then(Transforms.ScaleSparse())
                    .Then(Regressors.SparseRidge penalty)
    ]

let private holdout = Splits.FromAssignments [| 0; -1; -1; 0; -1; -1 |]
let private scores = ValidationScores(ValidationScore.RootMeanSquaredError, KeepModels = true)

[<Fact>]
let ``the selected model keeps its words and typed regressor after saving`` () =
    let choice = Validation.SelectBest(scores, candidates, documents, targets, holdout)
    let winner = candidates[choice.BestIndex]
    let report = Validation.CrossValidate(scores, winner, documents, targets, holdout)
    Assert.Equal<double>(report.Predictions, choice.Predictions)
    Assert.Equal<string>(report.FoldModels[0].WordCounter.Words, choice.FoldModels[0].WordCounter.Words)
    let expected = winner.Fit(documents, ReadOnlySpan targets)
    let queries = [ "green apple"; "pear plum"; ""; "unknown" ]
    Assert.Equal<double>(expected.Predict queries, choice.Model.Predict queries)
    use stream = new IO.MemoryStream()
    choice.Model.Save stream
    stream.Position <- 0L
    let loaded = TextPipeline.Load<SparseRidgeRegressionModel> stream
    Assert.Equal(choice.Model.Model.Penalty, loaded.Model.Penalty)
    Assert.Equal<string>(expected.WordCounter.Words, loaded.WordCounter.Words)
    Assert.Equal<double>(choice.Model.Predict queries, loaded.Predict queries)

[<Fact>]
let ``the outer text model learns words from the four training orders`` () =
    let result =
        Validation.EvaluateSelection(
            scores,
            candidates,
            documents,
            targets,
            holdout,
            fun rows -> Splits.KFold(rows.Count, shuffle = false) :> ValidationSplit
        )

    let choice = result.Selections[0]
    let training = [ documents[1]; documents[2]; documents[4]; documents[5] ]
    let prices = [| targets[1]; targets[2]; targets[4]; targets[5] |]
    let plan = candidates[choice.BestIndex]
    let direct = plan.Fit(training, ReadOnlySpan prices, FitOptions(Seed = choice.Seed))
    Assert.Equal<string>(direct.WordCounter.Words, result.Outer.FoldModels[0].WordCounter.Words)
    Assert.Equal<double>(
        direct.Predict [ documents[0]; documents[3] ],
        [ result.Outer.Predictions[0]; result.Outer.Predictions[3] ]
    )

[<Fact>]
let ``a single delegate can choose and test plans on a list of documents`` () =
    let metric = RegressionMetric(fun y p -> Metrics.MeanAbsoluteError(y, p))
    let choice = Validation.SelectBest(candidates, documents, targets, holdout, metric, BestScore.Smallest)
    let nested =
        Validation.EvaluateSelection(
            candidates,
            documents,
            targets,
            holdout,
            (fun _ -> Splits.KFold(4, shuffle = false) :> ValidationSplit),
            metric,
            BestScore.Smallest
        )

    Assert.Equal(4, nested.Selections[0].Scores.Count)
    Assert.Equal(2, (choice.Model.Predict [ "red"; "green" ]).Length)

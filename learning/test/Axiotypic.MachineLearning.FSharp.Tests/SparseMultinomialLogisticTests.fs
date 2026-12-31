// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.SparseMultinomialLogisticTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Axiotypic.Numerics.LinearAlgebra
open Xunit

let private topics = ClassLabels("billing", "delivery", "returns")
let private observed = [| "billing"; "delivery"; "returns"; "billing"; "delivery"; "returns" |]

// Six messages and four words. No message has word 3.
let private counts =
    Tensor.Create(
        [| 2.; 0.; 0.; 0.; 1.; 2.; 0.; 0.; 0.; 0.; 1.; 0.; 1.; 0.; 1.; 0.; 0.; 1.; 0.; 0.; 0.; 0.; 2.; 0. |],
        ReadOnlySpan<nativeint>([| 6n; 4n |])
    )

let private words =
    let view = counts.AsReadOnlyTensorSpan()
    SparseMatrix.FromDense &view

let private entries (matrix: Tensor<float>) = matrix |> Seq.toList

[<Fact>]
let ``sparse and dense features give the same probabilities`` () =
    let plan = Classifiers.MultinomialLogistic(topics, penalty = 0.5)
    let model = plan.Fit(words, observed)
    let probabilities = model.PredictProbabilities words
    let expected = plan.Fit(counts, observed).PredictProbabilities counts
    List.iter2 (fun (e: float) p -> Assert.Equal(e, p, 1e-7)) (entries expected) (entries probabilities)
    Assert.Equal<string>(observed, model.PredictLabels words)

    for k in 0..2 do
        Assert.Equal(0., model.Slopes[ReadOnlySpan<nativeint>([| nativeint k; 3n |])])

[<Fact>]
let ``one function can fit any sparse classifier`` () =
    let loss (plan: ISparseMulticlassClassifier<_>) =
        let model = plan.Fit(words, observed)
        Metrics.MulticlassLogLoss(observed, model.PredictProbabilities words, model.Classes)

    let losses = [ 10.; 1.; 0.1 ] |> List.map (fun penalty -> loss (Classifiers.MultinomialLogistic(topics, penalty)))
    Assert.Equal<float list>(List.sortDescending losses, losses)
    Assert.InRange(losses[0], 0.5, log 3.)

[<Fact>]
let ``a function that validates a plan for both kinds of features infers a tensor`` () =
    let plan = Classifiers.MultinomialLogistic(topics, penalty = 0.5, tolerance = 1e-11)
    let split = Splits.KFold(2, shuffle = false)
    let scores = ValidationScores ValidationScore.LogLoss
    // Neither features nor targets has a type here. The package consumer tests check the same call with F# 11.
    let validate features targets = Validation.CrossValidate(scores, plan, features, targets, split)
    let sparse = Validation.CrossValidate(scores, plan, words, observed, split)
    Assert.Equal(sparse.PooledScore, (validate counts observed).PooledScore, 1e-7)

[<Fact>]
let ``sparse validation can weight the scores but not the fits`` () =
    let scores = ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy)
    let weights = [| 1.; 1.; 1.; 3.; 1.; 1. |]
    let plan = Classifiers.MultinomialLogistic(topics, penalty = 0.5)
    let check scores = Validation.CrossValidate(scores, plan, words, observed, Splits.KFold(2, shuffle = false))
    let report = check scores

    let predicted: (string | null) array = [| "billing"; "delivery"; "returns"; "returns"; "delivery"; "returns" |]
    Assert.Equal<string | null>(predicted, report.PredictedLabels)
    Assert.Equal(5. / 6., report.Metrics[1].PooledScore.Value)
    Assert.Equal(0.574, report.PooledScore, 0.0005)

    // The one wrong row has three times the weight of the others.
    let weighted = check (scores.WithWeights(weights, WeightUse.ScoreOnly))
    Assert.Equal(5. / 8., weighted.Metrics[1].PooledScore.Value)

    for weightUse in [ WeightUse.FitAndScore; WeightUse.FitOnly ] do
        Assert.Throws<NotSupportedException>(fun () -> check (scores.WithWeights(weights, weightUse)) |> ignore)
        |> ignore

[<Fact>]
let ``invalid sparse data and cancellation give no model`` () =
    let plan = Classifiers.MultinomialLogistic(topics, 1.)
    let missing = Array.map (fun topic -> if topic = "returns" then "billing" else topic) observed
    let error = Assert.Throws<ArgumentException>("targets", fun () -> plan.Fit(words, missing) |> ignore)
    Assert.Contains("'returns'", error.Message)
    let canceled = CancellationToken true

    Assert.Throws<OperationCanceledException>(fun () ->
        plan.Fit(words, observed, cancellationToken = canceled) |> ignore)
    |> ignore

    let model = plan.Fit(words, observed)
    let narrow = SparseMatrix.FromCoordinates(1, 2, ReadOnlySpan [| 0 |], ReadOnlySpan [| 1 |], ReadOnlySpan [| 1. |])
    Assert.Throws<ArgumentException>("features", fun () -> model.PredictLabels narrow |> ignore) |> ignore

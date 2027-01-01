// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.TextMulticlassTests

open System
open System.Threading
open Axiotypic.MachineLearning
open Xunit

let private topics = ClassLabels("billing", "delivery", "returns")
let private messages =
    [ "invoice invoice"; "invoice parcel parcel"; "refund"; "invoice refund"; "parcel"; "refund refund" ]
let private labels = [| "billing"; "delivery"; "returns"; "billing"; "delivery"; "returns" |]
let private split = Splits.KFold(2, shuffle = false)
let private scores = ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy, KeepModels = true)
let private start = TextPipeline.Start(Transforms.CountWords())
let private plan (penalty: float) = start.Then(Classifiers.MultinomialLogistic(topics, penalty))

[<Fact>]
let ``the guide's messages give the scores of their word counts`` () =
    let report = Validation.CrossValidate(scores, plan 0.5, messages, labels, split)
    Assert.Equal(0.574, report.PooledScore, 3)
    Assert.Equal(5. / 6., report.Metrics[1].PooledScore.Value, 15)
    Assert.Equal<string seq>([ "invoice"; "parcel"; "refund" ], report.FoldModels[0].WordCounter.Words)
    Assert.Equal("returns", report.PredictedLabels[3])

[<Fact>]
let ``a list of penalties gives the winner refitted on every message`` () =
    let penalties = [ 5.; 0.5 ]
    let selection = Validation.SelectBest(scores, [ for penalty in penalties -> plan penalty ], messages, labels, split)
    Assert.Equal(1, selection.BestIndex)
    Assert.Equal(0.574, selection.Best.PooledScore, 3)
    let direct = (plan 0.5).Fit(messages, labels)
    let later = [ "Where is my parcel?"; "unseen"; "" ]
    let probabilities (model: FittedTextMulticlassClassificationPipeline<_>) =
        let values = Array.zeroCreate<float> 9
        model.PredictProbabilitiesInto(later, Span values)
        values
    Assert.Equal<float>(probabilities direct, probabilities selection.Model)
    Assert.Equal<string>(direct.PredictLabels later, selection.Model.PredictLabels later)
    Assert.Equal("delivery", (selection.Model.PredictLabels later)[0])
    let search =
        Validation.SelectBest(
            scores,
            SearchSpace.Grid penalties,
            (fun penalty -> plan penalty),
            messages,
            labels,
            split
        )
    Assert.Equal(1, search.Result.BestIndex)
    Assert.Equal(selection.Best.PooledScore, search.Result.Best.PooledScore)

[<Fact>]
let ``scaled counts and weighted words keep their fitted steps`` () =
    let classifier = Classifiers.MultinomialLogistic(topics, 0.5)
    let scaled = start.Then(Transforms.ScaleSparse()).Then(classifier).Fit(messages, labels)
    let weighted = start.Then(Transforms.WeightWords()).Then(classifier).Fit(messages, labels)
    Assert.NotNull scaled.Scaler
    Assert.Null scaled.Weighter
    Assert.NotNull weighted.Weighter
    Assert.Same(topics, weighted.Classes)

[<Fact>]
let ``a function can pass on a classifier with its interface type`` () =
    let build (classifier: ISparseMulticlassClassifier<_>) = start.Then classifier
    let validate plan = Validation.CrossValidate(scores, plan, messages, labels, split)
    let report = validate (build (Classifiers.MultinomialLogistic(topics, 0.5)))
    Assert.Equal(0.574, report.PooledScore, 3)

[<Fact>]
let ``a function that leaves out the types of the plan and the targets still infers a regression`` () =
    // Each function compiled before a text plan could have several classes.
    let measures = ValidationScores ValidationScore.RootMeanSquaredError
    let validate plan targets = Validation.CrossValidate(measures, plan, messages, targets, split)
    let compare plans targets = Validation.SelectBest(measures, plans, messages, targets, split)
    let search build targets =
        Validation.SelectBest(
            measures,
            SearchSpace.Grid [ 1.; 2. ],
            (fun (penalty: float) -> build penalty),
            messages,
            targets,
            split
        )
    let ridge penalty = start.Then(Regressors.SparseRidge penalty)
    let targets = [| 1.; 2.; 3.; 1.; 2.; 3. |]
    let options = FitOptions()
    let direct = Validation.CrossValidate(measures, ridge 1., messages, targets, split, options)
    Assert.Equal<float>(direct.Predictions, (validate (ridge 1.) targets).Predictions)
    Assert.Equal(direct.PooledScore, (compare [ ridge 1. ] targets).Scores[0].PooledScore)
    Assert.Equal(direct.PooledScore, (search ridge targets).Result.Scores[0].PooledScore)

[<Fact>]
let ``invalid labels and cancellation stop the call`` () =
    let unknown = Array.append labels[..4] [| "other" |]
    Assert.Throws<ArgumentException>("targets", fun () -> (plan 0.5).Fit(messages, unknown) |> ignore) |> ignore
    Assert.Throws<ArgumentException>(
        "targets",
        fun () -> Validation.CrossValidate(scores, plan 0.5, messages, unknown, split) |> ignore
    )
    |> ignore
    let canceled = CancellationToken true
    Assert.ThrowsAny<OperationCanceledException>(fun () ->
        Validation.SelectBest(scores, [ plan 0.5 ], messages, labels, split, cancellationToken = canceled) |> ignore)
    |> ignore

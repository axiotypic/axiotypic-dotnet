// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.MulticlassTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Xunit

let private matrix (rows: int) (columns: int) (values: double[]) =
    Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint rows; nativeint columns |]))

let private column (values: double[]) = matrix values.Length 1 values

let private classes = ClassLabels [ "A"; "B"; "C" ]

[<Fact>]
let ``the baseline and its scores agree with the values worked out by hand`` () =
    let x = column [| 1.; 2.; 3.; 4. |]
    let y = [| "A"; "A"; "B"; "C" |]
    let model = Classifiers.ClassShares(classes).Fit(x, y)
    Assert.Equal<float>([| 0.5; 0.25; 0.25 |], model.Shares.ToArray())
    let probabilities = model.PredictProbabilities x
    Assert.Equal<float seq>(Seq.replicate 4 [ 0.5; 0.25; 0.25 ] |> Seq.concat, probabilities)
    Assert.Equal<string>([| "A"; "A"; "A"; "A" |], model.PredictLabels x)

    // The losses are ln 2, ln 2, ln 4 and ln 4.
    Assert.Equal(1.5 * log 2., MulticlassMetrics.LogLoss(y, probabilities, classes), 15)
    let decisions = MulticlassMetrics.DecisionsFromProbabilities(y, probabilities, classes)
    Assert.Equal(0.5, decisions.Accuracy)
    let predictedAsA = [ for actual in classes -> decisions.GetCount(actual, predicted = "A") ]
    Assert.Equal<int list>([ 2; 1; 1 ], predictedAsA)
    let others = [ for actual in classes -> decisions.GetCount(actual, "B") + decisions.GetCount(actual, "C") ]
    Assert.Equal<int list>([ 0; 0; 0 ], others)

    let output = Array.zeroCreate<float> 12
    let view = x.AsReadOnlyTensorSpan()
    model.PredictProbabilitiesInto(&view, output)
    Assert.Equal<float>([| 0.5; 0.25; 0.25 |], output[9..])

[<Fact>]
let ``labels become columns and the first declared class wins a tie`` () =
    let observed = [| "C"; "A" |]
    Assert.Equal<int>([| 2; 0 |], classes.EncodeTargets observed)
    let probabilities = matrix 2 3 [| 0.5; 0.25; 0.25; 0.2; 0.4; 0.4 |]
    Assert.Equal<string>([| "A"; "B" |], classes.PickLabels probabilities)
    Assert.Equal<string list>([ "A"; "B"; "C" ], List.ofSeq classes)
    Assert.True((classes = ClassLabels [ "A"; "B"; "C" ]))
    Assert.True((classes <> ClassLabels [ "B"; "A"; "C" ]))
    Assert.Throws<ArgumentException>(fun () -> ClassLabels [ "A"; "B"; "A" ] |> ignore) |> ignore

[<Fact>]
let ``weights apply to the fit and to the scores`` () =
    let x = column [| 1.; 2.; 3. |]
    let y = [| "A"; "B"; "C" |]
    let weights = [| 1.; 1.; 2. |]
    let fit (plan: IWeightedMulticlassClassifier<_>) = plan.FitWeighted(x, y, weights)
    let model = fit (Classifiers.ClassShares classes)
    Assert.Equal<float>([| 0.25; 0.25; 0.5 |], model.Shares.ToArray())
    let probabilities = model.PredictProbabilities x
    Assert.Equal(1.5 * log 2., MulticlassMetrics.LogLoss(y, probabilities, classes, weights), 15)
    let decisions = MulticlassMetrics.DecisionsFromLabels(y, model.PredictLabels x, classes, weights)
    Assert.Equal(0.5, decisions.Accuracy)
    Assert.Equal(1., decisions.GetWeight("A", "C"))

[<Fact>]
let ``cross validation keeps the declared classes`` () =
    let x = column [| 1.; 2.; 3.; 4.; 5.; 6. |]
    let y = [| "A"; "B"; "C"; "A"; "B"; "C" |]
    let plan = Classifiers.ClassShares classes
    let split = Splits.KFold(2, shuffle = false)
    let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 2)

    for report in
        [
            Validation.CrossValidate(plan, x, y, split)
            Validation.CrossValidate(plan, x, y, split, options)
            Validation.CrossValidate(plan, x, y, split, options, CancellationToken.None)
            Validation.CrossValidate(plan, x, y, split, cancellationToken = CancellationToken.None)
            Validation.CrossValidateWeighted(plan, x, y, Array.create 6 2., split)
            Validation.CrossValidateWeighted(plan, x, y, Array.create 6 2., split, WeightUse.ScoreOnly, options)
        ] do
        Assert.Equal<float>([| 1. / 3.; 1. / 3.; 1. / 3. |], report.GetProbabilities(5).ToArray())
        Assert.Equal(log 3., report.PooledLogLoss, 15)
        Assert.Equal(1. / 3., report.FoldDecisions[1].Accuracy)
        Assert.Equal(2, report.PooledDecisions.GetCount(actual = "C", predicted = "A"))

        // The probabilities of a report can be scored again.
        Assert.Equal(report.PooledLogLoss, MulticlassMetrics.LogLoss(y, report.Probabilities, classes))

[<Fact>]
let ``a fold that trains without a class is named before a fit`` () =
    let x = column [| 1.; 2.; 3.; 4.; 5.; 6. |]
    let y = [| "A"; "B"; "A"; "B"; "C"; "C" |]
    let split = Splits.KFold(3, shuffle = false)

    let error =
        Assert.Throws<ArgumentException>(fun () ->
            Validation.CrossValidate(Classifiers.ClassShares classes, x, y, split) |> ignore)

    Assert.Contains("fold 2 have no examples of class 'C'", error.Message)

    let canceled = CancellationToken true
    Assert.Throws<OperationCanceledException>(fun () ->
        Validation.CrossValidate(Classifiers.ClassShares classes, x, y, split, cancellationToken = canceled) |> ignore)
    |> ignore

// The parameters of these functions have no type of their own, so F# has to find the overload from the plan.
let private validate (plan: IMulticlassClassifier<_>) features targets split =
    Validation.CrossValidate(plan, features, targets, split)

[<Fact>]
let ``a function that knows the kind of classifier can leave the rest without a type`` () =
    let y = [| "A"; "B"; "C"; "A"; "B"; "C" |]
    let report =
        validate (Classifiers.ClassShares classes) (column (Array.zeroCreate 6)) y (Splits.StratifiedKFold(2, y))
    Assert.Equal(log 3., report.PooledLogLoss, 15)

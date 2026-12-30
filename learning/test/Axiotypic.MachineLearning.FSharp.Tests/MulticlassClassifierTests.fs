// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.MulticlassClassifierTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Xunit

let private column (data: double[]) = Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let private labels = [| "A"; "A"; "B"; "C" |]
let private x = column [| 5.; 6.; 7.; 8. |]

[<Fact>]
let ``the class shares follow the declared order`` () =
    for order in [ [| "A"; "B"; "C" |]; [| "C"; "A"; "B" |]; [| "B"; "C"; "A" |] ] do
        let classes = ClassLabels order
        let model = Classifiers.ClassShares(classes).Fit(x, labels)
        let expected = order |> Array.map (fun label -> if label = "A" then 0.5 else 0.25)
        Assert.Equal<float>(expected, model.Shares)

        let probabilities = model.PredictProbabilities x
        Assert.Equal<float>(Array.concat (Seq.replicate 4 expected), probabilities)
        Assert.Equal<string>(Array.create 4 "A", model.PredictLabels x)
        Assert.Equal(1.5 * log 2., Metrics.MulticlassLogLoss(labels, probabilities, classes), 1e-15)

        let table = Metrics.MulticlassDecisionsFromProbabilities(labels, probabilities, classes)
        Assert.Equal(0.5, table.Accuracy)
        Assert.Equal<int list>([ 2; 1; 1 ], [ for actual in [ "A"; "B"; "C" ] -> table.GetCount(actual, "A") ])

[<Fact>]
let ``classes compare by their labels and order`` () =
    let classes = ClassLabels("A", "B", "C")
    Assert.True((classes = ClassLabels [| "A"; "B"; "C" |]))
    Assert.False((classes = ClassLabels("A", "C", "B")))
    let observed = [| "C"; "A" |]
    Assert.Equal<int>([| 2; 0 |], classes.EncodeTargets observed)
    Assert.Throws<ArgumentException>("labels", fun () -> ClassLabels("A", "A") |> ignore) |> ignore

    let unknown = [| "D" |]
    Assert.Throws<ArgumentException>("targets", fun () -> classes.EncodeTargets unknown |> ignore) |> ignore

[<Fact>]
let ``weights change the shares and the scores`` () =
    let classes = ClassLabels("A", "B", "C")
    let weights = [| 1.; 2.; 4.; 1. |]

    // Infer the model type from the plan.
    let fit (plan: IWeightedMulticlassClassifier<_>) = plan.FitWeighted(x, labels, weights)
    let model = fit (Classifiers.ClassShares classes)
    Assert.Equal<float seq>([ 0.375; 0.5; 0.125 ], model.Shares)
    let probabilities = model.PredictProbabilities x
    let table = Metrics.MulticlassDecisionsFromProbabilities(labels, probabilities, classes, weights)
    Assert.Equal(0.5, table.Accuracy)
    Assert.Equal(3., table.GetWeight(actual = "A", predicted = "B"))

    let loss = Metrics.MulticlassLogLoss(labels, probabilities, classes, weights)
    Assert.Equal((3. * log (8. / 3.) + 4. * log 2. + log 8.) / 8., loss, 1e-15)
    let predicted = Metrics.MulticlassDecisionsFromLabels(labels, model.PredictLabels x, classes, weights)
    Assert.Equal(8., predicted.TotalWeight)

[<Fact>]
let ``integer features and spans give the same probabilities`` () =
    let ages = Tensor.Create([| 5; 6; 7; 8 |], ReadOnlySpan<nativeint>([| 4n; 1n |]))
    let plan = Classifiers.ClassShares(ClassLabels("A", "B", "C"))
    let model = plan.FitNumeric(ages, labels)
    Assert.Equal<float>(model.PredictProbabilities x, model.PredictProbabilities ages)
    Assert.Equal<string>(model.PredictLabels x, model.PredictLabels ages)
    let view = ages.AsReadOnlyTensorSpan()
    let output = Array.zeroCreate<float> 12
    model.PredictProbabilitiesInto(&view, output)
    Assert.Equal<float>(model.PredictProbabilities x, output)

// The type of the targets tells this overload from those for numbers.
let private validate (plan: IMulticlassClassifier<_>) features (targets: string[]) split =
    Validation.CrossValidate(ValidationScores(ValidationScore.LogLoss), plan, features, targets, split)

[<Fact>]
let ``cross validation keeps the column of a class that a test fold lacks`` () =
    let y = [| "A"; "B"; "A"; "B"; "C"; "C" |]
    let plan = Classifiers.ClassShares(ClassLabels("A", "B", "C"))
    let features = column [| 1.; 2.; 3.; 4.; 5.; 6. |]
    let split = Splits.FromAssignments [| 0; 0; 1; 1; -1; -1 |]
    let report = validate plan features y split
    let probabilities = report.Probabilities
    Assert.Equal(6n, probabilities.Lengths[0])
    Assert.Equal(3n, probabilities.Lengths[1])
    Assert.Equal(0.5, probabilities[ReadOnlySpan<nativeint>([| 0n; 2n |])])
    Assert.Equal(log 4., report.PooledScore, 1e-15)
    let table = report.CountDecisions()
    Assert.Equal<int list>([ 2; 2; 0 ], [ for actual in table.Classes.Labels -> table.GetCount(actual, "C") ])

    let scores = ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy)
    let options = FitOptions(Seed = 42UL)
    let accuracy = Validation.CrossValidate(scores, plan, features, y, split, options, CancellationToken.None)
    Assert.Equal(0., accuracy.Metrics[1].PooledScore.Value)

[<Fact>]
let ``a fold that trains without a class is an error`` () =
    let plan = Classifiers.ClassShares(ClassLabels("A", "B", "C"))
    let features = column [| 1.; 2.; 3.; 4.; 5.; 6. |]
    let y = [| "A"; "B"; "B"; "A"; "C"; "C" |]

    let error =
        Assert.Throws<ArgumentException>(
            "split",
            fun () -> validate plan features y (Splits.KFold(3, shuffle = false)) |> ignore
        )

    Assert.StartsWith("The training rows of fold 2 have no example of class 'C'.", error.Message)

    let canceled = CancellationToken true
    let scores = ValidationScores ValidationScore.LogLoss

    Assert.Throws<OperationCanceledException>(fun () ->
        Validation.CrossValidate(scores, plan, features, y, Splits.StratifiedKFold(2, y), cancellationToken = canceled)
        |> ignore)
    |> ignore

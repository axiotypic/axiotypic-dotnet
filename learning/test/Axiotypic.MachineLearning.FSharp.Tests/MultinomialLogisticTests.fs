// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.MultinomialLogisticTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Xunit

let private matrix rows columns (data: float[]) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint rows; nativeint columns |]))

let private classes = ClassLabels("A", "B", "C")
let private labels = [| "A"; "B"; "C" |]

// Row k has a 1 in column k and belongs to class k.
let private x = matrix 3 3 [| 1.; 0.; 0.; 0.; 1.; 0.; 0.; 0.; 1. |]

[<Fact>]
let ``the fit matches an example solved by hand`` () =
    // The slope is a for the class of a column and -a/2 for the other two. With a = (2/3) ln 2, the scores of a row differ
    // by ln 2, so the probabilities are 1/2, 1/4 and 1/4. The penalty times a balances a gradient of 1/2.
    let a = 2. * log 2. / 3.
    let plan = Classifiers.MultinomialLogistic(classes, penalty = 0.5 / a)
    let model = plan.Fit(x, labels)
    let slopes = model.Slopes

    for k in 0..2 do
        Assert.Equal(0., model.Intercepts[k], 1e-7)

        for j in 0..2 do
            let expected = if k = j then a else -a / 2.
            Assert.Equal(expected, slopes[ReadOnlySpan<nativeint>([| nativeint k; nativeint j |])], 1e-7)

    let probabilities = model.PredictProbabilities x
    let expected = [ 0.5; 0.25; 0.25; 0.25; 0.5; 0.25; 0.25; 0.25; 0.5 ]
    Seq.iter2 (fun (e: float) p -> Assert.Equal(e, p, 1e-7)) expected probabilities
    Assert.Equal<string>(labels, model.PredictLabels x)
    Assert.Equal(log 2., Metrics.MulticlassLogLoss(labels, probabilities, classes), 1e-7)
    Assert.True(model.ErrorBound <= plan.Tolerance)

[<Fact>]
let ``cross validation beats the baseline on the example in the guide`` () =
    let levels = ClassLabels("below", "expected", "above")
    let hours = matrix 9 1 [| 1.; 2.; 3.; 4.; 5.; 6.; 7.; 8.; 9. |]

    let grades = [| "below"; "below"; "expected"; "below"; "expected"; "expected"; "above"; "expected"; "above" |]

    let plan = Classifiers.MultinomialLogistic(levels, penalty = 1.)
    let model = plan.Fit(hours, grades)
    let readers = matrix 2 1 [| 2.; 8. |]
    let expected = [ 0.774; 0.222; 0.005; 0.012; 0.448; 0.540 ]
    Seq.iter2 (fun (e: float) p -> Assert.Equal(e, p, 1e-3)) expected (model.PredictProbabilities readers)
    Assert.Equal<string>([| "below"; "above" |], model.PredictLabels readers)

    // The plans have different model types, so a flexible type lets one function take both.
    let score (plan: IMulticlassClassifier<_>) =
        let split = Splits.KFold(9)
        Validation.CrossValidate(ValidationScores ValidationScore.LogLoss, plan, hours, grades, split).PooledScore

    Assert.InRange(score plan, 1., 1.1)
    Assert.InRange(score (Classifiers.ClassShares levels), 1.3, 1.4)

[<Fact>]
let ``standardized features give the same probabilities in any unit`` () =
    let y = [| "A"; "B"; "C"; "A"; "B"; "C" |]
    let data = [| 1.; 4.; 2.; 1.; 5.; 2.; 0.; 3.; 3.; 1.; 6.; 5. |]
    let other = data |> Array.mapi (fun i value -> if i % 2 = 0 then 1000. * value else value)

    let predict values =
        let features = matrix 6 2 values
        let scaled = Transforms.Standardize().Fit(features).Transform features
        Classifiers.MultinomialLogistic(classes, 0.5).Fit(scaled, y).PredictProbabilities scaled

    Seq.iter2 (fun (e: float) p -> Assert.Equal(e, p, 1e-7)) (predict data) (predict other)

[<Fact>]
let ``invalid settings and data are errors`` () =
    for penalty in [ 0.; -1.; nan; infinity ] do
        Assert.Throws<ArgumentOutOfRangeException>(
            "penalty",
            fun () -> Classifiers.MultinomialLogistic(classes, penalty) |> ignore
        )
        |> ignore

    let plan = Classifiers.MultinomialLogistic(classes, 1.)
    let missing = [| "A"; "B"; "B" |]
    let error = Assert.Throws<ArgumentException>("targets", fun () -> plan.Fit(x, missing) |> ignore)
    Assert.Contains("'C'", error.Message)
    let unknown = matrix 3 1 [| 1.; nan; 2. |]
    Assert.ThrowsAny<ArgumentException>(fun () -> plan.Fit(unknown, labels) |> ignore) |> ignore

[<Fact>]
let ``a fit that misses its tolerance or is canceled gives no model`` () =
    let y = [| "A"; "B"; "C"; "A"; "B"; "C" |]
    let features = matrix 6 2 [| 1.; 4.; 2.; 1.; 5.; 2.; 0.; 3.; 3.; 1.; 6.; 5. |]
    let brief = Classifiers.MultinomialLogistic(classes, 0.01, maxIterations = 1)
    let error = Assert.Throws<InvalidOperationException>(fun () -> brief.Fit(features, y) |> ignore)
    Assert.StartsWith("The multinomial logistic fit did not reach its tolerance of 1E-08.", error.Message)

    let canceled = CancellationToken true
    let plan = Classifiers.MultinomialLogistic(classes, 1.)

    Assert.Throws<OperationCanceledException>(fun () -> plan.Fit(features, y, cancellationToken = canceled) |> ignore)
    |> ignore

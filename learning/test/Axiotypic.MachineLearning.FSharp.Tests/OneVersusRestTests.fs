// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.OneVersusRestTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Trees
open Xunit

let private column (data: double[]) = Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

// The guides give three decimals.
let private close (expected: double[]) (actual: double seq) =
    let actual = Array.ofSeq actual
    Assert.Equal(expected.Length, actual.Length)

    for a, b in Array.zip expected actual do
        Assert.Equal(a, b, 5e-4)

let private levels = ClassLabels("below", "expected", "above")
let private hours = column [| 1. .. 9. |]

let private grades = [| "below"; "below"; "expected"; "below"; "expected"; "expected"; "above"; "expected"; "above" |]

[<Fact>]
let ``the example in the package guide`` () =
    let separate = Classifiers.OneVersusRest(levels, Classifiers.Logistic(penalty = 1.0)).Fit(hours, grades)
    let two = column [| 2.; 9. |]
    let combined = separate.PredictProbabilities two
    close [| 0.680; 0.310; 0.010; 0.006; 0.441; 0.553 |] combined
    Assert.Equal<string>([| "below"; "above" |], separate.PredictLabels two)
    close [| 0.011; 0.716 |] (separate.Models[2].PredictProbabilities two)

    // Divide the probabilities of three models that are fitted alone.
    let alone =
        [
            for level in levels.Labels ->
                let targets = grades |> Array.map (fun grade -> if grade = level then 1. else 0.)
                Classifiers.Logistic(penalty = 1.0).Fit(hours, targets).PredictProbabilities two
        ]

    for row in 0..1 do
        let values = [ for model in alone -> model[row] ]

        for k in 0..2 do
            let actual = combined[ReadOnlySpan<nativeint>([| nativeint row; nativeint k |])]
            Assert.Equal(values[k] / List.sum values, actual, 1e-15)

[<Fact>]
let ``boosted trees predict several classes`` () =
    // The example in the guide of the package for trees. OneVersusRestTreesTests.cs has the same numbers.
    let names = [| "low"; "middle"; "high" |]
    let bands = ClassLabels names
    let position = column [| 1. .. 60. |]
    let observed = [| for i in 1..60 -> names[((i - 1) / 20 + (if i % 6 = 0 then 1 else 0)) % 3] |]
    let threeLeaves = TreeRegressors.RegressionTree(maxLeaves = 3, minRowsPerLeaf = 5)
    let plan = Classifiers.OneVersusRest(bands, TreeClassifiers.BoostedTrees(trees = 20, tree = threeLeaves))
    Assert.True(plan.AcceptsMissingFeatures && plan.AcceptsWeights)
    let model = plan.Fit(position, observed)
    let places = column [| 10.; 30. |]
    close [| 0.775; 0.181; 0.044; 0.065; 0.748; 0.187 |] (model.PredictProbabilities places)
    Assert.Equal<string>([| "low"; "middle" |], model.PredictLabels places)

    let measures = ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy)
    let folds = Splits.StratifiedKFold(5, observed)
    let options = FitOptions(Seed = 1UL)
    let check = Validation.CrossValidate(measures, plan, position, observed, folds, options)
    close [| 0.635; 0.8 |] [ check.PooledScore; check.Metrics[1].PooledScore.Value ]

    let logistic = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.MultinomialLogistic(bands, penalty = 1.))

    let other = Validation.CrossValidate(measures, logistic, position, observed, folds, options)
    close [| 0.844; 0.75 |] [ other.PooledScore; other.Metrics[1].PooledScore.Value ]
    let shares = Validation.CrossValidate(measures, Classifiers.ClassShares bands, position, observed, folds, options)
    close [| 1.100; 0.35 |] [ shares.PooledScore; shares.Metrics[1].PooledScore.Value ]

[<Fact>]
let ``weights, a pipeline and a comparison work without types`` () =
    // F# infers the types of the features, the model and the plans.
    let fit classes classifier x y = Classifiers.OneVersusRest(classes, classifier).Fit(x, y)
    Assert.Equal(3, (fit levels (Classifiers.Logistic(penalty = 1.)) hours grades).Models.Count)

    let weights = [| 1.; 2.; 1.; 1.; 3.; 1.; 1.; 1.; 2. |]
    let weighted = Classifiers.OneVersusRest(levels, Classifiers.PositiveShare()).FitWeighted(hours, grades, weights)
    close [| 4. / 13.; 6. / 13.; 3. / 13. |] (weighted.PredictProbabilities(column [| 0. |]))

    let plans: IMulticlassClassifier<_> list =
        [
            for penalty in [ 100.; 1. ] ->
                let classifier = Classifiers.OneVersusRest(levels, Classifiers.Logistic penalty)
                Pipeline.Start(Transforms.Standardize()).Then classifier
        ]

    let scores = ValidationScores ValidationScore.LogLoss
    let choice = Validation.SelectBest(scores, plans, hours, grades, Splits.KFold 9, FitOptions(Seed = 3UL))
    Assert.Equal(1, choice.BestIndex)

[<Fact>]
let ``invalid plans and data are errors`` () =
    let strict = Classifiers.Logistic(penalty = 1., labelRule = LabelRule(threshold = 0.7))

    Assert.Throws<ArgumentException>("classifier", fun () -> Classifiers.OneVersusRest(levels, strict) |> ignore)
    |> ignore

    let plan = Classifiers.OneVersusRest(levels, Classifiers.Logistic(penalty = 1.))
    let missing = grades |> Array.map (fun grade -> if grade = "above" then "expected" else grade)
    let error = Assert.Throws<ArgumentException>("targets", fun () -> plan.Fit(hours, missing) |> ignore)
    Assert.Contains("class 'above'", error.Message)

    use source = new CancellationTokenSource()
    source.Cancel()

    Assert.ThrowsAny<OperationCanceledException>(fun () ->
        plan.Fit(hours, grades, cancellationToken = source.Token) |> ignore)
    |> ignore

[<Fact>]
let ``a failed fit names its class`` () =
    let plan = Classifiers.OneVersusRest(levels, Classifiers.Logistic(penalty = 0.001, maxIterations = 1))
    let error = Assert.Throws<InvalidOperationException>(fun () -> plan.Fit(hours, grades) |> ignore)
    Assert.StartsWith("The fit for class 'below' failed: The logistic fit did not reach its tolerance", error.Message)
    Assert.IsType<InvalidOperationException> error.InnerException |> ignore

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.MulticlassSelectionTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Xunit

let private column (data: float[]) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let private levels = ClassLabels("below", "expected", "above")
let private hours = [| 1.; 2.; 3.; 4.; 5.; 6.; 7.; 8.; 9. |]

let private grades =
    [| "below"; "below"; "expected"; "below"; "expected"; "expected"; "above"; "expected"; "above" |]

let private pipeline classes penalty =
    Pipeline.Start(Transforms.Standardize()).Then(Classifiers.MultinomialLogistic(classes, penalty))

// As for a regressor, F# needs a cast to give two plans one model type.
let private asPlan<'Model when 'Model: not struct and 'Model :> IMulticlassClassificationModel>
    (plan: IMulticlassClassifier<'Model>)
    =
    plan :?> IMulticlassClassifier<IMulticlassClassificationModel>

let private logLoss = ValidationScores ValidationScore.LogLoss

[<Fact>]
let ``the best penalty is the one a loop finds`` () =
    let penalties = [ 10.; 1. ]
    let plans: IMulticlassClassifier<_> list = [ for penalty in penalties -> pipeline levels penalty ]
    let split = Splits.KFold(9, shuffle = false)
    let selection = Validation.SelectBest(logLoss, plans, column hours, grades, split)

    // Leave one child out at a time. The scales come from the other eight.
    let loss penalty =
        List.average
            [
                for row in 0..8 ->
                    let others = column (Array.removeAt row hours)
                    let scaler = Transforms.Standardize().Fit others
                    let plan = Classifiers.MultinomialLogistic(levels, penalty)
                    let model = plan.Fit(scaler.Transform others, Array.removeAt row grades)
                    let probabilities = model.PredictProbabilities(scaler.Transform(column [| hours[row] |]))
                    -log (Seq.item (levels.IndexOf grades[row]) probabilities)
            ]

    let expected = List.map loss penalties
    Seq.iter2 (fun (e: float) (plan: PlanScores) -> Assert.Equal(e, plan.PooledScore, 1e-14)) expected selection.Scores
    Assert.Equal(expected |> List.indexed |> List.minBy snd |> fst, selection.BestIndex)

    let refit = (pipeline levels penalties[selection.BestIndex]).Fit(column hours, grades)
    Assert.Equal<float>(refit.PredictProbabilities(column hours), selection.Model.PredictProbabilities(column hours))
    Assert.Equal<string>(refit.PredictLabels(column [| 2.; 8. |]), selection.Model.PredictLabels(column [| 2.; 8. |]))
    Assert.Equal(levels, selection.Best.Classes)

[<Fact>]
let ``a grid gives the same choice as its list of plans`` () =
    let penalties = [ 10.; 1.; 0.1 ]
    let plans: IMulticlassClassifier<_> list = [ for penalty in penalties -> pipeline levels penalty ]
    let split = Splits.StratifiedKFold(2, grades)
    let options = FitOptions(Seed = 42UL)
    let list = Validation.SelectBest(logLoss, plans, column hours, grades, split, options)

    let makePlan penalty = pipeline levels penalty :> IMulticlassClassifier<_>
    let grid = SearchSpace.Grid penalties
    let search = Validation.SelectBest(logLoss, grid, makePlan, column hours, grades, split, options)
    Assert.Equal(list.BestIndex, search.Result.BestIndex)
    Assert.Equal<float list>(penalties, List.ofSeq search.Settings)

    let scores (selection: MulticlassPlanSelection<_>) = [ for plan in selection.Scores -> plan.PooledScore ]
    Assert.Equal<float list>(scores list, scores search.Result)

[<Fact>]
let ``a baseline and a pipeline can be compared`` () =
    let plans = [ asPlan (Classifiers.ClassShares levels); asPlan (pipeline levels 1.) ]
    let selection = Validation.SelectBest(logLoss, plans, column hours, grades, Splits.KFold(9, shuffle = false))
    Assert.Equal(1, selection.BestIndex)
    Assert.Contains("1 (best)", selection.ToString())

[<Fact>]
let ``other classes, a lost class and a canceled search are errors`` () =
    let plan = pipeline levels 1.
    let reordered = pipeline (ClassLabels("above", "expected", "below")) 1.
    let split = Splits.KFold(3, shuffle = false)

    let select (plans: IMulticlassClassifier<_> list) token =
        Validation.SelectBest(logLoss, plans, column hours, grades, split, FitOptions(), token) |> ignore

    let error =
        Assert.Throws<ArgumentException>("plans", (fun () -> select [ plan; reordered ] CancellationToken.None))

    Assert.StartsWith("The plan at index 1 has other classes", error.Message)

    // The last fold holds out both rows of "above".
    let error = Assert.Throws<ArgumentException>("split", (fun () -> select [ plan ] CancellationToken.None))
    Assert.StartsWith("The training rows of fold 2 have no example of class 'above'.", error.Message)

    Assert.Throws<OperationCanceledException>(fun () -> select [ plan ] (CancellationToken true)) |> ignore

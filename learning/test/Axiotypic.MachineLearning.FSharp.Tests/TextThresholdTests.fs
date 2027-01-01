// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.TextThresholdTests

open System
open System.IO
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Axiotypic.Numerics.LinearAlgebra
open Xunit

// Each customer wrote three messages. The label 1 marks a message that needs an answer today.
let private customers = [| for row in 0..17 -> row % 6 |]

let private messages =
    [
        "parcel refund thanks"
        "thanks thanks thanks"
        "parcel refund thanks"
        "thanks thanks parcel"
        "broken parcel"
        "parcel thanks"
        "broken late"
        "parcel"
        "late parcel refund"
        "parcel"
        "late"
        "parcel thanks"
        "thanks"
        "thanks thanks parcel"
        "thanks"
        "broken refund broken"
        "refund"
        "thanks thanks late"
    ]

let private labels = [| 0.; 0.; 0.; 0.; 0.; 0.; 1.; 1.; 1.; 0.; 1.; 0.; 0.; 0.; 1.; 1.; 1.; 0. |]

let private search = ThresholdSearch(ValidationScore.TotalCost(LabelRule(), 1., 4.))
let private start = TextPipeline.Start(Transforms.CountWords(minDocuments = 2))
let private plans = [ for penalty in [ 3.; 0.03; 0.3 ] -> start.Then(Classifiers.Logistic penalty) ]
let private outer = Splits.GroupKFold(3, customers, shuffle = false)

let private inner (rows: int seq) =
    Splits.GroupKFold(2, rows |> Seq.map (fun row -> customers[row]) |> Seq.toArray, shuffle = false) :> ValidationSplit

let private decide (rule: LabelRule) probability =
    if probability > rule.Threshold || (rule.TieIsPositive && probability = rule.Threshold) then 1. else 0.

[<Fact>]
let ``each outer fold repeats a search on its own training messages`` () =
    let report = Validation.EvaluateThreshold(plans, messages, labels, outer, inner, search)
    let pick rows source = rows |> Array.map (fun row -> Seq.item row source)
    let customersOf rows = rows |> Array.map (fun row -> customers[row]) |> Set.ofArray
    for fold in 0..2 do
        let choice = report.Selections[fold]
        let test = Seq.toArray choice.TestRows
        let training =
            [|
                for row in 0..17 do
                    if report.Outer.FoldAssignments[row] <> fold then row
            |]
        Assert.Empty(Set.intersect (customersOf training) (customersOf test))
        let targets = pick training labels
        let alone =
            Validation.SelectThreshold(
                plans = plans,
                documents = pick training messages,
                targets = targets,
                split = inner training,
                search = search,
                options = FitOptions(Seed = choice.Seed)
            )
        Assert.Equal(choice.BestIndex, alone.BestIndex)
        Assert.Equal(choice.LabelRule, alone.LabelRule)

        // Fit the chosen plan directly. Its probabilities and the rule give the decisions on the customers left out.
        let fit = plans[choice.BestIndex].Fit(pick training messages, ReadOnlySpan targets)
        let probabilities = pick test messages |> fit.PredictProbabilities
        Assert.Equal<string>(fit.WordCounter.Words, alone.ProbabilityModel.WordCounter.Words)
        Assert.Equal<float>(probabilities, pick test report.Outer.Predictions)
        Assert.Equal<float>(Array.map (decide alone.LabelRule) probabilities, pick test report.Decisions)
        Assert.Equal<float>(pick test report.Decisions, alone.PredictLabels(pick test messages))

    let decisions: float array = Seq.toArray report.Decisions
    let table = Metrics.DecisionsFromLabels(labels, decisions, LabelRule())
    Assert.Equal(float table.FalsePositives + 4. * float table.FalseNegatives, report.Outer.PooledScore)

[<Fact>]
let ``one plan gives the same search as a list of one`` () =
    let plan = start.Then(Transforms.ScaleSparse()).Then(Classifiers.Logistic 0.3)
    let options = FitOptions(Seed = 3UL)
    let one = Validation.SelectThreshold(plan, messages, labels, outer, search, options)
    let listed = Validation.SelectThreshold([ plan ], messages, labels, outer, search, options)
    Assert.Equal(one.LabelRule, listed.LabelRule)
    Assert.Equal<float>(one.Probabilities, listed.Probabilities)
    Assert.Equal<float>(one.PredictLabels messages, listed.PredictLabels messages)
    Assert.Equal<float>(one.PredictLabels [ "unknown" ], one.PredictLabels [ "" ])
    let nested = Validation.EvaluateThreshold(plan, messages, labels, outer, inner, search, options)
    let same = Validation.EvaluateThreshold([ plan ], messages, labels, outer, inner, search, options)
    Assert.Equal<float>(nested.Decisions, same.Decisions)
    use source = new CancellationTokenSource()
    source.Cancel()
    Assert.Throws<OperationCanceledException>(fun () ->
        Validation.SelectThreshold(plan, messages, labels, outer, search, options, source.Token) |> ignore)
    |> ignore

[<Fact>]
let ``a saved selection makes the same decisions`` () =
    let selected = Validation.SelectThreshold(plans, messages, labels, outer, search)
    use file = new MemoryStream()
    selected.Save file
    file.Position <- 0L
    let loaded = TextPipeline.LoadClassifier<LogisticClassificationModel> file
    Assert.Equal(selected.LabelRule, loaded.LabelRule)
    Assert.NotEqual(selected.LabelRule, selected.ProbabilityModel.LabelRule)
    let query = messages @ [ ""; "unknown"; "BROKEN, late" ]
    Assert.Equal<float>(selected.ProbabilityModel.PredictProbabilities query, selected.PredictProbabilities query)
    Assert.Equal<float>(selected.PredictProbabilities query, loaded.PredictProbabilities query)
    Assert.Equal<float>(selected.PredictLabels query, loaded.PredictLabels query)
    Assert.NotEqual<float>(selected.ProbabilityModel.PredictLabels query, loaded.PredictLabels query)

[<Fact>]
let ``existing threshold helpers still infer their plans`` () =
    let split = Splits.KFold(2, shuffle = false)
    let targets = [| 0.; 1.; 0.; 1. |]
    let dense = Tensor.Create(Array.zeroCreate<float> 4, ReadOnlySpan<nativeint>([| 4n; 1n |]))
    let view = dense.AsReadOnlyTensorSpan()
    let sparse = SparseMatrix.FromDense(&view)
    let chooseDense (plans: IBinaryClassifier<_> list) features =
        Validation.SelectThreshold(plans, features, targets, split, search)
    let chooseSparse (plans: ISparseBinaryClassifier<_> list) features =
        Validation.SelectThreshold(plans, features, targets, split, search)
    let chooseNamed plans (features: SparseMatrix<float>) =
        Validation.SelectThreshold(
            plans = plans,
            features = features,
            targets = targets,
            split = split,
            search = search
        )
    let share = Classifiers.PositiveShare()
    Assert.Equal<float>([| 1.; 1.; 1.; 1. |], (chooseDense [ share ] dense).PredictLabels dense)
    Assert.Equal<float>([| 1.; 1.; 1.; 1. |], (chooseSparse [ share ] sparse).PredictLabels sparse)
    Assert.Equal<float>([| 1.; 1.; 1.; 1. |], (chooseNamed [ share ] sparse).PredictLabels sparse)

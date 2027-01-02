// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Uses boosted trees from F#. It also has the F# half of a check that boosted trees saved in one language predict the same
/// in the other. BoostedTreesExchangeTests.cs in the C# test project is the other half and describes the files.
module Axiotypic.MachineLearning.FSharp.Tests.BoostedTreesTests

open System
open System.Diagnostics
open System.IO
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Explainability
open Axiotypic.MachineLearning.Trees
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Numerics.Serialization
open Xunit

[<Literal>]
let private FolderVariable = "AXIOTYPIC_TREES_EXCHANGE"

let private names = [ "squared"; "huber"; "absolute"; "categories" ]
let private classifiers = [ "classifier"; "classifier-categories" ]

let private hasCategories (name: string) = name.EndsWith("categories", StringComparison.Ordinal)

let private matrix columns (values: double[]) =
    Tensor.Create(values, ReadOnlySpan [| nativeint (values.Length / columns); nativeint columns |])

[<Fact>]
let TreeShapUsesTheSameReferenceForBothModels () =
    let x = matrix 1 [| 1.; 2.; 3.; 4. |]
    let y = [| 0.; 0.; 10.; 10. |]
    let tree = TreeRegressors.RegressionTree(maxLeaves = 2)
    let model = TreeRegressors.BoostedTrees(trees = 2, learningRate = 0.5, tree = tree).Fit(x, y)
    let rows = matrix 1 [| 1.; 4. |]
    let result = TreeShap.Exact(model, x, rows)
    Assert.Equal(ShapMethod.Tree, result.Method)
    Assert.Equal(5., result.BaseValue)
    Assert.Equal(6L, result.EvaluationCount)
    Assert.Equal(64L, result.NodeVisits)
    Assert.Equal(-3.75, result.GetValues(0)[0])
    Assert.Equal(3.75, result.GetValues(1)[0])
    let single = TreeShap.Exact(tree.Fit(x, y), x, rows)
    Assert.Equal(5., single.BaseValue)
    Assert.Equal(-5., single.GetValues(0)[0])

[<Fact>]
let ATableTakesOneTypedColumnAtATime () =
    // The example in the package guide.
    let ages = [| 1f; 2f; 3f; 4f; 5f; nanf |]
    let sites = [| 0y; 1y; 0y; 1y; 0y; -1y |]
    let y = [| 0.; 10.; 0.; 10.; 0.; 10. |]
    let builder = BinnedTableBuilder(rowCount = 6)
    builder.AddNumbers(ReadOnlySpan ages)
    builder.AddCategories(ReadOnlySpan sites)
    let table = builder.Build()
    let categories = CategoryColumns([ 1 ], minRows = 1, shrinkage = 0.)
    let tree = TreeRegressors.RegressionTree(maxLeaves = 2, categories = categories)
    let plan = TreeRegressors.BoostedTrees(trees = 1, learningRate = 1., tree = tree)
    let model = plan.FitTable(table, y)
    Assert.Equal<float>([| 0.; 10. |], model.Predict(matrix 2 [| 9.; 0.; 9.; 1. |]))
    let scores = ValidationScores(ValidationScore.RootMeanSquaredError)
    let validation = plan.CrossValidateTable(scores, table, y, Splits.KFold 3)
    Assert.Equal(3, validation.FoldScores.Count)

[<Fact>]
let TreeShapSharesAnEffectBetweenTwoInputsThatOnlyActTogether () =
    // The example in the package guide.
    let x = matrix 2 [| 0.; 0.; 0.; 1.; 1.; 0.; 1.; 1. |]
    let model = TreeRegressors.RegressionTree().Fit(x, [| 0.; 0.; 0.; 1. |])
    let reference = matrix 2 [| 0.; 0. |]
    let rows = matrix 2 [| 1.; 1. |]
    let result = TreeShap.Interactions(model, reference, rows)
    Assert.Equal(0., result.GetValues(0, 0)[0])
    Assert.Equal(0.5, result.GetValues(0, 0)[1])
    Assert.Equal(0.5, result.GetValues(0, 1)[0])
    Assert.Equal(0., result.GetValues(0, 1)[1])
    Assert.Equal(TreeShapPair(0, 1, 1.), result.RankPairs()[0])
    Assert.Contains("Mean absolute interaction", string result)

    // One input leaves its whole SHAP value on the diagonal.
    let second = TreeShap.Interactions(model, reference, rows, inputs = [| 1 |])
    Assert.Equal(0.5, second.GetValues(0, 0)[0])
    Assert.Equal(0.5, second.OtherContributions[0])

    Assert.Throws<NotSupportedException>(fun () ->
        TreeShap.Interactions(model, reference, rows, limits = TreeShapLimits(MaxNodeVisits = 1)) |> ignore)
    |> ignore

[<Fact>]
let TreeShapExplainsTheLogOddsOfAClassifierWithCategories () =
    // The example in the package guide.
    let order = CategorySet.CreateOrdered(ReadOnlySpan [| "a"; "b"; "c" |])
    let encode (values: (string | null)[]) = matrix 1 (CategoryCodes.Encode(ReadOnlySpan values, order))
    let sites = encode [| "a"; "b"; "c" |]
    let categories = CategoryColumns([| 0 |], minRows = 1, shrinkage = 0.)
    let tree = TreeRegressors.RegressionTree(maxLeaves = 2, categories = categories)
    let plan = TreeClassifiers.BoostedTrees(trees = 1, learningRate = 1., tree = tree)
    let model = plan.Fit(sites, [| 1.; 0.; 1. |])
    let result = TreeShap.ExactBinary(model, sites, sites, ShapOutput.LogOdds)
    Assert.Equal(ShapOutput.LogOdds, result.Output)
    Assert.Equal(Nullable 1., result.PositiveLabel)
    Assert.Equal(log 2., result.BaseValue, 1e-11)
    Assert.Equal(1.5, result.GetValues(0)[0], 1e-11)
    Assert.Equal(-3., result.GetValues(1)[0], 1e-11)
    Assert.Equal<float>(model.PredictLogOdds sites, result.Predictions.ToArray())

    // A new category and a missing one share a branch.
    let others = TreeShap.ExactBinary(model, sites, encode [| "d"; null |], ShapOutput.LogOdds)
    Assert.Equal(others.GetValues(0)[0], others.GetValues(1)[0])

    // With the labels reversed, every sign changes.
    let rule = LabelRule(positiveLabel = 0., negativeLabel = 1.)
    let reversed = TreeClassifiers.BoostedTrees(trees = 1, learningRate = 1., labelRule = rule, tree = tree)
    let opposite = TreeShap.ExactBinary(reversed.Fit(sites, [| 1.; 0.; 1. |]), sites, sites, ShapOutput.LogOdds)
    Assert.Equal(Nullable 0., opposite.PositiveLabel)
    Assert.Equal(-1.5, opposite.GetValues(0)[0], 1e-11)
    Assert.Equal(3., opposite.GetValues(1)[0], 1e-11)

    // A regression uses the same call as before.
    let prices = tree.Fit(sites, [| 10.; 0.; 10. |])
    Assert.Equal(-20. / 3., TreeShap.Exact(prices, sites, sites).GetValues(1)[0], 1e-11)

    Assert.Throws<ArgumentOutOfRangeException>(fun () ->
        TreeShap.ExactBinary(model, sites, sites, ShapOutput.Probability) |> ignore)
    |> ignore

    Assert.Throws<NotSupportedException>(fun () ->
        TreeShap.ExactBinary(model, sites, sites, ShapOutput.LogOdds, limits = TreeShapLimits(MaxNodeVisits = 1))
        |> ignore)
    |> ignore

    use source = new Threading.CancellationTokenSource()
    source.Cancel()

    Assert.Throws<OperationCanceledException>(fun () ->
        TreeShap.ExactBinary(model, sites, sites, ShapOutput.LogOdds, cancellationToken = source.Token) |> ignore)
    |> ignore

[<Fact>]
let NullableValuesUseTheSameOrderedKeys () =
    let keys = CategorySet.CreateOrdered(ReadOnlySpan [| "a"; "b" |])
    let values: (string | null)[] = [| "b"; null; "c" |]
    let codes = CategoryCodes.Encode(ReadOnlySpan values, keys)
    Assert.Equal(1., codes[0])
    Assert.True(Double.IsNaN codes[1])
    Assert.Equal(2., codes[2])

[<Fact>]
let OneSplitSeparatesAnySetOfCategories () =
    let order = CategorySet.CreateOrdered(ReadOnlySpan [| "a"; "b"; "c" |])

    let encode (values: string[]) = matrix 1 (CategoryCodes.Encode(ReadOnlySpan values, order))

    let x = encode [| "a"; "b"; "c" |]
    let categories = CategoryColumns([| 0 |], minRows = 1, shrinkage = 0.)
    let tree = TreeRegressors.RegressionTree(maxLeaves = 2, categories = categories)
    let y = [| 10.; 0.; 10. |]
    Assert.Equal<float>(y, tree.Fit(x, y).Predict x)

    let boosted = TreeRegressors.BoostedTrees(1, 1., tree = tree).Fit(x, y)
    Assert.Equal<float>(y, boosted.Predict x)

    // A category that is not in the set is new to the model, so it counts as missing.
    let later = encode [| "b"; "d" |]
    let predictions = boosted.Predict later
    Assert.Equal(0., predictions[0])
    Assert.Equal(boosted.Predict(matrix 1 [| nan |])[0], predictions[1])
    let news = boosted.CountNewCategories later
    Assert.Equal(1, news.RowCount)
    Assert.Equal<int>([ 1 ], news.ByColumn)
    Assert.Equal<int>([ 0; 1; 2 ], (Seq.exactlyOne boosted.Categories).Codes)

    // A saved model keeps the categories.
    use file = new MemoryStream()
    boosted.Save file
    file.Position <- 0L
    let loaded = BoostedTreesRegressionModel.Load file
    Assert.Equal<double>(predictions, loaded.Predict later)
    Assert.Equal(1, loaded.CountNewCategories(later).RowCount)

    let labels = TreeClassifiers.BoostedTrees(1, 1., tree = tree).Fit(x, [| 1.; 0.; 1. |])
    let odds = labels.PredictLogOdds x
    Assert.Equal(odds[0], odds[2])
    Assert.True(odds[0] > 0. && odds[1] < 0.)

/// Replaces the numbers of the first of three columns, which lie between 0 and 1, by the categories 0, 10, 20 and so on.
let private withCategories count (x: Tensor<double>) =
    x |> Seq.mapi (fun i value -> if i % 3 = 0 then 10. * floor (count * value) else value) |> Seq.toArray |> matrix 3

/// The C# half makes the same 1,000 rows. Every seventh value is missing. Two of the eight categories are new to the model.
let private newRows name =
    let mutable random = Philox 5UL

    let x =
        matrix
            3
            [|
                for i in 0..2999 do
                    let value = random.NextDouble()
                    if i % 7 = 0 then nan else value
            |]

    if hasCategories name then withCategories 8. x else x

let private bits (values: double[]) = values |> Array.collect (fun value -> BitConverter.GetBytes value)

let private data rows =
    let mutable random = Philox 450UL
    let x = Array.init (rows * 3) (fun _ -> random.NextDouble())
    let step row = if x[3 * row + 1] > 0.4 then 2. else 0.
    let y = Array.init rows (fun row -> 3. * x[3 * row] + step row + 0.3 * random.NextDouble())
    matrix 3 x, y

/// Everything that the other language must reproduce, in one list.
let private results (model: BoostedTreesClassificationModel) x =
    Array.concat
        [
            [| float model.TreeCount; model.StartingLogOdds |]
            model.PredictLogOdds x
            model.PredictProbabilities x
            model.PredictLabels x
            [| float (model.CountNewCategories x).RowCount |]
        ]

let private saveClassifiers folder x y =
    let mean = Array.average y
    let labels = y |> Array.map (fun value -> if value > mean then 2. else 7.)

    for name in classifiers do
        // An empty list marks no column.
        let categories = CategoryColumns((if hasCategories name then [| 0 |] else [||]), minRows = 5)
        let tree = TreeRegressors.RegressionTree(maxLeaves = 8, minRowsPerLeaf = 5, categories = categories)

        let fit threshold =
            let rule = LabelRule(positiveLabel = 2., negativeLabel = 7., threshold = threshold, tieIsPositive = false)

            TreeClassifiers
                .BoostedTrees(200, 0.07, labelRule = rule, tree = tree)
                .StopEarly(Splits.Holdout 0.25, patience = 20)
                .Fit((if hasCategories name then withCategories 6. x else x), labels, FitOptions(Seed = 1465UL))

        // The rule does not change the trees, so a second fit with the same seed ties with the first at the threshold.
        let model = fit ((fit 0.5).PredictProbabilities(newRows name)[0])
        Assert.InRange(model.TreeCount, 2, 179) // Early stopping dropped trees.
        using (File.Create(Path.Combine(folder, name + ".trees"))) model.Save
        File.WriteAllBytes(Path.Combine(folder, name + ".bits"), bits (results model (newRows name)))

let private saveAll folder =
    let x, y = data 200

    for name in names do
        let loss =
            match name with
            | "huber" -> RegressionLoss.Huber 0.5
            | "absolute" -> RegressionLoss.Absolute
            | _ -> RegressionLoss.Squared

        let model =
            if name = "categories" then
                let tree =
                    TreeRegressors.RegressionTree(maxLeaves = 8, categories = CategoryColumns([| 0 |], minRows = 5))

                TreeRegressors.BoostedTrees(50, 0.07, loss, tree).Fit(withCategories 6. x, y)
            else
                TreeRegressors.BoostedTrees(50, 0.07, loss, rowShare = 0.8, columnShare = 0.7).Fit(x, y)

        using (File.Create(Path.Combine(folder, name + ".trees"))) model.Save
        File.WriteAllBytes(Path.Combine(folder, name + ".bits"), bits (model.Predict(newRows name)))

    saveClassifiers folder x y

let private sharedFolder () = Option.ofObj (Environment.GetEnvironmentVariable FolderVariable)

let private inTemporaryFolder test =
    let folder = Directory.CreateTempSubdirectory "axiotypic-trees-"

    try
        test folder.FullName
    finally
        folder.Delete true

let private inFolder test =
    match sharedFolder () with
    | Some folder -> test folder
    | None -> inTemporaryFolder test

[<Fact>]
let Save () =
    inFolder (fun folder ->
        saveAll folder
        Assert.Equal(12, Directory.GetFiles(folder).Length))

[<Fact>]
let Load () =
    inFolder (fun folder ->
        if (sharedFolder ()).IsNone then saveAll folder

        for name in names do
            use file = File.OpenRead(Path.Combine(folder, name + ".trees"))
            let model = BoostedTreesRegressionModel.Load file
            Assert.True(model.TreeCount > 1)
            Assert.Equal<byte>(
                File.ReadAllBytes(Path.Combine(folder, name + ".bits")),
                bits (model.Predict(newRows name))
            )

        for name in classifiers do
            use file = File.OpenRead(Path.Combine(folder, name + ".trees"))
            let model = BoostedTreesClassificationModel.Load file
            let rows = newRows name
            Assert.True(model.TreeCount > 1)
            Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), bits (results model rows))
            Assert.Equal(hasCategories name, (model.CountNewCategories rows).RowCount > 0)
            // The writer chose the probability of the first row as the threshold. A tie gives the negative label, which is 7.
            let rule = model.LabelRule
            Assert.Equal(LabelRule(2., 7., rule.Threshold, false), rule)
            Assert.Equal(rule.Threshold, (model.PredictProbabilities rows)[0])
            Assert.Equal(7., (model.PredictLabels rows)[0])
            Assert.Contains(2., model.PredictLabels rows))

/// Runs one test above, or its C# twin, in a new process.
let private run (project: string) (tests: string) (folder: string) =
    task {
        // Both projects have the same layout below their own folders.
        let assembly =
            Path.Combine(
                AppContext.BaseDirectory.Replace(
                    "Axiotypic.MachineLearning.FSharp.Tests",
                    project,
                    StringComparison.Ordinal
                ),
                project + ".dll"
            )

        let start =
            ProcessStartInfo(
                "dotnet",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            )

        start.Environment[FolderVariable] <- folder
        start.ArgumentList.Add assembly
        start.ArgumentList.Add "--filter-method"
        start.ArgumentList.Add tests
        use child = nonNull (Process.Start start)
        let errors = child.StandardError.ReadToEndAsync()
        let! output = child.StandardOutput.ReadToEndAsync()
        let! errors = errors
        do! child.WaitForExitAsync()
        // The code is not 0 if the filter finds no test.
        Assert.True((child.ExitCode = 0), $"{project} {tests}:\n{output}\n{errors}")
    }

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData(true)>]
[<InlineData(false)>]
let ``boosted trees saved in one language predict the same in a new process of the other`` (fromCSharp: bool) =
    task {
        let folder = Directory.CreateTempSubdirectory "axiotypic-trees-"
        let csharp test =
            run "Axiotypic.MachineLearning.Trees.Tests" $"*.BoostedTreesExchangeTests.{test}" folder.FullName
        let fsharp test = run "Axiotypic.MachineLearning.FSharp.Tests" $"*.BoostedTreesTests.{test}" folder.FullName
        let writer, reader = if fromCSharp then csharp, fsharp else fsharp, csharp

        try
            do! writer "Save"
            do! reader "Load"
        finally
            folder.Delete true
    }

[<Fact>]
let ``R squared chooses the largest value without a direction flag`` () =
    let x = matrix 1 [| 1.; 4.; 1.; 4.; 1.; 4.; 1.; 4. |]
    let y = [| 0.; 10.; 0.; 10.; 0.; 10.; 0.; 10. |]
    let split = Splits.GroupHoldout(0.25, [| 1; 1; 2; 2; 3; 3; 4; 4 |])
    let trees = TreeRegressors.BoostedTrees(trees = 4, learningRate = 0.5)
    let plan = trees.StopEarly(split, patience = 2, scores = [| ValidationScore.RSquared |])
    let model = plan.Fit(x, y, FitOptions(Seed = 42UL))
    Assert.Equal(4, model.TreeCount)
    Assert.Equal(0.99609375, (nonNull model.EarlyStopping).Scores[0][4])

[<Fact>]
let ``a classifier and its pipeline both need weighted scores`` () =
    let metric = RegressionMetric(fun y p -> Metrics.MeanAbsoluteError(y, p))
    let other = ValidationScore("other", metric, BestScore.Smallest)
    let scores = [| ValidationScore.LogLoss; other |]
    let plan = TreeClassifiers.BoostedTrees().StopEarly(Splits.Holdout(0.25), scores = scores)
    Assert.False(plan.StopOnAnyScore)
    Assert.False(plan.AcceptsWeights)
    Assert.False((plan :> IWeightedBinaryClassifier<_>).AcceptsWeights)
    Assert.False(Pipeline.Start(Transforms.Standardize()).Then(plan).AcceptsWeights)

[<Fact>]
let ``early stopping from F# holds out whole groups and keeps the best number of trees`` () =
    let x, y = data 120
    let groups = Array.init 120 (fun row -> row / 4)

    let plan =
        TreeRegressors
            .BoostedTrees(
                trees = 200,
                loss = RegressionLoss.Huber(RegressionLoss.GetHuberThreshold(ReadOnlySpan y).Value),
                tree = TreeRegressors.RegressionTree(maxLeaves = 8, minRowsPerLeaf = 5)
            )
            .StopEarly(Splits.GroupHoldout(0.25, groups), patience = 20)

    let model = plan.Fit(x, y)
    let report = nonNull model.EarlyStopping
    let scores = report.Scores[0]
    Assert.Equal(Seq.min scores, scores[model.TreeCount])
    let heldOut = report.HeldOutRows |> Seq.countBy (fun row -> groups[row]) |> Seq.map snd
    Assert.All(heldOut, fun rows -> Assert.Equal(4, rows))
    Assert.Equal(3, model.TotalGains.Length)

[<Fact>]
let ``the third tree finishes but the model keeps the first`` () =
    let x = matrix 1 [| 1.; 2.; 3.; 4. |]
    let y = [| 2.5; 0.; 10.; 7.5 |]
    let tree = TreeRegressors.RegressionTree(maxLeaves = 2)
    let plan = TreeRegressors.BoostedTrees(trees = 8, learningRate = 0.5, tree = tree)
    let stopping = plan.StopEarly(Splits.FromAssignments [| 0; -1; -1; 0 |], patience = 2)
    let progress = BoostingProgress()
    let token = TestContext.Current.CancellationToken
    let options = FitOptions(Seed = 848UL, MaxDegreeOfParallelism = 2)
    let model = stopping.FitWithProgress(x, y, progress, options = options, cancellationToken = token)
    let last = progress.Read()
    Assert.Equal(BoostingPhase.TreeCompleted, last.Phase)
    Assert.Equal(3, last.CompletedTrees)
    Assert.Equal(Nullable 1, last.BestTreeCount)
    Assert.Equal(Nullable 0., last.BestScore)
    Assert.Equal(Nullable 1.875, last.Score)
    Assert.Equal(1, model.TreeCount)
    Assert.Equal(2.5, (nonNull model.EarlyStopping).Scores[0][0])

[<Fact>]
let ``a fixed weighted fit reports every tree and no held-out score`` () =
    let x, y = data 120
    let weights = Array.init y.Length (fun i -> float (i % 3))
    let plan = TreeRegressors.BoostedTrees(trees = 4, rowShare = 0.7)
    let progress = BoostingProgress()
    let token = TestContext.Current.CancellationToken
    let options = FitOptions(Seed = 848UL)
    let expected = plan.FitWeighted(x, y, weights, options, token)
    let model = plan.FitWithProgress(x, y, progress, weights, options, token)
    let last = progress.Read()
    Assert.Equal(model.TreeCount, last.CompletedTrees)
    Assert.Equal(plan.Trees, last.TreeLimit)
    Assert.False(last.Score.HasValue)
    Assert.False(last.BestTreeCount.HasValue)
    Assert.Equal<byte>(bits (expected.Predict x), bits (model.Predict x))

[<Fact>]
let ``one tree of two leaves gives a raw score, a probability and a label`` () =
    let x = matrix 1 [| 1.; 2.; 3.; 4. |]
    let tree = TreeRegressors.RegressionTree(maxLeaves = 2)
    let plan = TreeClassifiers.BoostedTrees(trees = 1, learningRate = 1., tree = tree)
    let model = plan.Fit(x, [| 0.; 0.; 1.; 1. |])
    Assert.Equal<float>([| -2.; -2.; 2.; 2. |], model.PredictLogOdds x)
    let probabilities = model.PredictProbabilities x
    Assert.Equal(0.119203, probabilities[0], 6)
    Assert.Equal(0.880797, probabilities[3], 6)
    Assert.Equal<float>([| 0.; 0.; 1.; 1. |], model.PredictLabels x)
    Assert.Equal(0., model.StartingLogOdds)
    Assert.Equal(1, model.TreeCount)
    Assert.Equal(4., model.TotalGains[0])
    Assert.Equal(1, model.SplitCounts[0])

[<Fact>]
let ``a saved classifier keeps its labels`` () =
    let x = matrix 1 [| 1.; 2.; 3.; 4. |]
    let tree = TreeRegressors.RegressionTree(maxLeaves = 2)
    let rule = LabelRule(positiveLabel = 2., negativeLabel = 7.)
    let plan = TreeClassifiers.BoostedTrees(trees = 1, learningRate = 1., labelRule = rule, tree = tree)
    let model = plan.Fit(x, [| 7.; 7.; 2.; 2. |])
    use file = new MemoryStream()
    model.Save file
    file.Position <- 0L
    let loaded = BoostedTreesClassificationModel.Load file
    Assert.Equal(rule, loaded.LabelRule)
    Assert.Equal<float>([| -2.; -2.; 2.; 2. |], loaded.PredictLogOdds x)
    Assert.Equal<float>([| 7.; 7.; 2.; 2. |], loaded.PredictLabels x)

    // The other kind of model needs the other method.
    file.Position <- 0L
    let error = Assert.Throws<FormatException>(fun () -> BoostedTreesRegressionModel.Load file |> ignore)
    Assert.Contains("BoostedTreesClassificationModel.Load", error.Message)
    Assert.Throws<NotSupportedException>(fun () -> model.Save(new MemoryStream(), SavedFileLimits(MaxFileBytes = 64L)))
    |> ignore

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``a classifier reports all trees and follows the first score even when the second stops the fit`` weighted =
    let x = matrix 1 [| 1.; 2.; 3.; 4. |]
    let labels = [| 0.; 0.; 1.; 1. |]
    let weights = [| 1.; 2.; 2.; 3. |]
    let tree = TreeRegressors.RegressionTree(maxLeaves = 2)
    let plan = TreeClassifiers.BoostedTrees(trees = 8, learningRate = 0.5, tree = tree)
    let options = FitOptions(Seed = 1369UL)
    let token = TestContext.Current.CancellationToken
    let progress = BoostingProgress()

    let model =
        if weighted then
            plan.FitWithProgress(x, labels, progress, weights, options, token)
        else
            plan.FitWithProgress(x, labels, progress, options = options, cancellationToken = token)

    Assert.Equal(plan.Trees, model.TreeCount)
    Assert.Equal(model.TreeCount, progress.Read().CompletedTrees)
    Assert.False(progress.Read().Score.HasValue)
    Assert.False(progress.Read().BestScore.HasValue)
    Assert.False(progress.Read().BestTreeCount.HasValue)

    let scores = [| ValidationScore.LogLoss; ValidationScore.AveragePrecision |]
    let stopping =
        plan.StopEarly(Splits.FromAssignments [| 0; -1; -1; 0 |], patience = 2, scores = scores, stopOnAnyScore = true)
    let monitor = BoostingProgress()

    let stopped =
        if weighted then
            stopping.FitWithProgress(x, labels, monitor, weights, options, token)
        else
            stopping.FitWithProgress(x, labels, monitor, options = options, cancellationToken = token)

    let last = monitor.Read()
    let report = nonNull stopped.EarlyStopping
    Assert.Equal(3, last.CompletedTrees)
    Assert.Equal(Nullable 3, last.BestTreeCount)
    Assert.Equal(ValidationScore.LogLoss.Name, last.ScoreName)
    Assert.Equal(Nullable 1, last.RetainedTreeCount)
    Assert.Equal(Nullable(report.Scores[0][3]), last.Score)
    Assert.Equal(last.Score, last.BestScore)
    Assert.Equal((if weighted then 0.75 else 0.5), report.Scores[1][0])
    Assert.Same(ValidationScore.AveragePrecision, report.EndedBy)
    Assert.Equal(1, stopped.TreeCount)

[<Fact>]
let ``early stopping of a classifier from F# names the score that ended the fit`` () =
    let x, targets = data 400
    let mutable random = Philox 451UL
    let noise = Array.init targets.Length (fun _ -> 2. * random.NextDouble())
    let labels = Array.map2 (fun target extra -> if target + extra > 4. then 1. else 0.) targets noise
    let tree = TreeRegressors.RegressionTree(maxLeaves = 8, minRowsPerLeaf = 5)
    let plan = TreeClassifiers.BoostedTrees(trees = 500, positiveWeight = 2., tree = tree)
    let scores = [| ValidationScore.AveragePrecision; ValidationScore.LogLoss |]
    let stopping = plan.StopEarly(Splits.StratifiedHoldout(0.25, labels), patience = 20, scores = scores)
    let model = stopping.Fit(x, labels, FitOptions(Seed = 451UL))
    let report = nonNull model.EarlyStopping
    let ended = nonNull report.EndedBy
    let index = report.Watched |> Seq.findIndex (fun score -> score.Name = ended.Name)
    Assert.Equal(report.BestTreeCounts[index], model.TreeCount)
    let values = report.Scores[index]
    let best = if ended.Best = BestScore.Smallest then Seq.min values else Seq.max values
    Assert.Equal(best, values[model.TreeCount])
    Assert.Equal(model.TreeCount + 21, values.Count)
    // The split takes a quarter of each label, rounded to the nearest row with halves up.
    let quarter label =
        let count = labels |> Seq.filter ((=) label) |> Seq.length
        int (floor (float count / 4. + 0.5))

    Assert.Equal(quarter 0. + quarter 1., report.HeldOutRows.Count)
    // The weight of 2 makes the positive label look more common than it is.
    Assert.True(Array.average (model.PredictProbabilities x) > Array.average labels)

let private asPlan<'Model when 'Model: not struct and 'Model :> IBinaryClassificationModel>
    (plan: IBinaryClassifier<'Model>)
    =
    plan :?> IBinaryClassifier<IBinaryClassificationModel>

// The guide gives three decimals.
let private close (expected: double[]) (actual: double[]) =
    Assert.Equal(expected.Length, actual.Length)

    for a, b in Array.zip expected actual do
        Assert.Equal(a, b, 5e-4)

[<Fact>]
let SmallDataSetsNeedACheckOfTheDefaultsAndOfTheProbabilities () =
    // The example in the package guide. GuideExampleTests.cs has the same numbers.
    let x = matrix 1 [| 1. .. 60. |]
    let labels = [| for i in 1..60 -> if (i > 40) <> (i % 6 = 0) then 1. else 0. |]
    let small = TreeRegressors.RegressionTree(maxLeaves = 2, minRowsPerLeaf = 5)

    let plans =
        [
            asPlan (Classifiers.PositiveShare())
            asPlan (TreeClassifiers.BoostedTrees())
            asPlan (TreeClassifiers.BoostedTrees(trees = 20, tree = small))
        ]

    let logLoss = ValidationScores(ValidationScore.LogLoss)
    let folds = Splits.StratifiedKFold(5, labels)
    let options = FitOptions(Seed = 1UL)
    let search = Validation.SelectBest(logLoss, plans, x, labels, folds, options)
    close [| 0.659; 2.551; 0.515 |] [| for score in search.Scores -> score.PooledScore |]
    Assert.Equal(2, search.BestIndex)

    let logOdds probability =
        let p = Math.Clamp(probability, 1e-12, 1. - 1e-12)
        log (p / (1. - p))

    let weighted = TreeClassifiers.BoostedTrees(trees = 20, positiveWeight = 3., tree = small)
    let heldOut = Validation.SelectBest(logLoss, [ asPlan weighted ], x, labels, folds, options)
    let start = Pipeline.Start(Transforms.Standardize())
    let scores = matrix 1 [| for p in heldOut.Predictions -> logOdds p |]
    let correction = start.Then(Classifiers.Logistic(penalty = 1e-6)).Fit(scores, labels)
    Assert.Equal(1.173, correction.Model.Slopes[0], 5e-4)
    let rows = matrix 1 [| 5.; 55. |]
    let after = correction.PredictProbabilities(matrix 1 (heldOut.Model.PredictLogOdds rows))
    close [| 0.127; 0.717 |] after

[<Fact>]
let ASingleBoostedTreeGivesSmoothedSharesOfPositives () =
    let x = matrix 1 [| 1.; 2.; 3.; 4. |]
    let tree = TreeRegressors.RegressionTree(maxLeaves = 2, l2Penalty = 1.)
    let plan = TreeRegressors.BoostedTrees(trees = 1, learningRate = 1., tree = tree)
    let shares = plan.Fit(x, [| 0.; 0.; 1.; 1. |]).Predict x
    close [| 0.167; 0.167; 0.833; 0.833 |] shares

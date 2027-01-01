// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# half of a check that a pipeline saved in one language gives the same predictions in the other.
/// PipelineExchangeTests.cs in the C# test project is the other half and describes the files.
module Axiotypic.MachineLearning.FSharp.Tests.PipelineExchangeTests

open System
open System.Diagnostics
open System.IO
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.Numerics.LinearAlgebra
open Xunit

[<Literal>]
let private FolderVariable = "AXIOTYPIC_PIPELINE_EXCHANGE"

let private sharedFolder () = Option.ofObj (Environment.GetEnvironmentVariable FolderVariable)

let private inTemporaryFolder test =
    let folder = Directory.CreateTempSubdirectory "axiotypic-pipeline-"

    try
        test folder.FullName
    finally
        folder.Delete true

let private inFolder test =
    match sharedFolder () with
    | Some folder -> test folder
    | None -> inTemporaryFolder test

let private matrix columns (values: double[]) =
    Tensor.Create(values, ReadOnlySpan [| nativeint (values.Length / columns); nativeint columns |])

// The ridge slopes are 2 and 2/3, so they cancel on the first new row.
let private factorial = matrix 2 [| -1.; -1.; -1.; 1.; 1.; -1.; 1.; 1.; -1.; -1.; -1.; 1.; 1.; -1.; 1.; 1. |]

let private uneven = matrix 2 [| 0.1; 7.; 0.4; -3.; 1.9; 8.; 2.2; 6.; -1.3; 2.; 0.7; 11.; 5.1; -4.; 0.3; 9. |]

let private documents =
    [
        "Red apple"
        "GREEN apple"
        "red cafe\u0301"
        "no fruit"
        "CAF\u00c9 \u039f\u0394\u039f\u03a3"
        ""
        "apple apple"
        "I\u0307"
    ]

// Mixed case, accents, an empty document and words that no training document has.
let private newDocuments =
    [ "red red apple"; "Caf\u00e9 \u03bf\u03b4\u03bf\u03c2!"; ""; "\u0130 bird"; "rEd APPLE"; "bird song" ]

let private targets = [| -3.; -1.; 3.; 5.; -3.; -1.; 3.; 5. |]

let private newRows =
    let large = Math.ScaleB(1., 100)
    matrix 2 [| large; -3. * large; 0.; 0.; 0.1; 0.7; 5.; -2. |]

let private sparse (values: Tensor<double>) =
    let dense = values.AsReadOnlyTensorSpan()
    SparseMatrix.FromDense &dense

let private bits (values: double[]) = values |> Array.collect (fun value -> BitConverter.GetBytes value)

let private rule = LabelRule(positiveLabel = 3., negativeLabel = -2., threshold = 0.4, tieIsPositive = false)

// Not in alphabetical order, and two of them differ only in case.
let private classes = ClassLabels("b", "a", "\u00e9 \"1\"", "B")

let private multiclassOutputs (model: IMulticlassClassificationModel) =
    let positions = model.PredictLabels newRows |> Array.map (fun label -> double (classes.IndexOf label))
    Array.append (Array.ofSeq (model.PredictProbabilities newRows)) positions

let private textMulticlassOutputs
    (model: FittedTextMulticlassClassificationPipeline<MultinomialLogisticClassificationModel>)
    =
    let positions = model.PredictLabels newDocuments |> Array.map (fun label -> double (classes.IndexOf label))
    Array.append (Array.ofSeq (model.PredictProbabilities newDocuments)) positions

let private outputs (model: IBinaryClassificationModel) =
    Array.concat [ model.PredictLogOdds newRows; model.PredictProbabilities newRows; model.PredictLabels newRows ]

let private sparseOutputs (model: ISparseBinaryClassificationModel) =
    let rows = sparse newRows
    Array.concat [ model.PredictLogOdds rows; model.PredictProbabilities rows; model.PredictLabels rows ]

let private textOutputs (model: FittedTextClassificationPipeline<LogisticClassificationModel>) =
    Array.concat
        [ model.PredictLogOdds newDocuments; model.PredictProbabilities newDocuments; model.PredictLabels newDocuments ]

let private flat (tensor: Tensor<double>) =
    let values = Array.zeroCreate<double>(int tensor.FlattenedLength)
    tensor.FlattenTo(values.AsSpan())
    values

let private centers (model: KMeansModel) =
    let values = Array.zeroCreate<double>(model.ClusterCount * model.FeatureCount)
    model.Centers.FlattenTo(values.AsSpan())
    values

let private clusterOutputs (pipeline: FittedKMeansPipeline) =
    Array.concat
        [
            centers pipeline.Model
            flat (pipeline.Components.Transform newRows)
            pipeline.Assign newRows |> Array.map double
        ]

let private centerOutputs (model: KMeansModel) = Array.append (centers model) (model.Assign newRows |> Array.map double)

let private saveAll folder =
    let save name (pipeline: FittedPipeline<'Model>) =
        // Save first, because a prediction can change the state that the file holds.
        using (File.Create(Path.Combine(folder, name + ".pipeline"))) pipeline.Save
        File.WriteAllBytes(Path.Combine(folder, name + ".bits"), bits (pipeline.Predict newRows))

    let start = Pipeline.Start(Transforms.Standardize())
    let ridge = start.Then(Regressors.Ridge(penalty = 4.)).Fit(factorial, targets)
    save "ridge" ridge
    Assert.Equal(1., ridge.Predict(newRows)[0])
    save "solved" ridge
    save "uneven" (start.Then(Regressors.Ridge(0.3, penalizeIntercept = true)).Fit(uneven, targets))
    save "leastSquares" (start.Then(Regressors.OrdinaryLeastSquares()).Fit(uneven, targets))
    save "mean" (start.Then(Regressors.Mean()).Fit(uneven, targets))

    let saveSparse name (write: Stream -> unit) (model: ISparseRegressionModel) =
        using (File.Create(Path.Combine(folder, name + ".pipeline"))) write
        File.WriteAllBytes(Path.Combine(folder, name + ".bits"), bits (model.Predict(sparse newRows)))

    // The coefficients of the second one are too small for a double to hold all their digits.
    let plan = Regressors.SparseRidge(penalty = 0.3)

    let scaled = SparsePipeline.Start(Transforms.ScaleSparse()).Then(plan).Fit(sparse uneven, ReadOnlySpan targets)

    saveSparse "sparse" scaled.Save scaled
    let small = targets |> Array.map (fun target -> Math.ScaleB(target, -1060))
    let smallSparse = plan.Fit(sparse uneven, ReadOnlySpan small)
    saveSparse "smallSparse" smallSparse.Save smallSparse

    let words = TextPipeline.Start(Transforms.CountWords())
    let pairs = TextPipeline.Start(Transforms.CountWordsAndPairs(minDocuments = 1))

    for name, features in
        [
            "text", words.Then(Transforms.ScaleSparse())
            "textPairs", pairs.Then(Transforms.ScaleSparse())
            "textWeights", words.Then(Transforms.WeightWords())
        ] do
        let text = features.Then(plan).Fit(documents, ReadOnlySpan targets)
        using (File.Create(Path.Combine(folder, name + ".pipeline"))) text.Save
        File.WriteAllBytes(Path.Combine(folder, name + ".bits"), bits (text.Predict newDocuments))

    let saveOutputs name (write: Stream -> unit) predictions =
        using (File.Create(Path.Combine(folder, name + ".pipeline"))) write
        File.WriteAllBytes(Path.Combine(folder, name + ".bits"), bits predictions)

    let labels = targets |> Array.map (fun target -> if target > 0. then rule.PositiveLabel else rule.NegativeLabel)
    let logistic = Classifiers.Logistic(0.3, rule)
    let classifier = start.Then(logistic).Fit(uneven, labels)
    saveOutputs "classifier" classifier.Save (outputs classifier)

    let sparseClassifier =
        SparsePipeline.Start(Transforms.ScaleSparse()).Then(logistic).Fit(sparse uneven, ReadOnlySpan labels)

    saveOutputs "sparseClassifier" sparseClassifier.Save (sparseOutputs sparseClassifier)
    let alone = logistic.Fit(sparse uneven, ReadOnlySpan labels)
    saveOutputs "classifierAlone" alone.Save (Array.append (outputs alone) (sparseOutputs alone))

    let textClassifier = words.Then(logistic).Fit(documents, ReadOnlySpan labels)
    saveOutputs "textClassifier" textClassifier.Save (textOutputs textClassifier)

    let scaledTextClassifier = words.Then(Transforms.ScaleSparse()).Then(logistic).Fit(documents, ReadOnlySpan labels)

    saveOutputs "scaledTextClassifier" scaledTextClassifier.Save (textOutputs scaledTextClassifier)
    let pairClassifier = pairs.Then(logistic).Fit(documents, ReadOnlySpan labels)
    saveOutputs "pairClassifier" pairClassifier.Save (textOutputs pairClassifier)
    let weightClassifier = pairs.Then(Transforms.WeightWords()).Then(logistic).Fit(documents, ReadOnlySpan labels)
    saveOutputs "weightClassifier" weightClassifier.Save (textOutputs weightClassifier)

    let plan = start.Then(Classifiers.PositiveShare(LabelRule(3., -2., 0.5, false)))
    let search = ThresholdSearch(ValidationScore.TotalCost(LabelRule(3., -2.), 1., 4.))
    let selected = Validation.SelectThreshold(plan, uneven, labels, Splits.KFold(2, shuffle = false), search)
    let probabilities = selected.ProbabilityModel.PredictProbabilities newRows
    saveOutputs "threshold" selected.Save (Array.append probabilities (selected.PredictLabels newRows))

    let clusters =
        ProjectionPipeline
            .Start(Transforms.PrincipalComponents 2)
            .Then(Clusterers.KMeans 3)
            .Fit(uneven, FitOptions(Seed = 9UL))

    saveOutputs "clusters" clusters.Save (clusterOutputs clusters)
    let model = Clusterers.KMeansFrom(matrix 2 [| 1.; 0.; -1.; 0. |]).Fit factorial
    saveOutputs "centers" model.Save (centerOutputs model)

    // Each document has both labels, so the words say nothing about the label.
    let textSelected =
        Validation.SelectThreshold(
            words.Then(Classifiers.Logistic(0.3, LabelRule(3., -2., 0.5, false))),
            [ "red apple"; "red apple"; "caf\u00e9"; "caf\u00e9" ],
            [| 3.; -2.; 3.; -2. |],
            Splits.FromAssignments [| 0; 0; 1; 1 |],
            search
        )

    let textModel = textSelected.ProbabilityModel
    let textProbabilities = textModel.PredictProbabilities newDocuments
    let textLabels = textSelected.PredictLabels newDocuments
    saveOutputs "textThreshold" textSelected.Save (Array.append textProbabilities textLabels)
    saveOutputs "textTie" textModel.Save (Array.append textProbabilities (textModel.PredictLabels newDocuments))

    let levels = targets |> Array.mapi (fun row _ -> classes.Labels[row % classes.Count])
    let multinomial = Classifiers.MultinomialLogistic(classes, penalty = 0.3)
    let multiclass = start.Then(multinomial).Fit(uneven, levels)
    saveOutputs "multiclass" multiclass.Save (multiclassOutputs multiclass)
    let multiclassAlone = multinomial.Fit(uneven, levels)
    saveOutputs "multiclassAlone" multiclassAlone.Save (multiclassOutputs multiclassAlone)
    let tied = start.Then(Classifiers.ClassShares classes).Fit(uneven, levels)
    saveOutputs "tie" tied.Save (multiclassOutputs tied)

    for name, features in
        [
            "textMulticlass", words
            "scaledTextMulticlass", words.Then(Transforms.ScaleSparse())
            "weightTextMulticlass", pairs.Then(Transforms.WeightWords())
        ] do
        let text = features.Then(multinomial).Fit(documents, levels)
        saveOutputs name text.Save (textMulticlassOutputs text)

    let repeated = List.replicate classes.Count "red apple"
    let textTied = words.Then(multinomial).Fit(repeated, Array.ofSeq classes.Labels)
    saveOutputs "textMulticlassTie" textTied.Save (textMulticlassOutputs textTied)

let private check<'Model when 'Model :> IRegressionModel> folder name =
    use file = File.OpenRead(Path.Combine(folder, name + ".pipeline"))
    let pipeline = Pipeline.Load<'Model> file
    Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), bits (pipeline.Predict newRows))
    let wide = matrix 3 [| 1.; 2.; 3. |]
    Assert.Throws<ArgumentException>(fun () -> pipeline.Predict wide |> ignore) |> ignore

let private checkSparse folder name (load: Stream -> #ISparseRegressionModel) =
    use file = File.OpenRead(Path.Combine(folder, name + ".pipeline"))
    let model = load file
    Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), bits (model.Predict(sparse newRows)))
    let wide = sparse (matrix 3 [| 1.; 2.; 3. |])
    Assert.Throws<ArgumentException>(fun () -> model.Predict wide |> ignore) |> ignore

let private checkText folder name =
    use file = File.OpenRead(Path.Combine(folder, name + ".pipeline"))
    let model = TextPipeline.Load<SparseRidgeRegressionModel> file
    Assert.Equal((name = "textPairs"), model.WordCounter.IncludesPairs)
    Assert.Equal((name = "textWeights"), not (isNull model.Weighter))
    Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), bits (model.Predict newDocuments))

let private checkClassifiers folder =
    let check name (load: Stream -> 'Model) (labelRule: 'Model -> LabelRule) predict =
        use file = File.OpenRead(Path.Combine(folder, name + ".pipeline"))
        let model = load file
        Assert.Equal(rule, labelRule model)
        Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), bits (predict model))

    check "classifier" Pipeline.LoadClassifier<LogisticClassificationModel> _.LabelRule outputs

    check "sparseClassifier" SparsePipeline.LoadClassifier<LogisticClassificationModel> _.LabelRule sparseOutputs

    check "classifierAlone" LogisticClassificationModel.Load _.LabelRule (fun model ->
        Array.append (outputs model) (sparseOutputs model))

    check "textClassifier" TextPipeline.LoadClassifier<LogisticClassificationModel> _.LabelRule textOutputs
    check "scaledTextClassifier" TextPipeline.LoadClassifier<LogisticClassificationModel> _.LabelRule textOutputs
    check "pairClassifier" TextPipeline.LoadClassifier<LogisticClassificationModel> _.LabelRule textOutputs
    check "weightClassifier" TextPipeline.LoadClassifier<LogisticClassificationModel> _.LabelRule textOutputs

    // Every probability lies on the threshold, so the tie rule alone decides each label.
    let checkTie
        name
        positive
        (load: Stream -> 'Model)
        (labelRule: 'Model -> LabelRule)
        predictProbabilities
        predictLabels
        =
        use file = File.OpenRead(Path.Combine(folder, name + ".pipeline"))
        let model = load file
        Assert.Equal(LabelRule(3., -2., 0.5, positive), labelRule model)
        let probabilities: float array = predictProbabilities model
        let labels: float array = predictLabels model
        Assert.All(probabilities, fun p -> Assert.Equal(0.5, p))
        Assert.All(labels, fun label -> Assert.Equal((if positive then 3. else -2.), label))
        let expected = File.ReadAllBytes(Path.Combine(folder, name + ".bits"))
        Assert.Equal<byte>(expected, bits (Array.append probabilities labels))

    checkTie
        "threshold"
        true
        Pipeline.LoadClassifier<PositiveShareClassificationModel>
        _.LabelRule
        _.PredictProbabilities(newRows)
        _.PredictLabels(newRows)

    // The search chose the first rule, and its plan had the second.
    for name, positive in [ "textThreshold", true; "textTie", false ] do
        checkTie
            name
            positive
            TextPipeline.LoadClassifier<LogisticClassificationModel>
            _.LabelRule
            _.PredictProbabilities(newDocuments)
            _.PredictLabels(newDocuments)

let private checkClusters folder =
    let expected name = File.ReadAllBytes(Path.Combine(folder, name + ".bits"))
    use file = File.OpenRead(Path.Combine(folder, "clusters.pipeline"))
    let pipeline = FittedKMeansPipeline.Load file
    Assert.Equal<byte>(expected "clusters", bits (clusterOutputs pipeline))

    // The new row of zeros is equally far from both centers.
    use file = File.OpenRead(Path.Combine(folder, "centers.pipeline"))
    let model = KMeansModel.Load file
    Assert.Equal<double>([| 1.; 0.; -1.; 0. |], centers model)
    Assert.Equal(0, (model.Assign newRows)[1])
    Assert.Equal<byte>(expected "centers", bits (centerOutputs model))

let private checkMulticlass folder =
    let check name (load: Stream -> #IMulticlassClassificationModel) =
        use file = File.OpenRead(Path.Combine(folder, name + ".pipeline"))
        let model = load file
        Assert.Equal(classes, model.Classes)
        Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), bits (multiclassOutputs model))
        model

    check "multiclass" Pipeline.LoadMulticlassClassifier<MultinomialLogisticClassificationModel> |> ignore
    check "multiclassAlone" MultinomialLogisticClassificationModel.Load |> ignore

    // Every class has a quarter of the rows, so the class declared first wins every tie.
    let tied = check "tie" Pipeline.LoadMulticlassClassifier<ClassShareClassificationModel>
    Assert.All(tied.PredictProbabilities newRows, fun p -> Assert.Equal(0.25, p))
    Assert.All(tied.PredictLabels newRows, fun label -> Assert.Equal("b", label))

    let checkText name (includesPairs: bool) (scaled: bool) (weighted: bool) =
        use file = File.OpenRead(Path.Combine(folder, name + ".pipeline"))
        let model = TextPipeline.LoadMulticlassClassifier<MultinomialLogisticClassificationModel> file
        Assert.Equal(classes, model.Classes)
        Assert.Equal(includesPairs, model.WordCounter.IncludesPairs)
        Assert.Equal(scaled, not (isNull model.Scaler))
        Assert.Equal(weighted, not (isNull model.Weighter))
        Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), bits (textMulticlassOutputs model))
        model

    checkText "textMulticlass" false false false |> ignore
    checkText "scaledTextMulticlass" false true false |> ignore
    checkText "weightTextMulticlass" true false true |> ignore

    // Each document has every class, so the words say nothing about the class.
    let textTied = checkText "textMulticlassTie" false false false
    Assert.All(textTied.PredictProbabilities newDocuments, fun p -> Assert.Equal(0.25, p))
    Assert.All(textTied.PredictLabels newDocuments, fun label -> Assert.Equal("b", label))

[<Fact>]
let Save () =
    inFolder (fun folder ->
        saveAll folder
        Assert.Equal(58, Directory.GetFiles(folder).Length))

[<Fact>]
let Load () =
    inFolder (fun folder ->
        if (sharedFolder ()).IsNone then saveAll folder

        check<RidgeRegressionModel> folder "ridge"
        check<RidgeRegressionModel> folder "solved"
        check<RidgeRegressionModel> folder "uneven"
        check<OrdinaryLeastSquaresRegressionModel> folder "leastSquares"
        check<MeanRegressionModel> folder "mean"
        checkSparse folder "sparse" SparsePipeline.Load<SparseRidgeRegressionModel>
        checkSparse folder "smallSparse" SparseRidgeRegressionModel.Load
        checkText folder "text"
        checkText folder "textPairs"
        checkText folder "textWeights"
        checkClassifiers folder
        checkClusters folder
        checkMulticlass folder)

/// Runs one test above, or its C# twin, in a new process.
let private run (project: string) (test: string) (folder: string) =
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
        start.ArgumentList.Add $"*.PipelineExchangeTests.{test}"
        use child = nonNull (Process.Start start)
        let errors = child.StandardError.ReadToEndAsync()
        let! output = child.StandardOutput.ReadToEndAsync()
        let! errors = errors
        do! child.WaitForExitAsync()
        // The code is not 0 if the filter finds no test.
        Assert.True((child.ExitCode = 0), $"{project} {test}:\n{output}\n{errors}")
    }

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("Axiotypic.MachineLearning.Tests", "Axiotypic.MachineLearning.FSharp.Tests")>]
[<InlineData("Axiotypic.MachineLearning.FSharp.Tests", "Axiotypic.MachineLearning.Tests")>]
let ``a pipeline saved in one language predicts the same in a new process of the other``
    (writer: string)
    (reader: string)
    =
    task {
        let folder = Directory.CreateTempSubdirectory "axiotypic-pipeline-"

        try
            do! run writer "Save" folder.FullName
            do! run reader "Load" folder.FullName
        finally
            folder.Delete true
    }

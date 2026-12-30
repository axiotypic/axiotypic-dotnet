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

let private outputs (model: IBinaryClassificationModel) =
    Array.concat [ model.PredictLogOdds newRows; model.PredictProbabilities newRows; model.PredictLabels newRows ]

let private sparseOutputs (model: ISparseBinaryClassificationModel) =
    let rows = sparse newRows
    Array.concat [ model.PredictLogOdds rows; model.PredictProbabilities rows; model.PredictLabels rows ]

let private textOutputs (model: FittedTextClassificationPipeline<LogisticClassificationModel>) =
    Array.concat
        [ model.PredictLogOdds newDocuments; model.PredictProbabilities newDocuments; model.PredictLabels newDocuments ]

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

    let text =
        TextPipeline
            .Start(Transforms.CountWords())
            .Then(Transforms.ScaleSparse())
            .Then(plan)
            .Fit(documents, ReadOnlySpan targets)

    using (File.Create(Path.Combine(folder, "text.pipeline"))) text.Save
    File.WriteAllBytes(Path.Combine(folder, "text.bits"), bits (text.Predict newDocuments))

    let saveClassifier name (write: Stream -> unit) predictions =
        using (File.Create(Path.Combine(folder, name + ".pipeline"))) write
        File.WriteAllBytes(Path.Combine(folder, name + ".bits"), bits predictions)

    let labels = targets |> Array.map (fun target -> if target > 0. then rule.PositiveLabel else rule.NegativeLabel)
    let logistic = Classifiers.Logistic(0.3, rule)
    let classifier = start.Then(logistic).Fit(uneven, labels)
    saveClassifier "classifier" classifier.Save (outputs classifier)

    let sparseClassifier =
        SparsePipeline.Start(Transforms.ScaleSparse()).Then(logistic).Fit(sparse uneven, ReadOnlySpan labels)

    saveClassifier "sparseClassifier" sparseClassifier.Save (sparseOutputs sparseClassifier)
    let alone = logistic.Fit(sparse uneven, ReadOnlySpan labels)
    saveClassifier "classifierAlone" alone.Save (Array.append (outputs alone) (sparseOutputs alone))

    let words = TextPipeline.Start(Transforms.CountWords())
    let textClassifier = words.Then(logistic).Fit(documents, ReadOnlySpan labels)
    saveClassifier "textClassifier" textClassifier.Save (textOutputs textClassifier)

    let scaledTextClassifier = words.Then(Transforms.ScaleSparse()).Then(logistic).Fit(documents, ReadOnlySpan labels)

    saveClassifier "scaledTextClassifier" scaledTextClassifier.Save (textOutputs scaledTextClassifier)

    let plan = start.Then(Classifiers.PositiveShare(LabelRule(3., -2., 0.5, false)))
    let search = ThresholdSearch(ValidationScore.TotalCost(LabelRule(3., -2.), 1., 4.))
    let selected = Validation.SelectThreshold(plan, uneven, labels, Splits.KFold(2, shuffle = false), search)
    let probabilities = selected.ProbabilityModel.PredictProbabilities newRows
    saveClassifier "threshold" selected.Save (Array.append probabilities (selected.PredictLabels newRows))

    let levels = targets |> Array.mapi (fun row _ -> classes.Labels[row % classes.Count])
    let multinomial = Classifiers.MultinomialLogistic(classes, penalty = 0.3)
    let multiclass = start.Then(multinomial).Fit(uneven, levels)
    saveClassifier "multiclass" multiclass.Save (multiclassOutputs multiclass)
    let multiclassAlone = multinomial.Fit(uneven, levels)
    saveClassifier "multiclassAlone" multiclassAlone.Save (multiclassOutputs multiclassAlone)
    let tied = start.Then(Classifiers.ClassShares classes).Fit(uneven, levels)
    saveClassifier "tie" tied.Save (multiclassOutputs tied)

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

let private checkText folder =
    use file = File.OpenRead(Path.Combine(folder, "text.pipeline"))
    let model = TextPipeline.Load<SparseRidgeRegressionModel> file
    Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, "text.bits")), bits (model.Predict newDocuments))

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

    use file = File.OpenRead(Path.Combine(folder, "threshold.pipeline"))
    let model = Pipeline.LoadClassifier<PositiveShareClassificationModel> file
    Assert.Equal(LabelRule(3., -2., 0.5, true), model.LabelRule)
    let probabilities = model.PredictProbabilities newRows
    let labels = model.PredictLabels newRows
    Assert.All(probabilities, fun p -> Assert.Equal(0.5, p))
    Assert.All(labels, fun label -> Assert.Equal(3., label))
    let expected = File.ReadAllBytes(Path.Combine(folder, "threshold.bits"))
    Assert.Equal<byte>(expected, bits (Array.append probabilities labels))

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

[<Fact>]
let Save () =
    inFolder (fun folder ->
        saveAll folder
        Assert.Equal(34, Directory.GetFiles(folder).Length))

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
        checkText folder
        checkClassifiers folder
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

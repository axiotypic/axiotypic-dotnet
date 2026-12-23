// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# half of a check that a pipeline saved in one language gives the same predictions in the other.
/// PipelineExchangeTests.cs in the C# test project is the other half and describes the files.
module Axiotypic.Learning.FSharp.Tests.PipelineExchangeTests

open System
open System.Diagnostics
open System.IO
open System.Numerics.Tensors
open Axiotypic.Learning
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

let private targets = [| -3.; -1.; 3.; 5.; -3.; -1.; 3.; 5. |]

let private newRows =
    let large = Math.ScaleB(1., 100)
    matrix 2 [| large; -3. * large; 0.; 0.; 0.1; 0.7; 5.; -2. |]

let private bits (values: double[]) = values |> Array.collect (fun value -> BitConverter.GetBytes value)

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

let private check<'Model when 'Model :> IRegressionModel> folder name =
    use file = File.OpenRead(Path.Combine(folder, name + ".pipeline"))
    let pipeline = Pipeline.Load<'Model> file
    Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), bits (pipeline.Predict newRows))
    let wide = matrix 3 [| 1.; 2.; 3. |]
    Assert.Throws<ArgumentException>(fun () -> pipeline.Predict wide |> ignore) |> ignore

[<Fact>]
let Save () =
    inFolder (fun folder ->
        saveAll folder
        Assert.Equal(10, Directory.GetFiles(folder).Length))

[<Fact>]
let Load () =
    inFolder (fun folder ->
        if (sharedFolder ()).IsNone then saveAll folder

        check<RidgeRegressionModel> folder "ridge"
        check<RidgeRegressionModel> folder "solved"
        check<RidgeRegressionModel> folder "uneven"
        check<OrdinaryLeastSquaresRegressionModel> folder "leastSquares"
        check<MeanRegressionModel> folder "mean")

/// Runs one test above, or its C# twin, in a new process.
let private run (project: string) (test: string) (folder: string) =
    task {
        // Both projects have the same layout below their own folders.
        let assembly =
            Path.Combine(
                AppContext.BaseDirectory.Replace("Axiotypic.Learning.FSharp.Tests", project, StringComparison.Ordinal),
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
[<InlineData("Axiotypic.Learning.Tests", "Axiotypic.Learning.FSharp.Tests")>]
[<InlineData("Axiotypic.Learning.FSharp.Tests", "Axiotypic.Learning.Tests")>]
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

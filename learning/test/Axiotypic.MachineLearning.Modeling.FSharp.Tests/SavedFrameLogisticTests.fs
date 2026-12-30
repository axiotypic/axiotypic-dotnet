// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Modeling.FSharp.Tests.SavedFrameLogisticTests

open System
open System.Diagnostics
open System.IO
open Axiotypic.DataFrames
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Numerics.Serialization
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Xunit

let private rule = LabelRule(positiveLabel = 0., negativeLabel = 1., threshold = 0.4, tieIsPositive = false)

let private fit rule =
    let visits =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| 0.; 2.; nan; 2. |], "hours"),
            ReadOnlySeries.Create([| "A"; "B"; "A"; "B" |], "site"),
            ReadOnlySeries.Create([| 0.; 1.; 1.; 0. |], "returned")
        )

    let inputs =
        Features.Combine(
            Col.Named<float>("hours").ImputeMean().Standardize(),
            Col.Named<string>("site").Trim().Treatment(reference = "A", unknownLevel = "Other")
        )

    inputs.Then(Classifiers.Logistic(1., labelRule = rule)).Fit(visits, Col.Named<float>("returned"))

// The rules that use a median, a range and quartiles.
let private fitScaled () =
    let visits =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| 1.; 3.; nan; 5.; 7.; 900. |], "hours"),
            ReadOnlySeries.Create([| 20.; 80.; nan; 40.; 60.; 50. |], "age"),
            ReadOnlySeries.Create([| 0.; 1.; 1.; 0.; 1.; 0. |], "returned")
        )

    let inputs =
        Features.Combine(
            Col.Named<float>("hours").ImputeMedian().ScaleByInterquartileRange(),
            Col.Named<float>("age").ImputeMedian().ScaleByRange()
        )

    inputs.Then(Classifiers.Logistic(1., labelRule = rule)).Fit(visits, Col.Named<float>("returned"))

let private query =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " C "; "A"; " B " |], "site"),
        ReadOnlySeries.Create([| nan; 0.; 2. |], "hours"),
        ReadOnlySeries.Create([| 90.; nan; 30. |], "age")
    )

let private outputs (model: FittedFrameLogistic) =
    [| model.PredictLogOdds query; model.PredictProbabilities query; model.PredictLabels query |]
    |> Array.concat
    |> Array.collect BitConverter.GetBytes

[<Fact>]
let TheLoadedPredictorNeedsOnlyTheOriginalInputs () =
    use stream = new MemoryStream()
    let original = fit rule
    stream.WriteByte(42uy)
    original.Save(stream)
    stream.Position <- 1L
    let loaded = FittedFrameLogistic.Load(stream)
    Assert.Equal(stream.Length, stream.Position)
    Assert.True(stream.CanRead)
    Assert.Equal(original.LabelRule, loaded.LabelRule)
    Assert.Equal(SavedTrainingData.None, loaded.TrainingData)
    let predictor: IFramePredictor = loaded
    Assert.Equal<string>([| "hours"; "site" |], predictor.Inputs |> Seq.map _.Name)
    let buffer = Array.zeroCreate<float> query.RowCount
    predictor.PredictInto(query, Span buffer)
    Assert.Equal<float>(original.PredictProbabilities query, buffer)
    Assert.Equal<float>(buffer, predictor.Predict query)

    let limits = SavedFileLimits(MaxColumns = 2)
    stream.Position <- 1L
    Assert.Throws<FormatException>(fun () -> FittedFrameLogistic.Load(stream, limits) |> ignore) |> ignore
    Assert.Throws<NotSupportedException>(fun () -> loaded.Save(stream, limits)) |> ignore

let private checkTie tieIsPositive (stream: Stream) (expected: byte array) =
    let loaded = FittedFrameLogistic.Load stream
    let tied = loaded.PredictProbabilities(query)[0]
    Assert.Equal(1. - 0.516550, tied, 1e-6)
    Assert.Equal(LabelRule(0., 1., tied, tieIsPositive), loaded.LabelRule)
    Assert.Equal((if tieIsPositive then 0. else 1.), loaded.PredictLabels(query)[0])
    Assert.Equal<byte>(expected, outputs loaded)

// A reader sees only the fitted model and the three output arrays produced before saving.
[<Theory>]
[<InlineData(true)>]
[<InlineData(false)>]
let Exchange (tieIsPositive: bool) =
    let name = if tieIsPositive then ".positive" else ".negative"

    match Environment.GetEnvironmentVariable "AXIOTYPIC_FRAME_READ" with
    | null ->
        // The rule does not change the fit, so the first row then lies exactly on the threshold.
        let threshold = (fit rule).PredictProbabilities(query)[0]
        let original = fit (LabelRule(0., 1., threshold, tieIsPositive))
        let expected = outputs original
        use stream = new MemoryStream()
        original.Save(stream)
        match Environment.GetEnvironmentVariable "AXIOTYPIC_FRAME_WRITE" with
        | null -> ()
        | path ->
            File.WriteAllBytes(path + name, stream.ToArray())
            File.WriteAllBytes(path + name + ".bits", expected)

        stream.Position <- 0L
        checkTie tieIsPositive stream expected
    | path ->
        use stream = File.OpenRead(path + name)
        checkTie tieIsPositive stream (File.ReadAllBytes(path + name + ".bits"))

// The second model has the rules that use a median, a range and quartiles.
[<Fact>]
let ExchangeScaled () =
    let name = ".scaled"

    match Environment.GetEnvironmentVariable "AXIOTYPIC_FRAME_READ" with
    | null ->
        let original = fitScaled ()
        let expected = outputs original
        use stream = new MemoryStream()
        original.Save(stream)
        match Environment.GetEnvironmentVariable "AXIOTYPIC_FRAME_WRITE" with
        | null -> ()
        | path ->
            File.WriteAllBytes(path + name, stream.ToArray())
            File.WriteAllBytes(path + name + ".bits", expected)

        stream.Position <- 0L
        Assert.Equal<byte>(expected, outputs (FittedFrameLogistic.Load stream))
    | path ->
        use stream = File.OpenRead(path + name)
        let loaded = FittedFrameLogistic.Load stream
        Assert.Equal(rule, loaded.LabelRule)
        Assert.Equal<byte>(File.ReadAllBytes(path + name + ".bits"), outputs loaded)

let private run (project: string) (variable: string) (path: string) =
    task {
        let directory =
            AppContext.BaseDirectory.Replace(
                "Axiotypic.MachineLearning.Modeling.FSharp.Tests",
                project,
                StringComparison.Ordinal
            )

        let start =
            ProcessStartInfo(
                "dotnet",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            )

        start.Environment[variable] <- path
        start.ArgumentList.Add(Path.Combine(directory, project + ".dll"))
        start.ArgumentList.Add "--filter-method"
        start.ArgumentList.Add "*.SavedFrameLogisticTests.Exchange*"
        use child = nonNull (Process.Start start)
        let errors = child.StandardError.ReadToEndAsync()
        let! output = child.StandardOutput.ReadToEndAsync()
        let! errors = errors
        do! child.WaitForExitAsync()
        Assert.True((child.ExitCode = 0), $"{project} {variable} exited with {child.ExitCode}\n{output}\n{errors}")
    }

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("Axiotypic.MachineLearning.Modeling.Tests", "Axiotypic.MachineLearning.Modeling.FSharp.Tests")>]
[<InlineData("Axiotypic.MachineLearning.Modeling.FSharp.Tests", "Axiotypic.MachineLearning.Modeling.Tests")>]
let BothLanguagesPreserveAllThreeOutputsInANewProcess (writer: string) (reader: string) =
    task {
        let folder = Directory.CreateTempSubdirectory "axiotypic-frame-"
        try
            let path = Path.Combine(folder.FullName, "visits.model")
            do! run writer "AXIOTYPIC_FRAME_WRITE" path
            do! run reader "AXIOTYPIC_FRAME_READ" path
        finally
            folder.Delete true
    }

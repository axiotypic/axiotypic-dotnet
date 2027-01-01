// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Modeling.FSharp.Tests.SavedFrameMultinomialLogisticTests

open System
open System.IO
open Axiotypic.DataFrames
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Numerics.Serialization
open Axiotypic.Statistics
open Xunit

// The order is not alphabetical, so a reader that sorts the classes fails.
let private classes = ClassLabels("on time", "late", "missed")

let private fitTo (hours: float array) (sites: string array) (arrivals: string array) =
    let visits =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create(hours, "hours"),
            ReadOnlySeries.Create(sites, "site"),
            ReadOnlySeries.Create(arrivals, "arrival")
        )

    let inputs =
        Features.Combine(
            Col.Named<float>("hours").ImputeMean().Standardize(),
            Col.Named<string>("site").Trim().Treatment(reference = "A", unknownLevel = "Other")
        )

    inputs.Then(Classifiers.MultinomialLogistic(classes, penalty = 1.)).Fit(visits, Col.Named<string>("arrival"))

let private fit () =
    fitTo
        [| 0.; 2.; nan; 2.; 1.; 3. |]
        [| "A"; " B "; " A"; "B"; "A"; "B" |]
        [| "late"; "on time"; "missed"; "on time"; "late"; "missed" |]

// Every site has each outcome once, so the scores stay zero and every probability is exactly a third.
let private fitTie () =
    fitTo
        [| 1.; 1.; 1.; 3.; 3.; 3. |]
        [| "A"; "A"; "A"; "B"; "B"; "B" |]
        [| "late"; "missed"; "on time"; "on time"; "late"; "missed" |]

let private query =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " C "; "A"; " B " |], "site"),
        ReadOnlySeries.Create([| nan; 0.; 2. |], "hours")
    )

let private probabilities (model: FittedFrameMultinomialLogistic) =
    let values = Array.zeroCreate<float>(query.RowCount * model.Classes.Count)
    model.PredictProbabilitiesInto(query, Span values)
    values

let private bits model = probabilities model |> Array.collect BitConverter.GetBytes

[<Fact>]
let TheLoadedClassifierNeedsOnlyTheOriginalInputs () =
    use stream = new MemoryStream()
    let original = fit ()
    stream.WriteByte 42uy
    original.Save stream
    stream.Position <- 1L
    let loaded = FittedFrameMultinomialLogistic.Load stream
    Assert.Equal(stream.Length, stream.Position)
    Assert.True stream.CanRead
    Assert.Equal(original.Classes, loaded.Classes)
    Assert.Equal(SavedTrainingData.None, loaded.TrainingData)
    Assert.Equal<string>([| "hours"; "site" |], loaded.Inputs |> Seq.map _.Name)
    Assert.Equal<byte>(bits original, bits loaded)
    Assert.Equal<string>(original.PredictLabels query, loaded.PredictLabels query)

    let limits = SavedFileLimits(MaxColumns = 2)
    stream.Position <- 1L
    Assert.Throws<FormatException>(fun () -> FittedFrameMultinomialLogistic.Load(stream, limits) |> ignore) |> ignore
    Assert.Throws<NotSupportedException>(fun () -> loaded.Save(stream, limits)) |> ignore

let private check tie (stream: Stream) (expected: byte array) (labels: string array) =
    let loaded = FittedFrameMultinomialLogistic.Load stream
    Assert.Equal<string>([| "on time"; "late"; "missed" |], loaded.Classes.Labels)
    Assert.Equal<string>([| "hours"; "site" |], loaded.Inputs |> Seq.map _.Name)
    Assert.Equal<byte>(expected, bits loaded)
    Assert.Equal<string>(labels, loaded.PredictLabels query)
    let values = probabilities loaded

    if tie then
        Assert.All(values, fun value -> Assert.Equal(1. / 3., value))
        Assert.All(labels, fun label -> Assert.Equal("on time", label))
    else
        Assert.NotEqual(values[0], values[1])
        Assert.True((Array.distinct labels).Length > 1)

// A reader sees only the fitted model, and the probabilities and labels from before it was saved.
[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let Exchange (tie: bool) =
    let name = if tie then ".tie" else ".fit"

    match Environment.GetEnvironmentVariable "AXIOTYPIC_FRAME_READ" with
    | null ->
        let original = if tie then fitTie () else fit ()
        let expected = bits original
        let labels = original.PredictLabels query
        use stream = new MemoryStream()
        original.Save stream

        match Environment.GetEnvironmentVariable "AXIOTYPIC_FRAME_WRITE" with
        | null -> ()
        | path ->
            File.WriteAllBytes(path + name, stream.ToArray())
            File.WriteAllBytes(path + name + ".bits", expected)
            File.WriteAllLines(path + name + ".labels", labels)

        stream.Position <- 0L
        check tie stream expected labels
    | path ->
        use stream = File.OpenRead(path + name)
        check tie stream (File.ReadAllBytes(path + name + ".bits")) (File.ReadAllLines(path + name + ".labels"))

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("Axiotypic.MachineLearning.Modeling.Tests", "Axiotypic.MachineLearning.Modeling.FSharp.Tests")>]
[<InlineData("Axiotypic.MachineLearning.Modeling.FSharp.Tests", "Axiotypic.MachineLearning.Modeling.Tests")>]
let BothLanguagesPreserveTheClassesAndProbabilitiesInANewProcess (writer: string) (reader: string) =
    task {
        let folder = Directory.CreateTempSubdirectory "axiotypic-frame-"

        try
            let path = Path.Combine(folder.FullName, "visits.model")
            do! FrameExchange.run "SavedFrameMultinomialLogisticTests" writer "AXIOTYPIC_FRAME_WRITE" path
            // Two models, each with its probabilities and its labels.
            Assert.Equal(6, folder.GetFiles().Length)
            do! FrameExchange.run "SavedFrameMultinomialLogisticTests" reader "AXIOTYPIC_FRAME_READ" path
        finally
            folder.Delete true
    }

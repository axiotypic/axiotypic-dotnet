// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Modeling.FSharp.Tests.SavedFrameRidgeTests

open System
open System.IO
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Axiotypic.Numerics.Serialization
open Xunit

let private fit () =
    let data =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
            ReadOnlySeries.Create([| 0.; 2.; 0.; 2.; nan |], "hours"),
            ReadOnlySeries.Create([| 5.; 8.; 6.; 7.; 6. |], "score")
        )

    let features =
        Features.Combine(
            Col.Named<float>("hours").ImputeMean().Standardize(),
            Col.Named<string>("site").Trim().Treatment("A", unknownLevel = "other")
        )

    features.Then(Regressors.Ridge 1.).Fit(data, Col.Named<float>("score"))

[<Fact>]
let ReorderedRawColumnsGiveTheSameBitsAfterLoading () =
    let original = fit ()
    use stream = new MemoryStream()
    original.Save(stream)
    Assert.Equal(stream.Length, stream.Position)
    stream.Position <- 0L
    let loaded = FittedFrameRidge.Load(stream)
    Assert.True(stream.CanRead)
    Assert.Equal(SavedTrainingData.Derived, loaded.TrainingData)
    Assert.Equal(original.TrainingData, loaded.TrainingData)

    let query =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| " A "; "B"; " new " |], "site"),
            ReadOnlySeries.Create([| nan; 2.; 0. |], "hours")
        )

    let bits = Array.map BitConverter.DoubleToInt64Bits
    let buffer = Array.zeroCreate 3
    loaded.PredictInto(query, Span buffer)
    Assert.Equal<int64>(bits (original.Predict(query)), bits buffer)
    let categories = Assert.IsType<FittedTreatmentFeature>(loaded.Encoder.Features[1])
    Assert.Equal("other", categories.UnknownLevel)
    Assert.Equal("A", categories.ReferenceLevel)
    Assert.Equal<string>(
        [ "hours"; "site[B]"; "site[other]" ],
        [ for column in loaded.Encoder.Columns -> column.DisplayName ]
    )
    Assert.Equal(1., loaded.Encoder.Transform(query)[2, 2])

[<Fact>]
let ACallerNeedsOnlyTheSharedInterface () =
    let model = fit ()
    let predictor: IFramePredictor = model
    let inputs = [ for input in predictor.Inputs -> input.Name, input.ItemType, input.Roles ]

    Assert.Equal<(string * Type * PredictorInputRoles) list>(
        [ "hours", typeof<float>, PredictorInputRoles.Predictor; "site", typeof<string>, PredictorInputRoles.Predictor ],
        inputs
    )

    let query =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| " A "; "B" |], "site"),
            ReadOnlySeries.Create([| nan; 2. |], "hours")
        )

    Assert.Equal<float>(model.Predict query, predictor.Predict query)

[<Fact>]
let BothDirectionsApplyColumnLimitsAndLeaveTheStreamOpen () =
    let model = fit ()
    let limits = SavedFileLimits(MaxColumns = 2)
    use stream = new MemoryStream()
    Assert.Throws<NotSupportedException>(fun () -> model.Save(stream, limits)) |> ignore
    Assert.Equal(0L, stream.Length)
    model.Save(stream)
    stream.Position <- 0L
    Assert.Throws<FormatException>(fun () -> FittedFrameRidge.Load(stream, limits) |> ignore) |> ignore
    stream.SetLength(stream.Length - 1L)
    stream.Position <- 0L
    Assert.Throws<FormatException>(fun () -> FittedFrameRidge.Load(stream) |> ignore) |> ignore

[<Fact>]
let ExactSlopesPreserveTheInterceptWhenLargeProductsCancel () =
    // The columns have mean zero and scale one. With penalty 4, the slopes are 2 and 2/3.
    let x = [| -1.; -1.; 1.; 1.; -1.; -1.; 1.; 1. |]
    let y = [| -1.; 1.; -1.; 1.; -1.; 1.; -1.; 1. |]
    let score = Array.map2 (fun a b -> 1. + 3. * a + b) x y
    let rows =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create(x, "x"),
            ReadOnlySeries.Create(y, "y"),
            ReadOnlySeries.Create(score, "score")
        )

    let features =
        Features.Combine(
            Col.Named<float>("x").ImputeMean().Standardize(),
            Col.Named<float>("y").ImputeMean().Standardize()
        )

    let original = features.Then(Regressors.Ridge 4.).Fit(rows, Col.Named<float>("score"))
    let reload (model: FittedFrameRidge) =
        use stream = new MemoryStream()
        stream.WriteByte(42uy)
        model.Save(stream)
        stream.Position <- 1L
        FittedFrameRidge.Load(stream)

    // The large products cancel exactly. The intercept would be lost using just the rounded slopes.
    let large = Math.ScaleB(1., 100)
    let query =
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| -3. * large |], "y"), ReadOnlySeries.Create([| large |], "x"))

    let loaded = reload original
    Assert.Equal<float>([| 1. |], loaded.Predict(query))
    Assert.Equal<float>([| 1. |], (reload loaded).Predict(query))

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Learning.Modeling.FSharp.Tests.SavedFrameRidgeTests

open System
open System.IO
open Axiotypic.Learning
open Axiotypic.Learning.Modeling
open Axiotypic.Numerics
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
    Assert.Equal(1., loaded.Encoder.Transform(query)[2, 2])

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

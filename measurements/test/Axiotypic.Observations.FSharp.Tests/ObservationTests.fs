// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Observations.FSharp.Tests.ObservationTests

open System
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Measurements
open Axiotypic.Observations
open Axiotypic.Values.FSharp
open Axiotypic.Values.Units
open Xunit

let private practice =
    Variable.Quantity(
        DefinitionId("training.practice", 1),
        MeasurementScale.Ratio,
        KnownUnits.Minute,
        NumericDomain<decimal>(0M, 240M)
    )

[<Fact>]
let ``measured seconds are stored in minutes before checking bounds`` () =
    let recordSeconds (x: decimal<s>) =
        let input = DecimalQuantity(decimal x, KnownUnits.Second)
        Observation.RecordQuantity(practice, ObservationContext("case-7"), input)
    let first = recordSeconds 90M<s>
    Assert.Equal(1.5M, first.Value)
    let input = UnitBindings.ofDecimal UnitBindings.seconds 300M<s>
    let ok, observation, issue = Observation.TryRecordQuantity(practice, first.Context, input)
    Assert.True(ok)
    Assert.Null(issue)
    Assert.Equal(5M, (nonNull observation).Value)
    let failed, row, error =
        Observation.TryRecordQuantity(practice, first.Context, UnitBindings.ofDecimal UnitBindings.seconds 1M<s>)
    Assert.False(failed)
    Assert.Null(row)
    Assert.Equal(ConversionError.Inexact, (nonNull error).ConversionError.Value)

[<Fact>]
let ``a declared zero and a declined answer remain distinct in an array or sequence`` () =
    let choices = [| Category<byte>("no", 0uy, "No"); Category<byte>("yes", 10uy, "Yes") |]
    let frequency = Variable.Categorical(DefinitionId("answer", 1), MeasurementScale.Ordinal, choices)
    let context = ObservationContext("case-8", targetKey = "word-7", procedureKey = "protocol-2")
    let zero = Observation.RecordStored(frequency, context, 0uy)
    let skipped = Observation.Missing(frequency, context, MissingReason.Declined)
    Assert.Equal((true, 0uy), zero.TryGetValue())
    Assert.Equal((false, 0uy), skipped.TryGetValue())
    let rows = [| zero; skipped; zero |]
    let batch = ObservationBatch.Create(frequency, rows)
    rows[0] <- skipped
    Assert.Same(zero, batch[0])
    Assert.Equal(MissingReason.Declined, batch[1].Reason.Value)
    let copy = ObservationBatch.Create(frequency, seq { yield! batch })
    Assert.Equal(3, copy.Count)
    let ok, _, issue = Observation.TryRecordStored(frequency, context, 5uy)
    Assert.False(ok)
    Assert.Equal("OutOfDomain", (nonNull issue).Code)

[<Fact>]
let ``effective result and recording times retain distinct meanings`` () =
    let start = DateTimeOffset(1994, 3, 10, 11, 0, 0, TimeSpan.FromHours 1.0)
    let context =
        ObservationContext(
            "sample-9",
            effective = EffectiveTime.At start,
            resultAt = Nullable(start.AddMinutes 2.0),
            recordedAt = Nullable(start.AddDays 1.0)
        )
    let temperature =
        Variable.Quantity(
            DefinitionId("lab.temperature", 1),
            MeasurementScale.Interval,
            KnownUnits.Celsius,
            NumericDomain<decimal>(-80M, 25M)
        )
    let reading = Observation.RecordQuantity(temperature, context, DecimalQuantity(-5.2M, KnownUnits.Celsius))
    Assert.Equal(-5.2M, reading.Value)
    Assert.True((nonNull reading.Context.Effective).IsInstant)
    Assert.Equal(start.AddDays 1.0, reading.Context.RecordedAt.Value)

[<Fact>]
let ``typed batches and a mixed dataset share the version one fixture`` () =
    let limits = ObservationDatasetLimits(16384, 12, 10, 20, 2, 4)
    use file = IO.File.OpenRead(IO.Path.Combine(AppContext.BaseDirectory, "observations-v1.json"))
    let dataset = ObservationJson.ReadDataset(file, limits)
    let durations = dataset.Batches[0] :?> ObservationBatch<decimal>
    let ratings = dataset.Batches[1] :?> ObservationBatch<byte>
    Assert.Equal(MissingReason.NotCollected, durations[1].Reason.Value)
    Assert.Equal("word-8", ratings[0].Context.TargetKey)
    Assert.Equal(50uy, ratings[1].Value)
    Assert.Equal(TimeSpan.FromHours 1.0, (nonNull ratings[1].Context.Effective).Start.Offset)
    use singleBatch = new IO.MemoryStream()
    ObservationJson.WriteBatch(singleBatch, ratings)
    singleBatch.Position <- 0L
    let copy = ObservationJson.ReadBatch<byte>(singleBatch, dataset.Catalogue, ObservationJsonLimits(4096, 8, 2))
    Assert.Equal("attempt-2", copy[1].Context.RecordKey)
    use output = new IO.MemoryStream()
    let reordered = ObservationDataset.Create(dataset.Catalogue, copy, durations)
    ObservationJson.WriteDataset(output, reordered)
    output.Position <- 0L
    let restored = ObservationJson.ReadDataset(output, limits)
    Assert.Equal("word.clarity", restored.Batches[0].Definition.Id.Key)
    let timed = restored.Batches[1] :?> ObservationBatch<decimal>
    Assert.Equal(1.5M, timed[0].Value)

[<Fact>]
let ``a missing row still has to match the definition revision`` () =
    let later =
        Variable.Quantity(
            DefinitionId("training.practice", 2),
            MeasurementScale.Ratio,
            KnownUnits.Minute,
            NumericDomain<decimal>(0M, 240M)
        )
    let row = Observation.Missing(later, ObservationContext("case"), MissingReason.Unknown)
    let failure =
        Assert.Throws<ObservationBatchException>(fun () -> ObservationBatch.Create(practice, [| row |]) |> ignore)
    Assert.Equal(0, failure.Index)

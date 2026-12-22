// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Measurements.Numerics.FSharp.Tests.ProjectionTests

open System
open System.IO
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Measurements
open Axiotypic.Measurements.Numerics
open Axiotypic.Observations
open Axiotypic.Numerics
open Axiotypic.Numerics.FSharp
open Axiotypic.Values.FSharp
open Axiotypic.Values.Units
open Xunit

[<Fact>]
let ``survey arrays preserve ordering and unused levels`` () =
    let frequency =
        Variable.Categorical(
            DefinitionId("survey.frequency", 1),
            MeasurementScale.Ordinal,
            [|
                Category("never", 40uy, "Never")
                Category("sometimes", 10uy, "Sometimes")
                Category("often", 70uy, "Often")
            |]
        )
    let result = MeasuredColumn.Bind(frequency, [| 40uy; 70uy |], "frequency")
    Assert.Equal<int>([| 1; 0; 1 |], result.CategoryCounts())
    Assert.Equal(40uy, result.Series.CategoryMedian())
    let ok, median = result.TryQuantile(0.5)
    Assert.True(ok)
    Assert.Equal(40uy, median)

[<Fact>]
let ``measured means use the storage unit before attaching a measure`` () =
    let definition =
        Variable.Quantity(
            DefinitionId("duration", 1),
            MeasurementScale.Ratio,
            KnownUnits.Minute,
            NumericDomain(0M, 240M)
        )
    let record key elapsed =
        Observation.RecordQuantity(
            definition,
            ObservationContext(key),
            UnitBindings.ofDecimal UnitBindings.seconds elapsed
        )
    let batch =
        ObservationBatch.Create(
            definition,
            [|
                record "a" 90M<s>
                Observation.Missing(definition, ObservationContext("b"), MissingReason.Declined)
                record "c" 30M<s>
            |]
        )
    let exact = MeasuredColumn.Project(batch, "elapsed", MissingPolicy.Omit)
    let unit = nonNull exact.SourceDefinition.StorageUnit
    let durations: decimal<s> array =
        exact.Values
        |> Seq.map (fun amount -> UnitBindings.inExact UnitBindings.seconds (DecimalQuantity(amount, unit)))
        |> Seq.toArray
    let average: decimal<s> = Measured.meanDecimal durations
    Assert.Equal(60M<s>, average)
    Assert.Equal<int>([| 0; 2 |], exact.SourceIndices)
    Assert.Equal(MissingReason.Declined, batch[exact.Exclusions[0].SourceIndex].Reason.Value)
    let approximate = MeasuredColumn.ProjectDouble(batch, "estimate", MissingPolicy.Omit)
    Assert.Equal(ProjectionPrecision.Approximate, approximate.Precision)
    let frame = MeasuredFrame.Create(exact, approximate)
    Assert.Equal(2, frame.Data.Count)

[<Fact>]
let ``shared observation fixture retains attempts and validity`` () =
    use input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "observations-v1.json"))
    let dataset = ObservationJson.ReadDataset(input, ObservationDatasetLimits(16384, 12, 2, 3, 2, 4))
    let durations = dataset.Batches[0] :?> ObservationBatch<decimal>
    let ratings = dataset.Batches[1] :?> ObservationBatch<byte>
    let elapsed = MeasuredColumn.Project(durations, "duration", MissingPolicy.Preserve)
    let validity = nonNull elapsed.Present
    Assert.True(validity[0])
    Assert.False(validity[1])
    let attempts = MeasuredColumn.Project(ratings, "rating", MissingPolicy.Reject, [| false; true |])
    Assert.Equal("attempt-2", ratings[attempts.SourceIndices[0]].Context.RecordKey)
    Assert.Equal(50uy, attempts.Values[0])
    let count = Variable.Numeric(DefinitionId("count", 1), MeasurementScale.Absolute, NumericDomain(0, 10))
    let answers = MeasuredColumn.Project(count, [| 0; 42 |], [| true; false |], "count", MissingPolicy.Omit)
    Assert.Equal(0, Assert.Single(answers.Values))

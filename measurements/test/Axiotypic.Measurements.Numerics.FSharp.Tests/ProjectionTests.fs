// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Measurements.Numerics.FSharp.Tests.ProjectionTests

open System
open System.IO
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Measurements
open Axiotypic.Measurements.Numerics
open Axiotypic.Observations
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.FSharp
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
    let found, observed = result.TryObservedQuantile(0.5)
    Assert.True(found)
    Assert.Equal(median, observed)

[<Fact>]
let ``present values distinguish a missing answer from zero and quantiles name the rule`` () =
    let score = Variable.Numeric(DefinitionId("score", 1), MeasurementScale.Interval, NumericDomain(0.0, 10.0))
    let project values present = MeasuredColumn.Project(score, values, present, "score", MissingRowHandling.Preserve)
    let missing = project [| 10.0; 0.0 |] [| true; false |]
    let zero = project [| 10.0; 0.0 |] [| true; true |]
    Assert.Equal(10.0, missing.PresentValues().Mean<float>())
    Assert.Equal(5.0, zero.PresentValues().Mean<float>())
    let empty = project [||] [||]
    let absent = project [| 0.0 |] [| false |]
    Assert.Empty(empty.PresentValues())
    Assert.Empty(absent.PresentValues())
    for column in [ empty; absent; missing ] do
        let ok, _ = column.TryObservedQuantile(0.5)
        Assert.False(ok)
    let pair = project [| 1.0; 2.0 |] [| true; true |]
    let ok, observed = pair.TryObservedQuantile(0.5)
    Assert.True(ok)
    Assert.Equal(1.0, observed)
    Assert.Equal(observed, pair.Values.Quantile<float>(0.5, QuantileMethod.InvertedCdf))
    Assert.Equal(1.5, pair.Values.Quantile<float>(0.5, QuantileMethod.Linear))

[<Fact>]
let ``complete cases require aligned attempts and keep the original row indices`` () =
    let count = Variable.Numeric(DefinitionId("count", 1), MeasurementScale.Absolute, NumericDomain(0, 10))
    let batch values =
        values
        |> Array.mapi (fun i value ->
            let context = ObservationContext("case", $"attempt-{i}")
            match value with
            | Some n -> Observation.RecordStored(count, context, n)
            | None -> Observation.Missing(count, context, MissingReason.Unknown))
        |> fun rows -> ObservationBatch.Create(count, rows)
    let x = batch [| Some 1; None; Some 4; Some 9 |]
    let y = batch [| Some 2; Some 5; None; Some 10 |]
    let keys (rows: ObservationBatch<int>) =
        rows |> Seq.map (fun row -> row.Context.CaseKey, row.Context.RecordKey) |> Seq.toArray
    Assert.True(keys x = keys y)
    let frame =
        MeasuredFrame.CreateCompleteCases(
            MeasuredColumn.Project(x, "x", MissingRowHandling.Preserve),
            MeasuredColumn.Project(y, "y", MissingRowHandling.Omit)
        )
    Assert.Equal<int>([| 0; 3 |], frame.Columns[0].SourceIndices)
    Assert.Equal<int>([| 0; 3 |], frame.Columns[1].SourceIndices)
    let last = frame.Data.Rows[1]
    Assert.Equal(9, last[0].ToInt32())
    Assert.Equal(10, last[1].ToInt32())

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
    let exact = MeasuredColumn.Project(batch, "elapsed", MissingRowHandling.Omit)
    let unit = nonNull exact.SourceDefinition.StorageUnit
    let durations: decimal<s> array =
        exact.Values
        |> Seq.map (fun amount -> UnitBindings.inExact UnitBindings.seconds (DecimalQuantity(amount, unit)))
        |> Seq.toArray
    let average: decimal<s> = Measured.meanDecimal durations
    Assert.Equal(60M<s>, average)
    Assert.Equal<int>([| 0; 2 |], exact.SourceIndices)
    Assert.Equal(MissingReason.Declined, batch[exact.Exclusions[0].SourceIndex].Reason.Value)
    let approximate = MeasuredColumn.ProjectDouble(batch, "estimate", MissingRowHandling.Omit)
    Assert.Equal(ProjectionPrecision.Approximate, approximate.Precision)
    let frame = MeasuredFrame.Create(exact, approximate)
    Assert.Equal(2, frame.Data.Count)

[<Fact>]
let ``shared observation fixture retains attempts and validity`` () =
    use input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "observations-v1.json"))
    let dataset = ObservationJson.ReadDataset(input, ObservationDatasetLimits(16384, 12, 2, 3, 2, 4))
    let durations = dataset.Batches[0] :?> ObservationBatch<decimal>
    let ratings = dataset.Batches[1] :?> ObservationBatch<byte>
    let elapsed = MeasuredColumn.Project(durations, "duration", MissingRowHandling.Preserve)
    let validity = nonNull elapsed.Present
    Assert.True(validity[0])
    Assert.False(validity[1])
    let attempts = MeasuredColumn.Project(ratings, "rating", MissingRowHandling.Reject, [| false; true |])
    Assert.Equal("attempt-2", ratings[attempts.SourceIndices[0]].Context.RecordKey)
    Assert.Equal(50uy, attempts.Values[0])
    let count = Variable.Numeric(DefinitionId("count", 1), MeasurementScale.Absolute, NumericDomain(0, 10))
    let answers = MeasuredColumn.Project(count, [| 0; 42 |], [| true; false |], "count", MissingRowHandling.Omit)
    Assert.Equal(0, Assert.Single(answers.Values))

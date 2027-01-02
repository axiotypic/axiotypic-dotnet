// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Measurements
open Axiotypic.Measurements.Numerics
open Axiotypic.Statistics.FSharp
open Axiotypic.Observations
open Axiotypic.Values.FSharp
open Axiotypic.Values.Units

let practice =
    Variable.Quantity(
        DefinitionId("practice", 1),
        MeasurementScale.Ratio,
        KnownUnits.Minute,
        NumericDomain<decimal>(0M, 240M)
    )

let record key (elapsed: decimal<s>) =
    let quantity = UnitBindings.ofDecimal UnitBindings.seconds elapsed
    Observation.RecordQuantity(practice, ObservationContext(key), quantity)

let batch =
    ObservationBatch.Create(
        practice,
        [|
            record "a" 90M<s>
            Observation.Missing(practice, ObservationContext("b"), MissingReason.Declined)
            record "c" 30M<s>
        |]
    )

let projection = MeasuredColumn.Project(batch, "practice", MissingRowHandling.Omit)
let unit = nonNull projection.SourceDefinition.StorageUnit
let seconds =
    projection.Values
    |> Seq.map (fun x -> UnitBindings.inExact UnitBindings.seconds (DecimalQuantity(x, unit)))
    |> Seq.toArray
let mean: decimal<s> = Measured.meanDecimal seconds

if
    mean <> 60M<s>
    || projection.Values[0] <> 1.5M
    || Seq.toList projection.SourceIndices <> [ 0; 2 ]
    || batch[projection.Exclusions[0].SourceIndex].Reason.Value <> MissingReason.Declined
then
    failwith "Unexpected measured mean, unit conversion or missing observation."

#if CHECK_UNIT_MISMATCH
let invalid = UnitBindings.ofDecimal UnitBindings.minutes 90M<s>
#endif

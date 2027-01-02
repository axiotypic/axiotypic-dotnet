#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Content
open Axiotypic.Measurements
open Axiotypic.Measurements.Numerics
open Axiotypic.Observations
open Axiotypic.Statistics
open Axiotypic.Statistics.FSharp
open Axiotypic.Values.FSharp
open Axiotypic.Values.Units

let duration =
    Variable.Quantity(
        DefinitionId("practice", 1),
        MeasurementScale.Ratio,
        KnownUnits.Minute,
        NumericDomain<decimal>(0M, 240M)
    )
let batch =
    ObservationBatch.Create(
        duration,
        [|
            Observation.Missing(duration, ObservationContext("case-1"), MissingReason.Declined)
            Observation.RecordQuantity(duration, ObservationContext("case-2"), DecimalQuantity(90M, KnownUnits.Second))
        |]
    )

// Leave out the missing row. The indices still lead back to the batch.
let result = MeasuredColumn.Project(batch, "duration", MissingRowHandling.Omit)
let minutes = result.Values.Mean<decimal>()
let context = batch[result.SourceIndices[0]].Context
let reason = batch[result.Exclusions[0].SourceIndex].Reason

// Check the unit in the definition and recover measured seconds. The mean is None when no duration remains.
let meanSeconds (column: ColumnProjection<decimal>) : decimal<s> option =
    let unit = nonNull column.SourceDefinition.StorageUnit
    let seconds =
        column.Values
        |> Seq.map (fun amount -> UnitBindings.inExact UnitBindings.seconds (DecimalQuantity(amount, unit)))
        |> Seq.toArray
    if seconds.Length = 0 then None else Some(Measured.meanDecimal seconds)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Mean: {minutes} minutes, from {context.CaseKey}"
    page.WriteLineFormat $"Left out: row {result.Exclusions[0].SourceIndex} ({reason})"

    match meanSeconds result with
    | Some seconds -> page.WriteLineFormat $"Mean: {decimal seconds:``0.##``} seconds"
    | None -> page.WriteLine "No recorded durations"

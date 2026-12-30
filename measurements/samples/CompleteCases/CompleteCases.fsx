#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Measurements
open Axiotypic.Measurements.Numerics
open Axiotypic.Observations

let count = Variable.Numeric(DefinitionId("count", 1), MeasurementScale.Absolute, NumericDomain(0, 10))
let record values =
    let rows =
        values
        |> List.mapi (fun index value ->
            let context = ObservationContext("case-7", recordKey = $"attempt-{index + 1}")
            match value with
            | Some present -> Observation.RecordStored(count, context, present)
            | None -> Observation.Missing(count, context, MissingReason.Unknown))
    ObservationBatch.Create(count, rows)
let predictor = record [ Some 1; None; Some 4; Some 9 ]
let response = record [ Some 2; Some 5; None; Some 10 ]

// Check that each position holds the same attempt of the same case in both batches. One case has several
// attempts, so the record key is part of its identity.
let key (row: Observation<int>) = row.Context.CaseKey, nonNull row.Context.RecordKey
let keys (batch: ObservationBatch<int>) = batch |> Seq.map key |> Seq.toArray
if keys predictor <> keys response then invalidOp "Case or attempt order differs."

// Keep the rows with a value in both columns.
let x = MeasuredColumn.Project(predictor, "x", MissingPolicy.Omit)
let y = MeasuredColumn.Project(response, "y", MissingPolicy.Omit)
let frame = MeasuredFrame.CreateCompleteCases(x, y)
let indices = frame.Columns[0].SourceIndices

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteTable(
        indices,
        ContentColumn("Source row", fun i -> i),
        ContentColumn("Attempt", fun i -> predictor[i].Context.RecordKey),
        ContentColumn("Predictor", fun i -> predictor[i].Value),
        ContentColumn("Response", fun i -> response[i].Value)
    )

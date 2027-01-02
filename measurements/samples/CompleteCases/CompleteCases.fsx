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

let record key values =
    let count = Variable.Numeric(DefinitionId(key, 1), MeasurementScale.Absolute, NumericDomain(0, 10))
    let rows =
        values
        |> List.map (fun (attempt, value) ->
            let context = ObservationContext("case-7", recordKey = attempt)
            match value with
            | Some present -> Observation.RecordStored(count, context, present)
            | None -> Observation.Missing(count, context, MissingReason.Unknown))
    ObservationBatch.Create(count, rows)
let predictor = record "predictor" [ "a", Some 1; "b", None; "c", Some 4; "d", Some 9 ]
let response = record "response" [ "a", Some 2; "b", Some 5; "c", None; "d", Some 10 ]

// Match the recorded keys before projection removes rows. One case has several attempts.
let key (row: Observation<int>) = row.Context.CaseKey, nonNull row.Context.RecordKey
let keys (batch: ObservationBatch<int>) = batch |> Seq.map key |> Seq.toArray
let attempts = keys predictor
if Array.distinct attempts <> attempts || attempts <> keys response then
    invalidOp "Case and attempt keys must be unique and in the same order."

// Keep the rows with a value in both columns.
let x = MeasuredColumn.Project(predictor, "x", MissingRowHandling.Omit)
let y = MeasuredColumn.Project(response, "y", MissingRowHandling.Omit)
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

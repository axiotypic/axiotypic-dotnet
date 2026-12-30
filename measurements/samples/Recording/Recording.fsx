#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Measurements
open Axiotypic.Observations
open Axiotypic.Values.Units

// Record 90 seconds of practice, and a case with no result. The definition stores minutes.
let practice =
    Variable.Quantity(
        DefinitionId("training.practice", 1),
        MeasurementScale.Ratio,
        KnownUnits.Minute,
        NumericDomain<decimal>(0M, 240M)
    )

let start = DateTimeOffset(2026, 1, 8, 9, 0, 0, TimeSpan.Zero)
let context =
    ObservationContext(
        "case-7",
        recordKey = "entry-1",
        effective = EffectiveTime.During(start, start.AddSeconds 90.0),
        sourceKey = "timer-1",
        recordedAt = Nullable(start.AddMinutes 5.0)
    )
let first = Observation.RecordQuantity(practice, context, DecimalQuantity(90M, KnownUnits.Second))
let absent = Observation.Missing(practice, ObservationContext("case-8"), MissingReason.NotCollected)
let durations = ObservationBatch.Create(practice, [| first; absent |])

// Record the answer to a survey question, and a respondent who declined to answer.
let item =
    Variable.Categorical(
        DefinitionId("survey.frequency", 1),
        MeasurementScale.Ordinal,
        [|
            Category<byte>("never", 40uy, "Never")
            Category<byte>("sometimes", 10uy, "Sometimes")
            Category<byte>("often", 70uy, "Often")
        |]
    )
let asked = ObservationContext("case-7", targetKey = "item-1", procedureKey = "survey-v1")
let answer = Observation.RecordStored(item, asked, 10uy)
let skipped = Observation.Missing(item, ObservationContext("case-8"), MissingReason.Declined)
let responses = ObservationBatch.Create(item, [| answer; skipped |])

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Practice: {first.Value} minutes, {durations.Count} rows"
    page.WriteTable(
        responses,
        ContentColumn("Case", _.Context.CaseKey),
        ContentColumn("Code", fun row -> if row.HasValue then box row.Value else null),
        ContentColumn("Missing reason", _.Reason)
    )

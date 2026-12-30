#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Observations/Axiotypic.Observations.csproj
#:project ../../../content/src/Axiotypic.Content/Axiotypic.Content.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Measurements;
using Axiotypic.Observations;
using Axiotypic.Values.Units;

// Record 90 seconds of practice, and a case with no result. The definition stores minutes.
var practice = Variable.Quantity(
    new DefinitionId("training.practice", 1),
    MeasurementScale.Ratio,
    KnownUnits.Minute,
    new NumericDomain<decimal>(0m, 240m));

var start = new DateTimeOffset(2026, 1, 8, 9, 0, 0, TimeSpan.Zero);
var context = new ObservationContext(
    "case-7",
    recordKey: "entry-1",
    effective: EffectiveTime.During(start, start.AddSeconds(90)),
    sourceKey: "timer-1",
    recordedAt: start.AddMinutes(5));
var first = Observation.RecordQuantity(practice, context, new DecimalQuantity(90m, KnownUnits.Second));
var absent = Observation.Missing(practice, new ObservationContext("case-8"), MissingReason.NotCollected);
var durations = ObservationBatch.Create(practice, first, absent);

// Record the answer to a survey question, and a respondent who declined to answer.
var item = Variable.Categorical(
    new DefinitionId("survey.frequency", 1),
    MeasurementScale.Ordinal,
    new Category<byte>("never", 40, "Never"),
    new Category<byte>("sometimes", 10, "Sometimes"),
    new Category<byte>("often", 70, "Often"));
var asked = new ObservationContext("case-7", targetKey: "item-1", procedureKey: "survey-v1");
var answer = Observation.RecordStored(item, asked, (byte)10);
var skipped = Observation.Missing(item, new ObservationContext("case-8"), MissingReason.Declined);
var responses = ObservationBatch.Create(item, answer, skipped);

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"Practice: {first.Value} minutes, {durations.Count} rows");
page.WriteTable(responses,
    new("Case", row => row.Context.CaseKey),
    new("Code", row => row.HasValue ? row.Value : null),
    new("Missing reason", row => row.Reason));

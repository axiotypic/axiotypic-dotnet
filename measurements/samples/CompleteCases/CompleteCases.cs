#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Measurements.Numerics/Axiotypic.Measurements.Numerics.csproj
#:project ../../src/Axiotypic.Observations/Axiotypic.Observations.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Measurements;
using Axiotypic.Measurements.Numerics;
using Axiotypic.Observations;

var count = Variable.Numeric(
    new DefinitionId("count", 1), MeasurementScale.Absolute, new NumericDomain<int>(0, 10));
var predictor = Record(1, null, 4, 9);
var response = Record(2, 5, null, 10);

// Check that each position holds the same attempt of the same case in both batches.
if (!predictor.Select(Key).SequenceEqual(response.Select(Key)))
{
    throw new InvalidOperationException("Case or attempt order differs.");
}

// Keep the rows with a value in both columns.
var x = MeasuredColumn.Project(predictor, "x", MissingPolicy.Omit);
var y = MeasuredColumn.Project(response, "y", MissingPolicy.Omit);
var frame = MeasuredFrame.CreateCompleteCases(x, y);
var indices = frame.Columns[0].SourceIndices;

using var page = new ConsoleContentWriter(Console.Out);
page.WriteTable(indices,
    new("Source row", i => i),
    new("Attempt", i => predictor[i].Context.RecordKey),
    new("Predictor", i => predictor[i].Value),
    new("Response", i => response[i].Value));

// One case has several attempts, so the record key is part of its identity.
static (string, string) Key(Observation<int> row) =>
    (row.Context.CaseKey, row.Context.RecordKey ?? throw new InvalidOperationException("Missing attempt key."));

ObservationBatch<int> Record(params int?[] values) => ObservationBatch.Create(count, values.Select((value, index) =>
{
    var context = new ObservationContext("case-7", recordKey: $"attempt-{index + 1}");
    return value is { } present
        ? Observation.RecordStored(count, context, present)
        : Observation.Missing(count, context, MissingReason.Unknown);
}));

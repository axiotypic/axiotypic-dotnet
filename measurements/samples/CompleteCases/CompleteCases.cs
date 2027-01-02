#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Measurements.Numerics/Axiotypic.Measurements.Numerics.csproj
#:project ../../src/Axiotypic.Observations/Axiotypic.Observations.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Measurements;
using Axiotypic.Measurements.Numerics;
using Axiotypic.Observations;

var predictor = Record("predictor", ("a", 1), ("b", null), ("c", 4), ("d", 9));
var response = Record("response", ("a", 2), ("b", 5), ("c", null), ("d", 10));

// Match the recorded keys before projection removes rows.
var keys = predictor.Select(Key).ToArray();
if (keys.Distinct().Count() != keys.Length || !keys.SequenceEqual(response.Select(Key)))
{
    throw new InvalidOperationException("Case and attempt keys must be unique and in the same order.");
}

// Keep the rows with a value in both columns.
var x = MeasuredColumn.Project(predictor, "x", MissingRowHandling.Omit);
var y = MeasuredColumn.Project(response, "y", MissingRowHandling.Omit);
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

static ObservationBatch<int> Record(string key, params (string Attempt, int? Value)[] rows)
{
    var count = Variable.Numeric(new DefinitionId(key, 1), MeasurementScale.Absolute, new NumericDomain<int>(0, 10));
    return ObservationBatch.Create(count, rows.Select(row =>
    {
        var context = new ObservationContext("case-7", recordKey: row.Attempt);
        return row.Value is { } present
            ? Observation.RecordStored(count, context, present)
            : Observation.Missing(count, context, MissingReason.Unknown);
    }));
}

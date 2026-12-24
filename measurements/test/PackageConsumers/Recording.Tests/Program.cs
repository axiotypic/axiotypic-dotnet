// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Axiotypic.Measurements;
using Axiotypic.Observations;
using Axiotypic.Values.Units;

if (JsonSerializer.IsReflectionEnabledByDefault)
{
    throw new InvalidOperationException("Expected reflection-free JSON.");
}

var limits = new ObservationDatasetLimits(16384, 12, 2, 3, 2, 4);
using var source = typeof(Program).Assembly.GetManifestResourceStream("observations-v1.json")
    ?? throw new InvalidOperationException("The program does not hold the archived results.");
var dataset = ObservationJson.ReadDataset(source, limits);
var practice = dataset.Catalog.Resolve<decimal>(new DefinitionId("training.practice", 1));
var start = new DateTimeOffset(2026, 1, 8, 9, 0, 0, TimeSpan.Zero);
var context = new ObservationContext("case-7", "entry-1", EffectiveTime.During(start, start.AddSeconds(90)),
    sourceKey: "timer-1", recordedAt: start.AddMinutes(5));
var recorded = Observation.RecordQuantity(practice, context, new DecimalQuantity(90m, KnownUnits.Second));
var missing = Observation.Missing(practice, new ObservationContext("case-8", "entry-3"), MissingReason.NotCollected);
var batch = ObservationBatch.Create(practice, [recorded, missing]);
var durations = (ObservationBatch<decimal>)dataset.Batches[0];
if (durations.Count != 2 || durations[0].Context != context || durations[0].Value != 1.5m ||
    durations[1].Context != missing.Context || durations[1].Reason != missing.Reason)
{
    throw new InvalidOperationException("The archived results and new recordings disagree.");
}

using var output = new MemoryStream();
ObservationJson.WriteDataset(output, ObservationDataset.Create(dataset.Catalog, batch, dataset.Batches[1]));
output.Position = 0;
var copy = ObservationJson.ReadDataset(output, limits);
var elapsed = (ObservationBatch<decimal>)copy.Batches[0];
var attempts = (ObservationBatch<byte>)copy.Batches[1];
var instant = new DateTimeOffset(2026, 1, 8, 10, 0, 0, TimeSpan.FromHours(1)).AddTicks(1234567);
if (elapsed[0].Value != 1.5m || elapsed[0].Context != context || elapsed[1].Reason != MissingReason.NotCollected ||
    attempts.Definition.Id != new DefinitionId("word.clarity", 2) || attempts.Count != 2 ||
    attempts[0].Context.RecordKey != "attempt-1" || attempts[1].Context.RecordKey != "attempt-2")
{
    throw new InvalidOperationException("Dataset exchange lost a result, missing reason or attempt.");
}

foreach (var attempt in attempts)
{
    var row = attempt.Context;
    if (row.SourceKey != "session-4" || row.CaseKey != "case-7" || row.TargetKey != "word-8" ||
        row.ProcedureKey != "elicitation-2" || row.Effective?.Start.EqualsExact(instant) != true || attempt.Value != 50)
    {
        throw new InvalidOperationException("The rating, source, procedure, target or timestamp changed.");
    }
}

// Every form of this program must write the same file.
Console.WriteLine(Encoding.UTF8.GetString(output.ToArray()));

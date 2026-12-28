# Axiotypic.Observations

Record one present or explicitly missing result against a resolved `Axiotypic.Measurements` variable. The definition
supplies the meaning, storage type, domain and optional unit. The observation supplies the case, context and result.

Install it from the Axiotypic feed on feedz.io. It targets .NET 11 and brings in `Axiotypic.Measurements` at the
same version, as every Axiotypic package shares one version. Existing version 1 batches and datasets remain readable.
Projects that pin both packages should update them together.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** The package is not tested without it. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Record a quantity

```csharp
using System;
using Axiotypic.Measurements;
using Axiotypic.Observations;
using Axiotypic.Values.Units;

var practice = Variable.Quantity(
    new DefinitionId("training.practice", 1),
    MeasurementScale.Ratio, KnownUnits.Minute,
    new NumericDomain<decimal>(0m, 240m));

var start = new DateTimeOffset(2026, 1, 8, 9, 0, 0, TimeSpan.Zero);
var context = new ObservationContext("case-7", recordKey: "entry-1",
    effective: EffectiveTime.During(start, start.AddSeconds(90)),
    sourceKey: "timer-1", recordedAt: start.AddMinutes(5));

var first = Observation.RecordQuantity(practice, context,
    new DecimalQuantity(90m, KnownUnits.Second));
var absent = Observation.Missing(practice, new ObservationContext("case-8"),
    MissingReason.NotCollected);

var batch = ObservationBatch.Create(practice, first, absent);
Console.WriteLine(first.Value); // 1.5 in the storage unit (minutes)
Console.WriteLine(absent.HasValue); // False
```

`RecordQuantity` converts exactly before checking the domain. A 300-second input therefore fits a 240-minute
maximum. One second requires rounding in decimal minutes. If the protocol permits an approximation, call
`UnitConverter.ConvertRounded` explicitly and keep the input, policy and source revision in the import log. Use
`RecordStored` for a value already in its declared representation, including category codes and unitless scores.

`TryRecordQuantity` and `TryRecordStored` return false, a null observation and a `ValidationIssue` on data errors.
Inspect the issue's code, path and definition ID. A failed conversion also carries the original `ConversionError`.
Null inputs throw. Exceptions from a custom domain's membership test reach the caller.

## Work with missing responses in F#

```fsharp
open Axiotypic.Measurements
open Axiotypic.Observations

let choices =
    [| Category<byte>("never", 40uy, "Never")
       Category<byte>("sometimes", 10uy, "Sometimes")
       Category<byte>("often", 70uy, "Often") |]
let item = Variable.Categorical(DefinitionId("survey.frequency", 1), MeasurementScale.Ordinal, choices)
let context = ObservationContext("case-7", targetKey = "item-1", procedureKey = "survey-v1")
let answer = Observation.RecordStored(item, context, 10uy)
let skipped = Observation.Missing(item, ObservationContext("case-8"), MissingReason.Declined)
let responses = ObservationBatch.Create(item, [| answer; skipped |])

for row in responses do
    match row.TryGetValue() with
    | true, value -> printfn "Code %d" value
    | false, _ -> printfn "Missing (%A)" row.Reason.Value
```

F# can call the shared API directly. For a statically checked quantity, the optional `Axiotypic.Values.FSharp` package
at the same version supplies bindings such as `UnitBindings.ofDecimal UnitBindings.seconds 90M<s>`. Pass the resulting
runtime quantity to `Observation.RecordQuantity`.

Zero, false and the first category are ordinary answers. Missing reasons are `Unknown`, `Declined`, `NotApplicable` and
`NotCollected`. Accessing `Value` on a missing row throws. An absent row carries no information about the reason.

## Preserve context and attempts

The case key is required. Omit unknown optional keys and timestamps. Use `EffectiveTime.At` for an instant, or `During`
for a half-open interval that includes its start and excludes its end. `ResultAt` records when the result became
available. `RecordedAt` records when it was entered. These times are independent. Comparisons use absolute instants.
JSON preserves the original offsets and ticks.

Batches copy the sequence of observation references. They preserve order, duplicates and missing rows. Every row needs
the same definition ID and a compatible representation. An `ObservationBatchException` gives the zero-based index of the
first invalid row. Empty batches retain their definition. Supply immutable custom values or copy them before recording.

A source and record key can identify a correction. The importer decides whether to replace,
retain or reject it. Two attempts can share a case, target, timestamp and result. Aggregating
their values requires a rule from the recording protocol.

## Project a batch for analysis

With the optional `Axiotypic.Measurements.Numerics` package at the same version, pass a batch directly to
`MeasuredColumn.Project(batch, "practice", MissingPolicy.Omit)`. Each output position maps back to the original
observation through `SourceIndices`. Look up a missing reason or a target in the source batch. Decide which cases and
attempts belong together before combining columns. The recording package itself has no DataFrames dependency.

## Exchange data

The following continues the C# example.

```csharp
var catalog = VariableCatalog.Create(practice);
var dataset = ObservationDataset.Create(catalog, batch);
using var stream = new System.IO.MemoryStream();
ObservationJson.WriteDataset(stream, dataset);
stream.Position = 0;
var limits = new ObservationDatasetLimits(
    maxBytes: 1_048_576, maxDepth: 16, maxDefinitions: 100, maxCategories: 2_000,
    maxBatches: 100, maxRows: 10_000);
var restored = ObservationJson.ReadDataset(stream, limits);
var timings = (ObservationBatch<decimal>)restored.Batches[0];
```

Version 1 contains `format`, `definitions` and ordered `batches`. Each batch has a `definition` reference with an
exact `key` and `revision`, and a `rows` array. Each row requires `case` and exactly one of `value` or `missing`.
The optional fields are `record`, `source`, `target`, `procedure`, `effective`, `resultAt` and `recordedAt`.
Effective time contains either `instant` or both `start` and `end`. Use timestamps with seconds, an explicit offset
such as `+01:00` or `Z`, and at most seven fractional digits. Row and category limits apply across the file. Empty
batches count toward the batch limit.

When both sides already share a catalog, use `WriteBatch(stream, batch)` and
`ReadBatch<decimal>(stream, catalog, new ObservationJsonLimits(65536, 12, 1000))`. A standalone batch requires `format`
equal to 1 alongside `definition` and `rows`. Inside a dataset, the envelope declares the format once for every batch.
This version covers the rows and embedded definitions and can evolve independently of catalog documents. Resolve the
same revision and representation on both sides before importing a standalone batch.

Version 1 supports boolean, byte, int32, uint64, decimal and string values. Custom domains stay in memory. Readers
buffer the document. The byte limit includes an optional leading UTF-8 byte order mark. Allow additional memory for
parsing and the result. Readers reject unsupported types, null results, duplicate or unknown fields, unresolved
references, out-of-domain values and decimals that require rounding. Streams remain open.

`ObservationDataset.Create` checks the catalog and the definition of each batch. The writers
check the context keys for invalid Unicode before writing any bytes. They write large documents
in parts, so a stream failure can leave a partial document.

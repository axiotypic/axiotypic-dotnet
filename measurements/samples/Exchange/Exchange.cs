#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Observations/Axiotypic.Observations.csproj
#:project ../../../content/src/Axiotypic.Content/Axiotypic.Content.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Measurements;
using Axiotypic.Observations;
using Axiotypic.Values.Units;

var practice = Variable.Quantity(
    new DefinitionId("training.practice", 1),
    MeasurementScale.Ratio,
    KnownUnits.Minute,
    new NumericDomain<decimal>(0m, 240m));
var catalog = VariableCatalog.Create(practice);

// Write the definitions alone, then read them back.
using var definitions = new MemoryStream();
CatalogJson.Write(definitions, catalog);
definitions.Position = 0;
var catalogLimits = new CatalogJsonLimits(maxBytes: 1_048_576, maxDepth: 12, maxDefinitions: 100, maxCategories: 2_000);
var restored = CatalogJson.Read(definitions, catalogLimits);

// Write the definitions and the observations together, then read them back.
var batch = ObservationBatch.Create(
    practice,
    Observation.RecordQuantity(practice, new ObservationContext("case-7"), new DecimalQuantity(90m, KnownUnits.Second)),
    Observation.Missing(practice, new ObservationContext("case-8"), MissingReason.NotCollected));
using var stream = new MemoryStream();
ObservationJson.WriteDataset(stream, ObservationDataset.Create(catalog, batch));
stream.Position = 0;
var limits = new ObservationDatasetLimits(
    maxBytes: 1_048_576,
    maxDepth: 16,
    maxDefinitions: 100,
    maxCategories: 2_000,
    maxBatches: 100,
    maxRows: 10_000);
var dataset = ObservationJson.ReadDataset(stream, limits);
var timings = (ObservationBatch<decimal>)dataset.Batches[0];

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"Definitions: {restored.Definitions.Count}");
page.WriteLine($"Rows: {timings.Count}, first value: {timings[0].Value} minutes");

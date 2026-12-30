#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open Axiotypic.Content
open Axiotypic.Measurements
open Axiotypic.Observations
open Axiotypic.Values.Units

let practice =
    Variable.Quantity(
        DefinitionId("training.practice", 1),
        MeasurementScale.Ratio,
        KnownUnits.Minute,
        NumericDomain<decimal>(0M, 240M)
    )
let catalog = VariableCatalog.Create(practice)

// Write the definitions alone, then read them back.
let definitions = new MemoryStream()
CatalogJson.Write(definitions, catalog)
definitions.Position <- 0L
let catalogLimits = CatalogJsonLimits(maxBytes = 1_048_576, maxDepth = 12, maxDefinitions = 100, maxCategories = 2_000)
let restored = CatalogJson.Read(definitions, catalogLimits)

// Write the definitions and the observations together, then read them back.
let batch =
    ObservationBatch.Create(
        practice,
        [|
            Observation.RecordQuantity(practice, ObservationContext("case-7"), DecimalQuantity(90M, KnownUnits.Second))
            Observation.Missing(practice, ObservationContext("case-8"), MissingReason.NotCollected)
        |]
    )
let stream = new MemoryStream()
ObservationJson.WriteDataset(stream, ObservationDataset.Create(catalog, batch))
stream.Position <- 0L
let limits =
    ObservationDatasetLimits(
        maxBytes = 1_048_576,
        maxDepth = 16,
        maxDefinitions = 100,
        maxCategories = 2_000,
        maxBatches = 100,
        maxRows = 10_000
    )
let dataset = ObservationJson.ReadDataset(stream, limits)
let timings = dataset.Batches[0] :?> ObservationBatch<decimal>

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Definitions: {restored.Definitions.Count}"
    page.WriteLineFormat $"Rows: {timings.Count}, first value: {timings[0].Value} minutes"

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The package checks also publish this program trimmed, with Native AOT and for the browser. It uses no printf, and no
// union or record of its own, because printf and the methods that F# adds to those types use reflection. The trimmer and
// the Native AOT compiler both warn about it.

open System
open System.IO
open System.Reflection
open System.Text
open Axiotypic.Measurements
open Axiotypic.Observations
open Axiotypic.Values.Units

let limits = ObservationDatasetLimits(16384, 12, 2, 3, 2, 4)

let archived =
    match Assembly.GetExecutingAssembly().GetManifestResourceStream("observations-v1.json") with
    | null -> failwith "The program does not hold the archived results."
    | resource ->
        use source = resource
        ObservationJson.ReadDataset(source, limits)

let practice = archived.Catalog.Resolve<decimal>(DefinitionId("training.practice", 1))

let batch =
    ObservationBatch.Create(
        practice,
        [|
            Observation.RecordQuantity(practice, ObservationContext("a"), DecimalQuantity(90M, KnownUnits.Second))
            Observation.Missing(practice, ObservationContext("b"), MissingReason.Declined)
        |]
    )

let output = new MemoryStream()
ObservationJson.WriteDataset(output, ObservationDataset.Create(archived.Catalog, batch, archived.Batches[1]))
output.Position <- 0L
let copy = ObservationJson.ReadDataset(output, limits)

match copy.Batches[0], copy.Batches[1] with
| (:? ObservationBatch<decimal> as durations), (:? ObservationBatch<byte> as ratings) when
    durations.Count = 2
    && durations[0].Value = 1.5M
    && durations[1].Reason = Nullable MissingReason.Declined
    && ratings.Count = 2
    && ratings[0].Value = 50uy
    ->
    Console.WriteLine(Encoding.UTF8.GetString(output.ToArray()))
| _ -> failwith "Dataset exchange lost a result, a unit conversion or a missing reason."

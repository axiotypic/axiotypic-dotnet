#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Content
open Axiotypic.Measurements
open Axiotypic.Values.Units

// The answers of a survey question, from the least to the most frequent.
let frequency =
    Variable.Categorical(
        DefinitionId("survey.frequency", 1),
        MeasurementScale.Ordinal,
        [|
            Category<byte>("never", 40uy, "Never")
            Category<byte>("sometimes", 10uy, "Sometimes")
            Category<byte>("often", 70uy, "Often")
        |]
    )

// Practice time, stored in minutes, from 0 to 240.
let practice =
    Variable.Quantity(
        DefinitionId("training.practice", 1),
        MeasurementScale.Ratio,
        KnownUnits.Minute,
        NumericDomain<decimal>(0M, 240M)
    )

let catalog = VariableCatalog.Create(frequency, practice)
let item = catalog.Resolve<byte> frequency.Id
item.Validate 10uy
let choices = item.Domain :?> CategoryDomain<byte>

// Convert to the storage unit before checking the bounds.
let toMinutes (elapsed: decimal<s>) =
    let input = DecimalQuantity(decimal elapsed, KnownUnits.Second)
    let stored = UnitConverter.ConvertExact(input, nonNull practice.StorageUnit)
    practice.Validate stored.Amount
    stored.Amount

do
    use page = new ConsoleContentWriter(Console.Out)

    match choices.TryGetRank 10uy with
    | true, rank -> page.WriteLineFormat $"Code 10 has rank {rank}."
    | false, _ -> ()

    match item.TryValidate 30uy with
    | true, _ -> ()
    | false, issue ->
        let issue = nonNull issue
        page.WriteLineFormat $"Code 30: {issue.Code} in {issue.DefinitionId.Value.Key}."

    page.WriteLineFormat $"90 seconds are {toMinutes 90M<s>} minutes."

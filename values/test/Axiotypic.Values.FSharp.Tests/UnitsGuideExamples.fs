// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# examples of values/Units-and-missing-values.md, in its order. UnitsGuideTests.cs fails if an example there is not
/// here, word for word. UnitsGuideTests.fs checks what each one writes. Each has its own printfn, so that no test depends on
/// the console that runs it.
module Axiotypic.Values.FSharp.Tests.UnitsGuideExamples

open System
open System.Globalization
open System.IO
open Axiotypic.Values
open Axiotypic.Values.Units

let averageVolumes (output: TextWriter) =
    let printfn format = fprintfn output format

    let volumes = [ Volume.FromLiters 1.0; Volume.FromMilliliters 1000.0 ]

    printfn "%b" (volumes[0] = volumes[1]) // true
    printfn "%g" (volumes |> List.averageBy _.Amount) // 500.5, which has no meaning
    printfn "%g" (volumes |> List.averageBy _.GetValueIn(UnitOfVolume.Liter)) // 1, in liters

let readMissingVolumes (output: TextWriter) =
    let printfn format = fprintfn output format

    let read cell =
        if String.IsNullOrWhiteSpace cell then None else Some(Volume.Parse(cell, CultureInfo.InvariantCulture))

    let liters = [ "1 L"; "1000 mL"; "" ] |> List.map (read >> Option.map _.GetValueIn(UnitOfVolume.Liter))

    // List.average throws for an empty list, so this gives None when there is nothing to average.
    let mean (values: float list) = if List.isEmpty values then None else Some(List.average values)

    let observed = List.choose id liters
    let complete = if List.contains None liters then None else mean observed

    printfn $"{observed.Length} of {liters.Length} observed" // 2 of 3 observed
    printfn "%A" (mean observed) // Some 1.0, the mean of the two observed volumes
    printfn "%A" complete // None, because one is missing
    printfn "%A" (mean []) // None, as if nobody had observed a volume
    printfn "%g" (liters |> List.averageBy (Option.defaultValue 0.0)) // 0.666667, which reads the missing volume as zero

let leaveOutUnsetVolumes (output: TextWriter) =
    let printfn format = fprintfn output format

    let loaded = [ Volume.FromLiters 1.0; Unchecked.defaultof<Volume>; Volume.FromLiters 0.0 ]
    let volumes = loaded |> List.filter (fun v -> not (isNull v.Units))
    let liters = volumes |> List.map _.GetValueIn(UnitOfVolume.Liter)
    let mean = if List.isEmpty liters then None else Some(List.average liters)

    printfn "%A" mean // Some 0.5, the mean of 1 and 0

let orderVolumes (output: TextWriter) =
    let printfn format = fprintfn output format

    let volumes = [ Volume.FromLiters 1.0; Volume.FromMilliliters 250.0 ]
    let ordered = volumes |> List.sortWith (fun a b -> a.CompareTo b)

    printfn "%b" (volumes[1].CompareTo volumes[0] < 0) // true
    printfn "%s" (ordered |> List.map string |> String.concat ", ") // 250 mL, 1 L

let compareLengths (output: TextWriter) =
    let printfn format = fprintfn output format

    printfn "%b" (Length.FromMeters 1.001 = Length.FromMillimeters 1001.0) // false, because of rounding

    let meters = DecimalQuantity(1.001M, KnownUnits.Meter)
    let millimeters = DecimalQuantity(1001M, KnownUnits.Millimeter)

    printfn "%b" (meters = millimeters) // false, because the units differ
    printfn "%b" (UnitConverter.ConvertExact(meters, KnownUnits.Millimeter) = millimeters) // true

let convertDecimals (output: TextWriter) =
    let printfn format = fprintfn output format

    let describe (quantity: DecimalQuantity) target =
        match UnitConverter.TryConvertExact(quantity, target) with
        | true, NonNull result, _ -> string result.Amount
        | _, _, error -> string error

    let dose = DecimalQuantity(250M, KnownUnits.Gram)
    printfn "%s" (describe dose KnownUnits.Kilogram) // 0.25

    let visit = DecimalQuantity(20M, KnownUnits.Minute)
    printfn "%s" (describe visit KnownUnits.Hour) // Inexact

    let hours = UnitConverter.ConvertRounded(visit, KnownUnits.Hour, 2, MidpointRounding.ToEven)
    printfn "%M" hours.Amount // 0.33

    printfn "%s" (describe dose KnownUnits.Meter) // WrongKind

let readDates (output: TextWriter) =
    let printfn format = fprintfn output format

    let dates =
        [ "2024-05-17"; "2024"; "" ] |> List.map (fun cell -> YearDate.Parse(cell, CultureInfo.InvariantCulture))

    printfn "%d" (dates |> List.filter (fun date -> not date.IsEmpty) |> List.length) // 2 rows with a year
    printfn "%d" (dates |> List.filter _.FullDate.HasValue |> List.length) // 1 row with a day
    printfn "%b" (dates[1].ToDateOnly() = DateOnly(2024, 1, 1)) // true, but nobody recorded that day

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.UnitsGuideTests

open System
open System.Globalization
open Axiotypic.Values
open Axiotypic.Values.Units
open Xunit

// The examples in values/Units-and-missing-values.md. Change both together.
let private read cell =
    if String.IsNullOrWhiteSpace cell then None else Some(Volume.Parse(cell, CultureInfo.InvariantCulture))

let private readLiters cells = cells |> List.map (read >> Option.map _.GetValueIn(UnitOfVolume.Liter))

let private describe (quantity: DecimalQuantity) target =
    match UnitConverter.TryConvertExact(quantity, target) with
    | true, NonNull result, _ -> string result.Amount
    | _, _, error -> string error

[<Fact>]
let ``averaging amounts mixes units and averaging liters does not`` () =
    let volumes = [ Volume.FromLiters 1.0; Volume.FromMilliliters 1000.0 ]

    Assert.True((volumes[0] = volumes[1]))
    Assert.Equal(500.5, volumes |> List.averageBy _.Amount)
    Assert.Equal(1.0, volumes |> List.averageBy _.GetValueIn(UnitOfVolume.Liter))

[<Fact>]
let ``a missing row lowers the count and a zero lowers the mean`` () =
    let liters = readLiters [ "1 L"; "1000 mL"; "" ]
    let observed = List.choose id liters
    let complete = if List.contains None liters then None else Some(List.average observed)

    Assert.Equal(2, observed.Length)
    Assert.Equal(1.0, List.average observed)
    Assert.Equal(None, complete)
    Assert.Equal(2.0 / 3.0, liters |> List.averageBy (Option.defaultValue 0.0), 1e-12)

    let withZero = readLiters [ "1 L"; "1000 mL"; "0 L" ] |> List.choose id
    Assert.Equal(3, withZero.Length)
    Assert.Equal(2.0 / 3.0, List.average withZero, 1e-12)

    let none = readLiters [ "" ] |> List.choose id
    Assert.Throws<ArgumentException>(fun () -> List.average none |> ignore) |> ignore
    Assert.Throws<FormatException>(fun () -> read "NA" |> ignore) |> ignore

[<Fact>]
let ``a volume that was never set is left out and a zero is kept`` () =
    let loaded = [ Volume.FromLiters 1.0; Unchecked.defaultof<Volume>; Volume.FromLiters 0.0 ]
    let volumes = loaded |> List.filter (fun v -> not (isNull v.Units))

    Assert.Equal(0.5, volumes |> List.averageBy _.GetValueIn(UnitOfVolume.Liter))

    Assert.Throws<InvalidOperationException>(fun () ->
        loaded |> List.averageBy _.GetValueIn(UnitOfVolume.Liter) |> ignore)
    |> ignore

[<Fact>]
let ``decimal quantities are equal only in the same unit`` () =
    Assert.False((Length.FromMeters 1.001 = Length.FromMillimeters 1001.0))

    let meters = DecimalQuantity(1.001M, KnownUnits.Meter)
    let millimeters = DecimalQuantity(1001M, KnownUnits.Millimeter)

    Assert.False((meters = millimeters))
    Assert.True((UnitConverter.ConvertExact(meters, KnownUnits.Millimeter) = millimeters))

[<Fact>]
let ``a conversion is exact or rounded on request or refused`` () =
    let dose = DecimalQuantity(250M, KnownUnits.Gram)
    Assert.Equal("0.25", describe dose KnownUnits.Kilogram)
    Assert.Equal("WrongKind", describe dose KnownUnits.Meter)

    let visit = DecimalQuantity(20M, KnownUnits.Minute)
    Assert.Equal("Inexact", describe visit KnownUnits.Hour)

    let hours = UnitConverter.ConvertRounded(visit, KnownUnits.Hour, 2, MidpointRounding.ToEven)
    Assert.Equal(0.33M, hours.Amount)

[<Fact>]
let ``a year alone has no full date`` () =
    let dates =
        [ "2024-05-17"; "2024"; "" ] |> List.map (fun cell -> YearDate.Parse(cell, CultureInfo.InvariantCulture))

    Assert.Equal(2, dates |> List.filter (fun date -> not date.IsEmpty) |> List.length)
    Assert.Equal(1, dates |> List.filter _.FullDate.HasValue |> List.length)
    Assert.Equal(DateOnly(2024, 1, 1), dates[1].ToDateOnly())

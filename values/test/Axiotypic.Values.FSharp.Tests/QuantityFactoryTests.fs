// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.QuantityFactoryTests

open System.Globalization
open System.Text.Json
open Axiotypic.Values.Units
open Xunit

[<Fact>]
let ``each type is created from a named unit or from a unit value`` () =
    Assert.Equal(Length.From(1.5, UnitOfLength.Kilometer), Length.FromKilometers 1.5)
    Assert.Equal(1_500_000.0, (Length.FromKilometers 1.5).Amount)
    Assert.Equal(Mass.From(250.0, UnitOfMass.Milligram), Mass.FromMilligrams 250.0)
    Assert.Equal(0.25, (Mass.FromMilligrams 250.0).Amount)
    Assert.Equal(Volume.From(amount = 2.0, unit = UnitOfVolume.Liter), Volume.FromLiters(amount = 2.0))

[<Fact>]
let ``GetValueIn returns a number and From gives it a unit again`` () =
    let bottle = Volume.FromLiters 2.0
    let milliliters: double = bottle.GetValueIn UnitOfVolume.Milliliter
    let converted = Volume.From(milliliters, UnitOfVolume.Milliliter)

    Assert.Equal(2000.0, milliliters)
    Assert.Equal(2000.0, converted.Amount)
    Assert.Same(UnitOfVolume.Milliliter, converted.Units)
    Assert.Equal(bottle, converted)
    Assert.Equal(1500.0, (Length.FromKilometers 1.5).GetValueIn UnitOfLength.Meter)
    Assert.Equal(0.25, (Mass.FromMilligrams 250.0).GetValueIn(unit = UnitOfMass.Gram))

[<Fact>]
let ``the older calls compile and agree with the new ones`` () =
    Assert.Equal(Volume.FromLiters 2.0, Volume.Liter 2.0)
    Assert.Equal(Volume.FromMilliliters 2.0, Volume.Milliliter(amount = 2.0))
    Assert.Equal(Volume.FromCubicCentimeters 2.0, Volume.CubicCentimeter 2.0)
    Assert.Equal(Volume.FromCubicMeters 2.0, Volume.CubicMeter 2.0)
    Assert.Equal(2000.0, (Volume.Liter 2.0).ConvertValueTo UnitOfVolume.Milliliter)
    Assert.Equal(2.0, (Length.FromMeters 2.0).ConvertValueTo(unitOfLength = UnitOfLength.Meter))
    Assert.Equal(2.0, (Mass.FromKilograms 2.0).ConvertValueTo(unitOfMass = UnitOfMass.Kilogram))

[<Fact>]
let ``factories are functions that a list can be mapped with`` () =
    Assert.Equal<Volume>([ Volume.Liter 1.0; Volume.Liter 2.0 ], List.map Volume.FromLiters [ 1.0; 2.0 ])
    Assert.Equal<Volume>([ Volume.Liter 1.0; Volume.Liter 2.0 ], List.map Volume.Liter [ 1.0; 2.0 ])

[<Fact>]
let ``a custom unit is kept in memory and replaced in JSON`` () =
    let cup = UnitOfVolume(250_000.0, "metric cup", "cup")
    let flour = Volume.From(2.0, cup)

    // Deserialize can return null, and F# warns when that is asked of a struct. An array avoids the warning.
    let json = JsonSerializer.Serialize [| flour |]
    let read = (nonNull (JsonSerializer.Deserialize<Volume[]> json))[0]

    Assert.Equal("2 cup", string flour)
    Assert.Equal(flour, read)
    Assert.Same(UnitOfVolume.Microliter, read.Units)

[<Fact>]
let ``invariant text in microliters reads back as an equal volume`` () =
    let flour = Volume.From(0.00001, UnitOfVolume(250_000.0, "metric cup", "cup"))
    let text = flour.ToStringInvariant UnitOfVolume.Microliter

    Assert.Equal("2.5 μL", text)
    Assert.Equal(flour, Volume.Parse(text, CultureInfo.InvariantCulture))

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.VolumeTests

open System.Text.Json
open Axiotypic.Values.Units
open Xunit

// The project checks nullness and treats warnings as errors, so these matches compile only if the units can be null.
let private abbreviation (volume: Volume) =
    match volume.Units with
    | null -> "none"
    | units -> units.Abbreviation

let private abbreviationOfAny (quantity: IQuantity<double, 'units>) =
    match quantity.Units with
    | null -> "none"
    | units -> units.Abbreviation

[<Fact>]
let ``a match separates a volume without units from zero`` () =
    let unset = Array.zeroCreate<Volume> 1
    let read = nonNull (JsonSerializer.Deserialize<Volume[]> "[\"\"]")

    for volume in [ unset[0]; read[0]; Unchecked.defaultof<Volume> ] do
        Assert.Equal("none", abbreviation volume)
        Assert.Equal("none", abbreviationOfAny volume)

    Assert.Equal("L", abbreviation (Volume.Liter 0.0))
    Assert.Equal("L", abbreviationOfAny (Volume.Liter 0.0))
    Assert.NotEqual(unset[0], Volume.Liter 0.0)

[<Fact>]
let ``the units of a length and a mass need no guard`` () =
    Assert.Equal("mm", Unchecked.defaultof<Length>.Units.Abbreviation)
    Assert.Equal("g", Unchecked.defaultof<Mass>.Units.Abbreviation)
    Assert.Equal("mm", abbreviationOfAny (Length.FromMeters 1.0))

[<Fact>]
let ``units that can be null are compared without a guard`` () =
    let unset = Unchecked.defaultof<Volume>
    let liter = Volume.Liter 1.0

    // F# has its own equality operator. The type's operators are called by name.
    Assert.False((unset.Units = UnitOfVolume.Liter))
    Assert.True((unset.Units <> UnitOfVolume.Liter))
    Assert.True((liter.Units = UnitOfVolume.Liter))
    Assert.False(UnitOfVolume.op_Equality (unset.Units, UnitOfVolume.Liter))
    Assert.True(UnitOfVolume.op_Inequality (liter.Units, null))
    Assert.True(UnitOfVolume.op_Equality (unset.Units, null))

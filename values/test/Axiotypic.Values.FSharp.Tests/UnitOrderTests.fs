// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.UnitOrderTests

open System.Collections.Generic
open Axiotypic.Values.Units
open Xunit

// F# has its own comparison operators, which need System.IComparable. The type's operators are called by name.
// The project checks nullness and treats warnings as errors, so this compiles only if the operands can be null.
[<Fact>]
let ``null units sort before every other unit`` () =
    let none: UnitOfMeasure<double> | null = null
    let gram: UnitOfMeasure<double> = UnitOfMass.Gram

    Assert.True(gram.CompareTo none > 0)
    Assert.True((gram :> System.IComparable<UnitOfMeasure<double>>).CompareTo none > 0)

    Assert.True(UnitOfMeasure<double>.op_LessThan(none, gram))
    Assert.True(UnitOfMeasure<double>.op_LessThanOrEqual(none, gram))
    Assert.False(UnitOfMeasure<double>.op_GreaterThan(none, gram))
    Assert.False(UnitOfMeasure<double>.op_GreaterThanOrEqual(none, gram))
    Assert.False(UnitOfMeasure<double>.op_Equality(none, gram))
    Assert.True(UnitOfMeasure<double>.op_Inequality(none, gram))

    Assert.False(UnitOfMeasure<double>.op_LessThan(gram, none))
    Assert.False(UnitOfMeasure<double>.op_LessThanOrEqual(gram, none))
    Assert.True(UnitOfMeasure<double>.op_GreaterThan(gram, none))
    Assert.True(UnitOfMeasure<double>.op_GreaterThanOrEqual(gram, none))
    Assert.False(UnitOfMeasure<double>.op_Equality(gram, none))
    Assert.True(UnitOfMeasure<double>.op_Inequality(gram, none))

    Assert.False(UnitOfMeasure<double>.op_LessThan(none, none))
    Assert.True(UnitOfMeasure<double>.op_LessThanOrEqual(none, none))
    Assert.False(UnitOfMeasure<double>.op_GreaterThan(none, none))
    Assert.True(UnitOfMeasure<double>.op_GreaterThanOrEqual(none, none))
    Assert.True(UnitOfMeasure<double>.op_Equality(none, none))
    Assert.False(UnitOfMeasure<double>.op_Inequality(none, none))

[<Fact>]
let ``sorting units puts null first`` () =
    let sorted =
        SortedSet<UnitOfMeasure<double> | null>(
            [ UnitOfMass.Kilogram :> UnitOfMeasure<double> | null; null; UnitOfMass.Gram ]
        )

    let expected: (UnitOfMeasure<double> | null) list = [ null; UnitOfMass.Gram; UnitOfMass.Kilogram ]
    Assert.Equal<UnitOfMeasure<double> | null>(expected, sorted)

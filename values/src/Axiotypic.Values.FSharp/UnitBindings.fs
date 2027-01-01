// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.FSharp

open System
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Values.Units

[<Measure>]
type minute

[<Measure>]
type gram

[<Measure>]
type millimeter

type UnitBinding<[<Measure>] 'u> = private Binding of UnitDefinition

[<RequireQualifiedAccess>]
module UnitBindings =
    let seconds: UnitBinding<s> = Binding KnownUnits.Second
    let minutes: UnitBinding<minute> = Binding KnownUnits.Minute
    let meters: UnitBinding<m> = Binding KnownUnits.Meter
    let millimeters: UnitBinding<millimeter> = Binding KnownUnits.Millimeter
    let kilograms: UnitBinding<kg> = Binding KnownUnits.Kilogram
    let grams: UnitBinding<gram> = Binding KnownUnits.Gram

    let ofDecimal (Binding unitDef: UnitBinding<'u>) (value: decimal<'u>) = DecimalQuantity(decimal value, unitDef)

    let inExact (Binding target: UnitBinding<'u>) (input: DecimalQuantity) : decimal<'u> =
        let converted = UnitConverter.ConvertExact(input, target)
        LanguagePrimitives.DecimalWithMeasure converted.Amount

    let tryInExact (Binding target: UnitBinding<'u>) (input: DecimalQuantity) : Result<decimal<'u>, ConversionError> =
        match UnitConverter.TryConvertExact(input, target) with
        | true, converted, _ -> Ok(LanguagePrimitives.DecimalWithMeasure (nonNull converted).Amount)
        | false, _, error -> Error error

    let inRounded
        (Binding target: UnitBinding<'u>)
        (decimalPlaces: int)
        (rounding: MidpointRounding)
        (input: DecimalQuantity)
        : decimal<'u> =
        let converted = UnitConverter.ConvertRounded(input, target, decimalPlaces, rounding)

        LanguagePrimitives.DecimalWithMeasure converted.Amount

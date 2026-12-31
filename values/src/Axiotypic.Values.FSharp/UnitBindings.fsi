// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.FSharp

open System
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Values.Units

/// A minute of elapsed time, distinct from the SI second.
[<Measure>]
type minute

/// A gram, the unit that the Mass type stores. It is distinct from the SI kilogram.
[<Measure>]
type gram

/// A millimeter, the unit that the Length type stores. It is distinct from the SI meter.
[<Measure>]
type millimeter

/// An association between an F# unit of measure and a resolved runtime unit.
[<Sealed>]
type UnitBinding<[<Measure>] 'u>

/// Convert between measured decimal values and runtime quantities.
[<RequireQualifiedAccess>]
module UnitBindings =
    /// Elapsed time in SI seconds.
    val seconds: UnitBinding<s>

    /// Elapsed time in minutes.
    val minutes: UnitBinding<minute>

    /// Length in SI meters.
    val meters: UnitBinding<m>

    /// Length in millimeters.
    val millimeters: UnitBinding<millimeter>

    /// Mass in SI kilograms.
    val kilograms: UnitBinding<kg>

    /// Mass in grams.
    val grams: UnitBinding<gram>

    /// Preserve the amount and record its unit in a runtime quantity.
    val ofDecimal: binding: UnitBinding<'u> -> value: decimal<'u> -> DecimalQuantity

    /// Convert exactly before attaching the target measure. Throws ArgumentException for a different kind of
    /// quantity, ArithmeticException for a result that needs rounding and OverflowException for one out of range.
    val inExact: target: UnitBinding<'u> -> input: DecimalQuantity -> decimal<'u>

    /// Convert exactly or return the reason the runtime quantity cannot be expressed in this unit. Inexact means that the
    /// result does not end or needs too many digits for a decimal. In the second case, inRounded can throw too.
    val tryInExact: target: UnitBinding<'u> -> input: DecimalQuantity -> Result<decimal<'u>, ConversionError>

    /// Convert, round once to the given number of decimal places, then attach the target measure. The amount is that of
    /// UnitConverter.ConvertRounded. The input comes last, so that you can pipe it or fix the other arguments. Throws
    /// ArgumentOutOfRangeException for a number of places outside 0 to 28 or an undefined rounding mode, and
    /// ArgumentException for a different kind of quantity. A result out of range throws OverflowException, and one that
    /// needs further rounding to fit a decimal throws ArithmeticException.
    val inRounded:
        target: UnitBinding<'u> ->
        decimalPlaces: int ->
        rounding: MidpointRounding ->
        input: DecimalQuantity ->
            decimal<'u>

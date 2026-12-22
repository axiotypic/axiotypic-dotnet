// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.FSharp

open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Values.Units

/// A minute of elapsed time, distinct from the SI second.
[<Measure>]
type minute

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

    /// Mass in SI kilograms.
    val kilograms: UnitBinding<kg>

    /// Preserve the amount and record its unit in a runtime quantity.
    val ofDecimal: binding: UnitBinding<'u> -> value: decimal<'u> -> DecimalQuantity

    /// Convert exactly before attaching the target measure. Throws ArgumentException for a different kind of
    /// quantity, ArithmeticException for a result that needs rounding and OverflowException for one out of range.
    val inExact: target: UnitBinding<'u> -> input: DecimalQuantity -> decimal<'u>

    /// Convert exactly or return the reason the runtime quantity cannot be expressed in this unit.
    val tryInExact: target: UnitBinding<'u> -> input: DecimalQuantity -> Result<decimal<'u>, ConversionError>

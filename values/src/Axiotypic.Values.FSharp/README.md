# Axiotypic.Values.FSharp

F# checks units of measure at compile time and erases them at runtime. Use `UnitBindings.ofDecimal` to store the unit
alongside the amount in a `DecimalQuantity`. To get a measured decimal back, `inExact` and `tryInExact` check the
quantity kind and convert the amount to the requested unit.

```fsharp
open System
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Values.FSharp
open Axiotypic.Values.Units

let input = UnitBindings.ofDecimal UnitBindings.seconds 90M<s>
let elapsed: decimal<minute> = UnitBindings.inExact UnitBindings.minutes input
// elapsed = 1.5M<minute>

let tick = UnitBindings.ofDecimal UnitBindings.seconds 1M<s>
let shown: Result<decimal<minute>, ConversionError> =
    match UnitBindings.tryInExact UnitBindings.minutes tick with
    | Error ConversionError.Inexact ->
        Ok(UnitBindings.inRounded UnitBindings.minutes 2 MidpointRounding.ToEven tick)
    | exact -> exact
// shown = Ok 0.02M<minute>
```

`inRounded` takes the target, the number of decimal places, the rounding mode and then the input. The input comes last,
so you can pipe a quantity into it. It rounds once and throws the same exceptions as `UnitConverter.ConvertRounded`.
`Inexact` can also mean that the value needs too many digits for a `decimal`, so `inRounded` can still throw
`ArithmeticException` after it. Fewer decimal places can then succeed.

| Binding | Measure |
| --- | --- |
| `seconds`, `meters`, `kilograms` | The standard SI measures `s`, `m` and `kg` |
| `minutes`, `grams`, `millimeters` | `minute`, `gram` and `millimeter` from this package |

`Mass` stores grams and `Length` stores millimeters. Passing `90M<s>` to the minutes binding is a compile-time error, as
is using rounded minutes where the code expects seconds.

For dynamic input, resolve the quantity kind and code with `UnitCatalog.Default` and create a `DecimalQuantity`. Use
`tryInExact` to handle conversion errors as an F# result. For example, a mass passed to the seconds binding yields
`Error ConversionError.WrongKind`. The shared catalog and conversion API are available independently of the companion.

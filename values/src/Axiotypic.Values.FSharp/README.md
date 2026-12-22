# Axiotypic.Values.FSharp

Use this optional companion to move between F# measured decimals and runtime quantities
in `Axiotypic.Values`. The binding records the unit when the compiler erases the annotation.
The reverse operation checks the kind and converts the amount before attaching a measure.

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Values.FSharp
open Axiotypic.Values.Units

let input = UnitBindings.ofDecimal UnitBindings.seconds 90M<s>
let elapsed: decimal<minute> = UnitBindings.inExact UnitBindings.minutes input
// elapsed = 1.5M<minute>

let tick = UnitBindings.ofDecimal UnitBindings.seconds 1M<s>
match UnitBindings.tryInExact UnitBindings.minutes tick with
| Ok value -> printfn "%M min" (decimal value)
| Error ConversionError.Inexact ->
    let rounded = UnitConverter.ConvertRounded(tick, KnownUnits.Minute, 2, System.MidpointRounding.ToEven)
    printfn "%M min" rounded.Amount
| Error reason -> printfn "Conversion failed (%A)" reason
```

The bindings `seconds`, `metres` and `kilograms` reuse the standard SI measures `s`, `m`
and `kg`. The `minutes` binding uses the distinct `minute` measure from this package.
Passing `90M<s>` to the minutes binding is a compile-time error.

For dynamic input, resolve the quantity kind and code with `UnitCatalogue.Default` and
create a `DecimalQuantity`. Use `tryInExact` to handle conversion errors as an F# result.
For example, a mass passed to the seconds binding yields `Error ConversionError.WrongKind`.
The shared catalog and conversion API are available independently of the companion.

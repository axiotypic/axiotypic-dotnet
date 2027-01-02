# Normalize units and keep missing values

This guide shows how to prepare quantities from `Axiotypic.Values` before you average or compare them. It is for .NET
developers, and for people who know [Pint](https://pint.readthedocs.io/en/stable/getting/tutorial.html) in Python or
[units](https://r-quantities.github.io/units/reference/units.html) in R.

- [Know what each type stores](#know-what-each-type-stores)
- [Convert before you average](#convert-before-you-average)
- [Separate missing, unset and zero](#separate-missing-unset-and-zero)
- [Convert before you compare](#convert-before-you-compare)
- [Choose an exact or a rounded decimal](#choose-an-exact-or-a-rounded-decimal)
- [Keep the precision of a date](#keep-the-precision-of-a-date)

## Know what each type stores

`Amount` is a plain number. The type decides which unit it is in.

| Type | Number | `Amount` is in | `==` compares |
| --- | --- | --- | --- |
| `Length` | `double` | Millimeters | Millimeters |
| `Mass` | `double` | Grams | Grams |
| `Volume` | `double` | The unit you gave | Microliters |
| `DecimalQuantity` | `decimal` | The unit you gave | The amount and the unit, as stored |

These calls do the same work in the three libraries:

| Task | Pint | R units | Values |
| --- | --- | --- | --- |
| Create a quantity | `Q_(1000, "mL")` | `set_units(1000, mL)` | `Volume.FromMilliliters(1000)` |
| Read the number in a chosen unit | `q.to("L").magnitude` | `drop_units(set_units(q, L))` | `q.GetValueIn(UnitOfVolume.Liter)` |
| Read the number as stored | `q.magnitude` | `drop_units(q)` | `q.Amount` |

Pint and R can average quantities and keep the unit. In .NET you average numbers, so choose the unit first.

## Convert before you average

One liter equals 1000 milliliters, and `==` says so. The mean of their `Amount` values is still wrong, because it adds
liters to milliliters. Use `GetValueIn` to read every volume in the same unit.

```csharp
using System;
using System.Linq;
using Axiotypic.Values.Units;

Volume[] volumes = [Volume.FromLiters(1), Volume.FromMilliliters(1000)];

Console.WriteLine(volumes[0] == volumes[1]); // True
Console.WriteLine(volumes.Average(v => v.Amount)); // 500.5, which has no meaning
Console.WriteLine(volumes.Average(v => v.GetValueIn(UnitOfVolume.Liter))); // 1, in liters
```

```fsharp
open Axiotypic.Values.Units

let volumes = [ Volume.FromLiters 1.0; Volume.FromMilliliters 1000.0 ]

printfn "%b" (volumes[0] = volumes[1]) // true
printfn "%g" (volumes |> List.averageBy _.Amount) // 500.5, which has no meaning
printfn "%g" (volumes |> List.averageBy _.GetValueIn(UnitOfVolume.Liter)) // 1, in liters
```

The mean of `Amount` is safe for `Length` and `Mass`, because each has one stored unit. The result is in millimeters or
grams. `GetValueIn` makes the unit visible to the reader.

## Separate missing, unset and zero

A volume can be in one of three states that are easy to confuse:

| State | C# | F# | `GetValueIn` |
| --- | --- | --- | --- |
| Nobody observed it | `null` in a `Volume?` | `None` in a `Volume option` | Not called |
| The program never set it | `default(Volume)` | `Unchecked.defaultof<Volume>` | Throws `InvalidOperationException` |
| It was measured as zero | `Volume.FromLiters(0)` | `Volume.FromLiters 0.0` | Returns 0 |

Decide what a blank cell means when you read it. Here it is a missing observation, and text that is not a volume throws
`FormatException`.

```csharp
using System;
using System.Globalization;
using System.Linq;
using Axiotypic.Values.Units;

Volume?[] volumes = [Read("1 L"), Read("1000 mL"), Read("")];
double?[] liters = [.. volumes.Select(v => v?.GetValueIn(UnitOfVolume.Liter))];

Console.WriteLine($"{liters.Count(v => v is not null)} of {liters.Length} observed"); // 2 of 3 observed
Console.WriteLine(liters.Average()); // 1, the mean of the two observed volumes
Console.WriteLine(liters.Contains(null) ? null : liters.Average()); // An empty line, because one is missing
Console.WriteLine(liters.Average(v => v ?? 0)); // 0.666..., which reads the missing volume as zero

static Volume? Read(string cell) =>
    string.IsNullOrWhiteSpace(cell) ? null : Volume.Parse(cell, CultureInfo.InvariantCulture);
```

```fsharp
open System
open System.Globalization
open Axiotypic.Values.Units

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
```

The missing row leaves the mean at 1 and lowers the count from three to two. If the last cell were `"0 L"`, all three
volumes would be observed and the mean would be 0.666... liters. Report the count next to the mean, so that a reader can
see how many rows it rests on. Leaving rows out can also bias the mean, for example if nobody records the smallest
volumes.

Libraries differ in what they do with a missing value by default:

- **Skip it.** LINQ does this for a nullable number, and so does `Series.mean` in pandas.
- **Return missing.** `mean` does this in R, and `numpy.mean` does it for NaN. To get this in .NET, check for a missing
  value first, as above.

If nobody observed a volume, there is no mean. LINQ returns `null` for nullable numbers. `List.average` and
`List.averageBy` throw `ArgumentException` for an empty list, so the F# examples check for one first.

### Find volumes that were never set

The elements of a new `Volume[]` are unset, and the JSON text `""` reads as an unset volume. `GetValueIn` throws for one
of these, so it cannot enter a mean by mistake. `Amount` returns 0 and hides it. If unset means missing in your data, say
so once, before you calculate:

```csharp
using System;
using System.Linq;
using Axiotypic.Values.Units;

Volume[] loaded = [Volume.FromLiters(1), default, Volume.FromLiters(0)];
Volume?[] volumes = [.. loaded.Select(v => v.Units is null ? (Volume?)null : v)];

Console.WriteLine(volumes.Average(v => v?.GetValueIn(UnitOfVolume.Liter))); // 0.5, the mean of 1 and 0
```

```fsharp
open Axiotypic.Values.Units

let loaded = [ Volume.FromLiters 1.0; Unchecked.defaultof<Volume>; Volume.FromLiters 0.0 ]
let volumes = loaded |> List.filter (fun v -> not (isNull v.Units))
let liters = volumes |> List.map _.GetValueIn(UnitOfVolume.Liter)
let mean = if List.isEmpty liters then None else Some(List.average liters)

printfn "%A" mean // Some 0.5, the mean of 1 and 0
```

`Length` and `Mass` have no unset state. Their default is a valid zero, so nothing can warn you about a length that
nobody set. Use `Length?` or `Mass?` from the start. The README of the package lists the
[missing, empty and default states of every type](src/Axiotypic.Values/README.md#missing-empty-and-uninitialized-values).

## Convert before you compare

| You compare | Convert first? |
| --- | --- |
| Two `Length`, `Mass` or `Volume` values | No. Equality and `CompareTo` use one unit. |
| The `Amount` of two volumes | Yes |
| Two `DecimalQuantity` values | Yes. Equality compares them as stored, and they have no order. Convert both, then compare `Amount`. |

To put lengths, masses or volumes in order, C# has `<`, `>` and the sorts of LINQ. In F#, `<`, `List.sort` and `List.max`
do not compile for these types, so call `CompareTo`.

```csharp
using System;
using System.Linq;
using Axiotypic.Values.Units;

Volume[] volumes = [Volume.FromLiters(1), Volume.FromMilliliters(250)];

Console.WriteLine(volumes[1] < volumes[0]); // True
Console.WriteLine(string.Join(", ", volumes.Order())); // 250 mL, 1 L
```

```fsharp
open Axiotypic.Values.Units

let volumes = [ Volume.FromLiters 1.0; Volume.FromMilliliters 250.0 ]
let ordered = volumes |> List.sortWith (fun a b -> a.CompareTo b)

printfn "%b" (volumes[1].CompareTo volumes[0] < 0) // true
printfn "%s" (ordered |> List.map string |> String.concat ", ") // 250 mL, 1 L
```

A `double` cannot hold every decimal number, so a conversion can change the last digit. Two lengths that are equal on
paper can then differ. If the numbers were written as decimals, compare `DecimalQuantity` values in one unit. If they
were measured, decide how large a difference matters and test for that.

```csharp
using System;
using Axiotypic.Values.Units;

Console.WriteLine(Length.FromMeters(1.001) == Length.FromMillimeters(1001)); // False, because of rounding

var meters = new DecimalQuantity(1.001m, KnownUnits.Meter);
var millimeters = new DecimalQuantity(1001m, KnownUnits.Millimeter);

Console.WriteLine(meters == millimeters); // False, because the units differ
Console.WriteLine(UnitConverter.ConvertExact(meters, KnownUnits.Millimeter) == millimeters); // True
```

```fsharp
open Axiotypic.Values.Units

printfn "%b" (Length.FromMeters 1.001 = Length.FromMillimeters 1001.0) // false, because of rounding

let meters = DecimalQuantity(1.001M, KnownUnits.Meter)
let millimeters = DecimalQuantity(1001M, KnownUnits.Millimeter)

printfn "%b" (meters = millimeters) // false, because the units differ
printfn "%b" (UnitConverter.ConvertExact(meters, KnownUnits.Millimeter) = millimeters) // true
```

## Choose an exact or a rounded decimal

`UnitConverter` converts a `DecimalQuantity`. It never rounds unless you ask:

- `ConvertExact` returns the exact result or throws. `TryConvertExact` returns `false` and the reason.
- `ConvertRounded` rounds once, to the number of decimal places and in the direction that you choose.

Twenty minutes is a third of an hour. As a decimal that repeats without end, so there is no exact result.

```csharp
using System;
using Axiotypic.Values.Units;

var dose = new DecimalQuantity(250m, KnownUnits.Gram);
Console.WriteLine(UnitConverter.ConvertExact(dose, KnownUnits.Kilogram).Amount); // 0.25

var visit = new DecimalQuantity(20m, KnownUnits.Minute);
if (!UnitConverter.TryConvertExact(visit, KnownUnits.Hour, out _, out var repeating))
{
    Console.WriteLine(repeating); // Inexact
}

var hours = UnitConverter.ConvertRounded(visit, KnownUnits.Hour, 2, MidpointRounding.ToEven);
Console.WriteLine(hours.Amount); // 0.33

if (!UnitConverter.TryConvertExact(dose, KnownUnits.Meter, out _, out var mismatch))
{
    Console.WriteLine(mismatch); // WrongKind
}
```

```fsharp
open System
open Axiotypic.Values.Units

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
```

`ConvertExact` throws `ArithmeticException` for the repeating result and `ArgumentException` for the wrong kind. The
compiler finds the same mistake with `Length`, `Mass` and `Volume`, because `GetValueIn` takes only units of its own
kind.

To add up rounded results, round last. Three visits of 20 minutes that are each rounded to 0.33 hours add up to 0.99
hours. Add the minutes first, and 60 minutes converts exactly to 1 hour. `KnownUnits` has no unit of volume, so a
`DecimalQuantity` cannot hold one.

## Keep the precision of a date

A date can lose information in the same way as a quantity. A source may give a full date, only a year or nothing.
`YearDate` keeps the difference, and `FullDate` is null unless the day is known. `ToDateOnly` fills the gap with
1 January, which looks like an observed date.

```csharp
using System;
using System.Globalization;
using System.Linq;
using Axiotypic.Values;

string[] cells = ["2024-05-17", "2024", ""];
YearDate[] dates = [.. cells.Select(cell => YearDate.Parse(cell, CultureInfo.InvariantCulture))];

Console.WriteLine(dates.Count(date => !date.IsEmpty)); // 2 rows with a year
Console.WriteLine(dates.Count(date => date.FullDate is not null)); // 1 row with a day
Console.WriteLine(dates[1].ToDateOnly() == new DateOnly(2024, 1, 1)); // True, but nobody recorded that day
```

```fsharp
open System
open System.Globalization
open Axiotypic.Values

let dates =
    [ "2024-05-17"; "2024"; "" ] |> List.map (fun cell -> YearDate.Parse(cell, CultureInfo.InvariantCulture))

printfn "%d" (dates |> List.filter (fun date -> not date.IsEmpty) |> List.length) // 2 rows with a year
printfn "%d" (dates |> List.filter _.FullDate.HasValue |> List.length) // 1 row with a day
printfn "%b" (dates[1].ToDateOnly() = DateOnly(2024, 1, 1)) // true, but nobody recorded that day
```

Two of these rows can be counted by year, and only one can be used to calculate an age in days. `YearDate` refuses text
such as `2024-05`. The README shows how to
[import months and join on dates](src/Axiotypic.Values/README.md#keep-the-precision-of-a-date).

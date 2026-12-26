# Axiotypic.Values

The package provides validated identifiers, codes, labels, addresses, paths and quantities,
along with JSON converters. Use `TryParse` when invalid input is expected.

```csharp
using Axiotypic.Values;

if (EmailAddress.TryParse("reader@example.org", out var address))
{
    Console.WriteLine(address.DomainPart()); // example.org
}
```

`EmailAddress` accepts ASCII addresses with a dotted domain. It rejects quoted local parts, domain literals and domain
labels longer than 63 characters. Parsing checks syntax only. `TryParse` trims whitespace and maps blank input to
`EmailAddress.Empty`. The constructors reject blank input. For a required address, check that parsing succeeded and the
result differs from `EmailAddress.Empty`. Equality is case-sensitive even in the domain.

To define your own wrapper, add `Axiotypic.Values.Generators` as an analyzer. This package supplies the runtime
converters and references `Axiotypic.Values.Abstractions` and `Axiotypic.Core`.

## Dates and ages

`DateMonthOnly` writes a Gregorian month as `yyyy-MM`. `YearDate` represents a full date,
a year alone or an empty value. When parsing a full date, it requires the day and a
four-digit year. A timestamp keeps its written date regardless of the offset.

In JSON, `YearDate` writes full dates as `"yyyy-MM-dd"`, years as numbers and empty
values as `""`. The number `1` is a legacy spelling of the empty value, so year one
is written as `"0001"`. `AgeInMonths` uses `"years:months"`. Each part may have a sign.

## Decimal quantities

Use `DecimalQuantity` when a value must carry an explicit unit and conversions must preserve decimal precision. Equality
compares the stored amount and unit. Convert both quantities to the same unit before comparing their magnitudes.

```csharp
using System;
using Axiotypic.Values.Units;

var elapsed = new DecimalQuantity(90m, KnownUnits.Second);
var minutes = UnitConverter.ConvertExact(elapsed, KnownUnits.Minute);
Console.WriteLine(minutes.Amount); // 1.5

var tick = new DecimalQuantity(1m, KnownUnits.Second);
if (!UnitConverter.TryConvertExact(tick, KnownUnits.Minute, out var result, out var error)
    && error == ConversionError.Inexact)
{
    result = UnitConverter.ConvertRounded(tick, KnownUnits.Minute, 2, MidpointRounding.ToEven);
    Console.WriteLine(result.Amount); // 0.02
}
```

Exact conversion uses integer ratios. A repeating decimal or a result needing more precision than a `decimal` can
hold gives `Inexact`. A magnitude outside its range gives `Overflow`. The other failure reasons are `WrongKind` and
`UnsupportedConversion`. On failure the Try method returns false and a null result. Invalid arguments still throw.

`ConvertRounded` rounds once to 0–28 decimal places using the specified mode. It throws if the result would require
further rounding to fit a decimal. Keep the original quantity if later calculations need its full precision.

### Resolve an input unit

```csharp
var unit = UnitCatalog.Default.Resolve(QuantityKind.Fraction, UnitCode.Parse("%"));
var share = UnitConverter.ConvertExact(new DecimalQuantity(75m, unit), KnownUnits.Fraction);
Console.WriteLine(share.Amount); // 0.75
```

`UnitCode.TryParse` accepts nonempty visible ASCII without trimming or changing case.
`UnitCatalog.Default.TryResolve` distinguishes an unsupported code from a code known only
for another kind. The catalog recognizes this finite subset of UCUM codes.

| Kind | Codes | Named units in `KnownUnits` |
| --- | --- | --- |
| Duration | `s`, `min`, `h` | `Second`, `Minute`, `Hour` |
| Length | `mm`, `cm`, `m`, `km` | `Millimeter`, `Centimeter`, `Meter`, `Kilometer` |
| Mass | `g`, `kg` | `Gram`, `Kilogram` |
| Count | `1` | `One` |
| Fraction | `1`, `%` | `Fraction`, `Percent` |
| Temperature | `Cel` | `Celsius` |

Store the kind alongside the code. A count and a fraction both use `1` and cannot be converted into each other. Counts
and Celsius readings support same-unit operations only. Use `Code.Text` for exchange and `Symbol` for display. The
double-based `Length`, `Mass` and `Volume` types have their own abbreviations. All three can be parsed and are written
to JSON as text, such as `"2 L"`. `Length` is stored in millimeters and `Mass` in grams. `Volume` keeps the unit it was
given. The default `Volume` has no unit and is written as `""` in JSON. It differs from a volume of zero.

F# callers can use this API directly or add `Axiotypic.Values.FSharp` for typed bindings.

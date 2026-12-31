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

## Parse any value type

Generic code can parse a value type through `IParsable<TSelf>` for strings, `ISpanParsable<TSelf>` for spans of
characters or `IUtf8SpanParsable<TSelf>` for UTF-8. `ValueParser.Parse` and `ValueParser.TryParse` with one type
argument do the same. Both call the type's own `TryParse`, so they accept the same text and return the same value. They
also reach an explicit implementation, which you cannot call on the type directly.

```csharp
static TValue? ReadOrNull<TValue>(string text) where TValue : struct, IParsable<TValue>
    => TValue.TryParse(text, CultureInfo.InvariantCulture, out var value) ? value : null;

var address = ReadOrNull<EmailAddress>(" reader@example.org "); // reader@example.org

// The same value
var same = ValueParser.Parse<EmailAddress>(" reader@example.org ", CultureInfo.InvariantCulture);
```

```fsharp
let address = ValueParser.Parse<EmailAddress>(" reader@example.org ", CultureInfo.InvariantCulture)

match ValueParser.TryParse<EmailAddress>("not an address", CultureInfo.InvariantCulture) with
| true, value -> printfn "%O" value
| false, _ -> printfn "invalid"
```

When you write a type's own `TryParse`, call `ValueParser.TryParseUnderlying`. It parses the underlying type and checks
the result, and never calls the type's own parsers. `ValueParser.TryParse` would call your method again without end.

```csharp
public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out ProductName result)
    => ValueParser.TryParseUnderlying<ProductName, CharSequence>(s.Trim(), provider, out result);
```

### Update calls written for version 0.27.0

Up to version 0.27.0, `ValueParser.TryParse` and `TryParseString` took two type arguments and ignored the type's own
parser, so they could disagree with `Parse`. They still work that way, because assemblies built with those versions call
them, but they are obsolete. So is the UTF-8 `Parse` with two type arguments. Choose the new call by where the old one is:

| Where the call is | New call |
| --- | --- |
| Code that uses a value type | `TryParse<TValue>(text, provider, out result)` or `Parse<TValue>(text, provider)` |
| The value type's own `TryParse` | `TryParseUnderlying<TValue, T>(text, provider, out result)` |
| UTF-8 text, for a value type that does not implement `IUtf8SpanParsable<TSelf>` | `TryParseUnderlying<TValue, T>(utf8Text, provider, out result)` |

The new methods always take a provider. Pass `null` where the old call had none. In the last case, code that called `Parse`
can throw `FormatException` when the method returns `false`.

`Parse<TValue>` took only UTF-8 up to version 0.27.0, and now also takes strings and characters. An argument with no type
of its own, such as `[]` or `default` in C#, no longer compiles. Write `ReadOnlySpan<byte>.Empty`. In F#, annotate a
parameter whose type the compiler would have to infer from this call.

## JSON strings and dictionary keys

The string converters for wrappers check the length **after** decoding JSON escapes. For example, a `Label` can hold
120 UTF-16 code units, even if each one takes six bytes to escape. A supplementary Unicode character counts as two
code units. The converters reject malformed Unicode with `JsonException` on input and output. Replacing a malformed
character could turn two dictionary keys into the same property name.

Use a nullable type for an optional value that rejects empty text. For example, `Tag.Empty`, `Identifier.Empty` and
`Label.Empty` write `""`, which their parsers reject. A nullable property can store `null` and read it back.

## Dates and ages

`DateMonthOnly` writes a Gregorian month as `yyyy-MM`. `YearDate` represents a full date, a year alone or an empty value.
A full date needs a day and a four-digit year. An accepted timestamp keeps its written date regardless of the offset,
even at `24:00` or when rounding the seconds would move it to the next day.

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
`UnsupportedConversion`. On failure `TryConvertExact` returns `false` and a null result. Null arguments still throw.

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

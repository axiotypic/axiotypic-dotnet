# Axiotypic.Core

Applications can use these types on their own or with other Axiotypic packages.

| Types | Use |
| --- | --- |
| [`DateTime64`](#instants) | An instant, to the millisecond |
| [`Trilean`, `Ternary`](#three-valued-logic) | True, false or unknown |
| [`NaValue<T>`](#missing-values) | A value that can be missing |
| [`Range<T>`, `UnboundedRange<T>`](#ranges) | A pair of limits |
| [`AsciiString`, `CharSequence`, `BinaryValue`](#text-and-binary-values) | ASCII, UTF-16 and bytes |
| [`ISpanSerializable<T>`, `IUtf8SpanSerializable<T>`](#text-and-binary-values) | Types that read and write themselves as text |
| [`RepeatableHash64Provider`](#repeatable-hashes) | Hash codes that stay the same between runs |

## Instants

`DateTime64` holds an instant as a whole number of milliseconds since 1970-01-01T00:00:00Z. It takes eight bytes,
which is half the size of a `DateTimeOffset`. It covers the years 1 to 9999 and keeps no time zone.

```csharp
using System.Globalization;
using System.Text.Json;
using Axiotypic;

var start = DateTime64.Parse("2026-03-01T09:30:00+01:00", CultureInfo.InvariantCulture);
Console.WriteLine(start); // 2026-03-01T08:30:00.000Z

var end = start + TimeSpan.FromMinutes(45);
Console.WriteLine(end - start); // 00:45:00

Console.WriteLine(JsonSerializer.Serialize(start)); // 1772353800000
```

- **Text** defaults to ISO 8601 in UTC. `Parse` takes a date, or a date and time with an optional offset. It
  reads text without an offset as UTC. The overloads that take `NumberStyles` read a millisecond count instead.
- **JSON** is a whole number of milliseconds. For example, `1.5e3` means 1,500 milliseconds and `1.5` is invalid.
- **Finer times** round down to a whole millisecond.
- `UtcDateTime` gives a `DateTime` in UTC. `LocalDateTime` gives one in the computer's local time zone.

Choose the calendar before you group instants by day. At the Unix epoch, the date was January 1, 1970 in UTC
and December 31, 1969 in a zone five hours behind UTC.

```csharp
var instant = DateTime64.UnixEpoch;
var utcDay = instant.UtcDate;              // Same as instant.Date
var localDay = instant.LocalDateTime.Date; // Same as instant.DateTime.Date
```

```fsharp
let instant = DateTime64.UnixEpoch
let utcDay = instant.UtcDate             // Same as instant.Date
let localDay = instant.LocalDateTime.Date // Same as instant.DateTime.Date
```

`UtcDate` returns midnight with `DateTimeKind.Unspecified`. `LocalDateTime` has `DateTimeKind.Local`.

The type also implements `IBinaryInteger<T>` over its number of milliseconds, so that generic numeric code can store
and convert it. Integer arithmetic is visible only to generic code, because the sum of two instants has no meaning.

## Three-valued logic

`Trilean` is true, false or unknown. `default(Trilean)` is unknown, which `Trilean.Na` also gives. `&`, `|`, `^` and
`!` follow Kleene logic. For example, false AND unknown is false, but true AND unknown is unknown.

```csharp
using Axiotypic;

Trilean consented = true;
var eligible = Trilean.Na;

Console.WriteLine(consented & eligible); // Unknown
Console.WriteLine(consented | eligible); // True
Console.WriteLine(Ternary.Equals<int>(3, null)); // Unknown
```

`==` treats two unknown values as equal. Use `TernaryEquals` for a result that can be unknown. `ToNullableBoolean` maps
unknown to `null`, and `ToSqlBoolean` maps it to `SqlBoolean.Null`. JSON is `true`, `false` or `null`.

## Missing values

`NaValue<T>` holds a value or NA, which means "not available". Unlike `Nullable<T>`, it also takes reference types such
as `string`. JSON is the plain value or `null`.

```csharp
using Axiotypic;

NaValue<string> answer = "yes";
var skipped = NaValue<string>.Na;

Console.WriteLine(answer.Value); // yes
Console.WriteLine(skipped.IsNa); // True
Console.WriteLine(skipped == NaValue<string>.Na); // False
```

When you store a value as an `object`, a wrapped integer and a plain integer are distinct keys. A typed comparison
still lets you compare the wrapped value with the integer.

```csharp
NaValue<int> wrapped = 1;
bool sameValue = wrapped.Equals(1); // true
bool sameKey = object.Equals(wrapped, 1); // false
```

```fsharp
let wrapped = NaValue<int>.op_Implicit 1
let sameValue = wrapped.Equals(1) // true
let sameKey = System.Object.Equals(box wrapped, box 1) // false
```

If the two forms mean the same key, use `NaValue<int>` for every insertion and lookup. Rebuild mixed sets and
dictionaries from the source data. Earlier versions could lose an entry when the wrapped value came first.

`==` is false when either side is NA, but `Equals` treats two NA values as equal. Reading `Value` from NA throws
`NaValueException`. Parsing the text `NA` gives a missing value even for `NaValue<string>`. In JSON,
`"NA"` is a string and only `null` means missing. `Axiotypic.Numerics` has types for missing numbers.

### Read a text column

Use `Parse` or `TryParse` when the column reserves `NA` for missing data. Otherwise check the column's missing tokens
first. `TryParsePresent` passes all text to the underlying parser, including `NA`. A false result means the field
failed to parse. Check the result before you use the value.

Here the label column accepts every string, including the empty string. Only an absent label is missing.
The count column also treats an empty field or `-` as missing. A count of `NA` is a format error.

```csharp
using System.Globalization;
using Axiotypic;

NaValue<string> label = "NA"; // A present string
var missing = NaValue<string>.Parse("NA", null); // Missing

static NaValue<int> ReadCount(string? field)
{
    if (field is null or "" or "-")
    {
        return NaValue<int>.Na;
    }

    return NaValue<int>.TryParsePresent(field, CultureInfo.InvariantCulture, out var count)
        ? count
        : throw new FormatException("Invalid count.");
}
```

```fsharp
open System
open System.Globalization
open Axiotypic

let label = NaValue<string>.op_Implicit "NA" // A present string
let missing = NaValue<string>.Parse("NA", null) // Missing

let readCount (field: string) =
    match field with
    | null | "" | "-" -> NaValue<int>.Na
    | _ ->
        match NaValue<int>.TryParsePresent(field, CultureInfo.InvariantCulture) with
        | true, count -> count
        | _ -> raise (FormatException("Invalid count."))
```

The same rule applies to country codes. `NA` means Namibia in a present country field.
See [the country-code task in Globalization](https://github.com/axiotypic/axiotypic-dotnet/issues/611).

## Ranges

`Range<T>` includes both numeric endpoints. `UnboundedRange<T>` accepts comparable value types
and lets you omit either endpoint with `null`.

```csharp
using Axiotypic;

var pages = new Range<int>(3, 5);
Console.WriteLine(pages.Includes(5)); // True
Console.WriteLine(pages.Difference); // 2

var since = new UnboundedRange<DateOnly>(new DateOnly(2026, 1, 1), null);
Console.WriteLine(since.Includes(new DateOnly(2026, 2, 1))); // True
```

`default(Range<int>)` is empty. `new Range<int>(0, 0)` contains zero. `default(UnboundedRange<int>)` has no bounds. Both
range types reject NaN bounds and exclude NaN values for built-in floating-point types.

Use `new Range<int>(a, b)` in place of `Range<int> range = (a, b)` to make the check for reversed bounds explicit.
Both throw if `a > b`. Deconstruction and conversion to a tuple both give `(0, 0)` for an empty integer range and
for the point zero. Keep the result of `TryGetBounds` to tell them apart.

```csharp
var range = new Range<int>(0, 0);
if (range.TryGetBounds(out var lower, out var upper))
{
    Console.WriteLine($"{lower} to {upper}"); // 0 to 0
}
```

```fsharp
let range = Range<int>(0, 0)
match range.TryGetBounds() with
| true, lower, upper -> printfn "%d to %d" lower upper
| _ -> printfn "Empty"
```

System.Text.Json writes a `Range<T>` of signed or unsigned 8-, 16-, 32- or 64-bit integers as a string
such as `"3:5"`, and an empty range as `""`. For other element types, register a converter for the range.
Without one, serialization throws `NotSupportedException`.

```csharp
using System.Text.Json;
using Axiotypic;
using Axiotypic.Text.Json.Serialization;

var options = new JsonSerializerOptions { Converters = { JsonStringRangeConverter<double>.Default } };
Console.WriteLine(JsonSerializer.Serialize(new Range<double>(0.5, 2), options)); // "0.5:2"
```

With the converter, a range of `DateTime64` uses ISO 8601 text for both ends. So does a range of `NaInt<DateTime64>`, from
`Axiotypic.Numerics`. Version 0.20.0 and earlier wrote two numbers of milliseconds, such as `"0:1000"`. Read those as a
`Range<long>`, then make a `DateTime64` from each end.

`Difference` uses checked subtraction. For a wide integer interval, widen the endpoints
before subtracting, for example `(long)pages.End - pages.Start`.

## Text and binary values

Use `AsciiString` to validate ASCII input and work with its bytes. Parsing rejects characters outside ASCII.
Use `CharSequence` for UTF-16. Both types share storage with their slices. `AsMemory()` returns a read-only view.

```csharp
using Axiotypic;

if (AsciiString.TryParse("ABC-123", out var code))
{
    var prefix = code.Slice(0, 3);
    Console.WriteLine(Convert.ToHexString(prefix.AsBytes())); // 414243
}
```

`Char2` and `Char3` hold two or three UTF-16 code units. A single letter can use two units.
Case conversion treats a surrogate pair as one character. A slice can split a pair. The JSON converters
reject unpaired surrogates in values and dictionary keys.

`BinaryValue` copies its input bytes. The default text and JSON encoding is Base64. Use `G` or `B` for Base64,
`b` for Base62, `x` for lowercase hex and `X` for uppercase hex. Base62 preserves leading zero bytes.
Use it for short values. Encoding time grows with the square of the length, and decoding accepts up to
`Base62Converter.MaxDecodeLength` characters. Check the encoded length before relying on a round trip.

A type that implements `ISpanSerializable<T>` parses and formats itself in spans of characters, and reports the most
characters that it needs. `IUtf8SpanSerializable<T>` does the same for UTF-8 bytes. To write such a type as a JSON
string, derive a converter from `SpanParsableCharWritingJsonConverter<T>` or `SpanParsableByteWritingJsonConverter<T>`
in `Axiotypic.Text.Json.Serialization`.

## Repeatable hashes

The default `RepeatableHash64Provider` in `Axiotypic.Hashing` uses XxHash3.
Use it for repeatable, non-cryptographic hashing. Keep the same provider when comparing stored hashes.
The results of `Combine` and `CombineHashCodes` depend on the order and the number of the hash codes.

The provider hashes representations. For example, `1.0m` and `1.00m` have different scales, and
positive and negative floating-point zero have different bits. For `DateTimeOffset`, the provider hashes
the local clock ticks. To compare instants across offsets, hash `UtcTicks`.

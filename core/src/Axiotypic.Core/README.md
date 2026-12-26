# Axiotypic.Core

Small general-purpose types that the other families build on. An application can use them without the rest of
those families.

| Types | Use |
| --- | --- |
| [`DateTime64`](#instants) | An instant, to the millisecond |
| [`Trilean`, `Ternary`](#three-valued-logic) | True, false or unknown |
| [`NaValue<T>`](#missing-values) | A value that can be missing |
| [`Range<T>`, `UnboundedRange<T>`](#ranges) | A pair of limits |
| [`AsciiString`, `CharSequence`, `BinaryValue`](#text-and-binary-values) | Validated text and bytes |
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

- **Text** is ISO 8601 in UTC, whatever the culture. `Parse` takes a date, or a date and time with an optional offset. It
  reads text without an offset as UTC.
- **JSON** is the number of milliseconds.
- **Finer times** round down to a whole millisecond.
- `UtcDateTime` gives a `DateTime` in UTC. `DateTime` gives one in the local time of the computer.

The type also implements `IBinaryInteger<T>` over its number of milliseconds, so that generic numeric code can store
and convert it. Integer arithmetic is visible only to generic code, because the sum of two instants has no meaning.

## Three-valued logic

`Trilean` is true, false or unknown. `default(Trilean)` is unknown, which `Trilean.Na` also gives. `&`, `|`, `^` and
`!` follow Kleene logic, as SQL does. A result is unknown only when the unknown input could change it.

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

`==` is false when either side is NA, but `Equals` treats two NA values as equal. Reading `Value` from NA throws
`NaValueException`. `Axiotypic.Numerics` has types for missing numbers.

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

`default(Range<int>)` is empty. `new Range<int>(0, 0)` contains zero. `default(UnboundedRange<int>)` has no bounds.

System.Text.Json writes a range of 8 to 64-bit integers as a string such as `"3:5"`, and an empty range as `""`. Add a
converter for any other element type. Without one, serialization throws `NotSupportedException`.

```csharp
using System.Text.Json;
using Axiotypic;
using Axiotypic.Text.Json.Serialization;

var options = new JsonSerializerOptions { Converters = { JsonStringRangeConverter<double>.Default } };
Console.WriteLine(JsonSerializer.Serialize(new Range<double>(0.5, 2), options)); // "0.5:2"
```

A range of `DateTime64` is written as the ISO 8601 text of both ends. So is a range of `NaInt<DateTime64>`, from
`Axiotypic.Numerics`. Version 0.20.0 and earlier wrote two numbers of milliseconds, such as `"0:1000"`. Read those as a
`Range<long>`, then make a `DateTime64` from each end.

`Difference` uses checked subtraction. For a wide integer interval, widen the endpoints
before subtracting, for example `(long)pages.End - pages.Start`.

## Text and binary values

Use `AsciiString` to validate ASCII input and work with its bytes. Parsing rejects characters
outside ASCII. A slice shares the original storage.

```csharp
using Axiotypic;

if (AsciiString.TryParse("ABC-123", out var code))
{
    var prefix = code.Slice(0, 3);
    Console.WriteLine(Convert.ToHexString(prefix.AsBytes())); // 414243
}
```

`BinaryValue` holds bytes and converts them to and from hexadecimal, Base64 and Base62 text. Base62 preserves leading
zero bytes. Use it for short values: encoding time grows with the square of the length, and decoding accepts up to
`Base62Converter.MaxDecodeLength` characters. Check the encoded length before relying on a round trip for large inputs.

A type that implements `ISpanSerializable<T>` parses and formats itself in spans of characters, and reports the most
characters that it needs. `IUtf8SpanSerializable<T>` does the same for UTF-8 bytes. To write such a type as a JSON
string, derive a converter from `SpanParsableCharWritingJsonConverter<T>` or `SpanParsableByteWritingJsonConverter<T>`
in `Axiotypic.Text.Json.Serialization`.

## Repeatable hashes

The default `RepeatableHash64Provider` in `Axiotypic.Hashing` uses XxHash3.
Use it for repeatable, non-cryptographic hashing. Keep the same provider when comparing stored hashes.
The results of `Combine` and `CombineHashCodes` depend on the order and the number of the hash codes.

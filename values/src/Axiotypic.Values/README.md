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
`EmailAddress.Empty`. The constructors reject blank input. For a required address, check that parsing succeeded and that
`IsEmpty` is `false`. Equality is case-sensitive even in the domain.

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

### Choose an overload

Each type that can be parsed has the overloads of `DateOnly`. `Parse` and `TryParse` take a string or a span of
characters, with or without a provider. `TryFormat` writes to a span, with or without a format and provider.

```csharp
using System.Globalization;
using Axiotypic.Values.Units;

var invariant = CultureInfo.InvariantCulture;
var line = "2.5 L, 40 mm";
var comma = line.IndexOf(',');

var volume = Volume.Parse(line.AsSpan(0, comma), invariant);
var hasLength = Length.TryParse(line.AsSpan(comma + 1), invariant, out var length);

Span<char> buffer = stackalloc char[32];
if (hasLength && length.TryFormat(buffer, out var written, "F1", invariant))
{
    Console.WriteLine(buffer[..written].ToString()); // 40.0 mm
}
```

```fsharp
open System
open System.Globalization
open Axiotypic.Values.Units

let invariant = CultureInfo.InvariantCulture
let line = "2.5 L, 40 mm"
let comma = line.IndexOf ','

let volume = Volume.Parse(line.AsSpan(0, comma), invariant)

match Length.TryParse(line.AsSpan(comma + 1), invariant) with
| true, length -> printfn "%s" (length.ToString("F1", invariant)) // 40.0 mm
| false, _ -> printfn "not a length"
```

`Parse` throws `ArgumentNullException` for a null string and `FormatException` for text that it cannot read. `TryParse`
returns `false` for both. If a span is too short, `TryFormat` returns `false` and sets `charsWritten` to zero.

An F# function needs the type of its parameter to choose between a string and a span. Write
`let parse (text: string) = Length.Parse text`.

The types differ in what they do with a format and a provider:

| Type | Format | Provider |
| --- | --- | --- |
| `Length`, `Mass`, `Volume` | A number format, for the amount | Used to read and write the amount. Without one, the current culture is used |
| `DateMonthOnly`, `YearDate` | A date format. The default is ISO 8601, and a year alone ignores it | Used with a date format, and to read a date that is not in ISO 8601 |
| `AgeInMonths` | Ignored | Only its negative sign is used |
| `Tag`, `Identifier`, `AlphaCode`, `AlphaNumericCode`, `Etag`, `UriSlug`, `UriAsciiPath` | `G` for no change, `L` for lowercase or `U` for uppercase. Others throw `FormatException` | Ignored |
| `Label`, `Code`, `EmailAddress`, `ContainsPattern`, `LikePattern`, `UnitCode` | Ignored | Ignored |

`Length`, `Mass` and `Volume` also have `ToString(format)` and `ToString(provider)`. `DateMonthOnly` and `YearDate` have
`ToString(format)`, and `AgeInMonths` has `ToString(provider)`. Use `ToString(format, provider)` with the others.

`UnitOfLength`, `UnitOfMass` and `UnitOfVolume` are classes, and their `Parse` and `TryParse` take no provider, because
a unit has the same abbreviation in every culture. They throw the same exceptions.

### Update parsing calls written for version 0.28.0

- `Length`, `Mass`, `Volume` and `UnitCode` now use the parameter names `s`, `provider` and `result`. Change a call that
  names `value`, `text`, `formatProvider`, `length`, `mass`, `volume` or `code`.
- `Mass.Parse` and `Volume.Parse` throw `ArgumentNullException` for null. They threw `FormatException`.
- `Parse` on `UnitOfLength`, `UnitOfMass` and `UnitOfVolume` throws `FormatException` for an unknown unit. It threw
  `ArgumentOutOfRangeException`. For null, `UnitOfLength` and `UnitOfMass` now throw `ArgumentNullException`. For an
  empty string, `UnitOfVolume` now throws `FormatException`.
- An F# function such as `let parse text = Tag.Parse text` no longer compiles. Annotate the parameter, as above.
- If your project enables the analyzer rule CA1305, it now reports calls such as `length.ToString()` and
  `UnitCode.Parse(text)`. Pass a culture.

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

## Convert and add up collections

Use LINQ or the F# collection functions to read the numbers or text inside a collection of wrappers, and the wrapper's
own factories to go the other way. `CountValue` below stands for your own `[AddableValue]` wrapper around an `int` that
rejects negative numbers.

```csharp
CountValue[] counts = [CountValue.FromValue(2), CountValue.FromValue(3)];

int[] numbers = counts.Select(static v => (int)v).ToArray(); // [2, 3]
int total = counts.Sum(static v => (int)v);                  // 5
CountValue[] wrapped = numbers.Select(CountValue.FromValue).ToArray();
```

```fsharp
let counts = [| CountValue.FromValue 2; CountValue.FromValue 3 |]

let numbers = counts |> Array.map int // [| 2; 3 |]
let total = counts |> Array.sumBy int // 5
let wrapped = numbers |> Array.map CountValue.FromValue
```

In generic code, where `TValue` is an `IValue<TValue, T>`, write `values.Select(TValue.ConvertTo)` and
`numbers.Select(TValue.FromValue)`.

Choose how to create a wrapper by where the number comes from:

| The number | Call | If it is invalid |
| --- | --- | --- |
| May be invalid, such as input from a person or a file | `CountValue.TryFromValue(number, out var count)` | Returns `false` |
| Should be valid, so an invalid one is a mistake in the program | `CountValue.FromValue(number)` | Throws `ArgumentOutOfRangeException` |
| Is a constant, or you have checked it | `(CountValue)5`, which does the same as `FromValue` | Throws `ArgumentOutOfRangeException` |

These are the exceptions of generated wrappers. A wrapper written by hand can throw another one. If it does not define
`FromValue`, generic code that calls it gets `InvalidCastException`.

### Choose a sum

`ValueCollectionExtensions` has two sums for what LINQ does not cover. `SumPrimitives` returns a number, and `Sum` with
two type arguments returns a wrapper. Both also take a span.

```csharp
int number = ValueCollectionExtensions.SumPrimitives<CountValue, int>(counts.AsSpan(0, 1)); // 2
CountValue all = counts.Sum<CountValue, int>();                                            // 5
```

```fsharp
let number = ValueCollectionExtensions.SumPrimitives<CountValue, int>(ReadOnlySpan(counts, 0, 1)) // 2
let all: CountValue = counts.Sum() // 5. F# works out the type arguments.
```

| | LINQ `Sum` with a selector | `SumPrimitives` and `Sum<TValue, T>` |
| --- | --- | --- |
| Types | `int`, `long`, `float`, `double` and `decimal`. C# adds smaller integers as `int` and `uint` as `long`. `ulong` does not compile. | Any number type, without widening |
| Integer overflow | Throws `OverflowException` | Throws `OverflowException` |
| `float` | Adds as `double`, then rounds once | Rounds to `float` at each step |
| Empty collection | Zero | Zero. `Sum` throws if the wrapper rejects zero. |
| Spans | No | Yes |

`Sum<TValue, T>` validates only the total, so the sums on the way can be outside the wrapper's range. Adding wrappers
with `+` validates each step.

In F#, `Seq.sumBy` and `Array.sumBy` also check for overflow and add in the number's own type, without widening. Use them
for a number, and the sums above for a span or a wrapper.

A null collection throws `ArgumentNullException` when you call a sum as an extension method. From C# 14, a null array that
you pass to `ValueCollectionExtensions.Sum` or `SumPrimitives` becomes an empty span. It then follows the row for an empty
collection above, so `SumPrimitives` gives zero and `Sum` throws if the wrapper rejects zero.

### Replace helpers removed after version 0.27.0

Each of these needed two type arguments in C#. A shorter call does the same work:

| Removed call | C# | F# |
| --- | --- | --- |
| `values.ToPrimitiveArray<CountValue, int>()` | `values.Select(static v => (int)v).ToArray()` | `values \|> Seq.map int \|> Seq.toArray` |
| `values.ToPrimitiveList<CountValue, int>()` | `values.Select(static v => (int)v).ToList()` | `values \|> Seq.map int \|> ResizeArray` |
| `values.Count<CountValue, int>()` | `values.Count()` | `Seq.length values` |
| `number.CastToValue<CountValue, int>()` | `CountValue.FromValue(number)` | `CountValue.FromValue number` |

`CastToValue` threw `InvalidCastException` for an invalid number. `FromValue` on a generated wrapper throws
`ArgumentOutOfRangeException`, so change any `catch` that expects the old exception. To keep the old exception, throw it
yourself when `TryFromValue` returns `false`. The other replacements throw the same exceptions as before.

If you know that a collection is not null, you can read its `Length` or `Count` property instead of calling `Count()`.
For a null collection, the property throws `NullReferenceException`, but `values.Count()` and `Enumerable.Count(values)`
throw `ArgumentNullException`, as the removed method did.

F# worked out the type arguments of the removed calls, so look for `values.Count()` and `values.ToPrimitiveArray()` too.
`values.Count()` still compiles if the file opens `System.Linq`. Rebuild any assembly that used the removed members.

## JSON strings and dictionary keys

The string converters for wrappers check the length **after** decoding JSON escapes. For example, a `Label` can hold
120 UTF-16 code units, even if each one takes six bytes to escape. A supplementary Unicode character counts as two
code units. The converters reject malformed Unicode with `JsonException` on input and output. Replacing a malformed
character could turn two dictionary keys into the same property name.

A wrapper written as a JSON number can be a dictionary key too. `AgreementLevel` below stands for your own wrapper around
an `int`. In C# use

```csharp
var counts = new Dictionary<AgreementLevel, int> { [AgreementLevel.Agree] = 1 };
var json = JsonSerializer.Serialize(counts); // {"1":1}
```

In F# use

```fsharp
let counts = Dictionary<AgreementLevel, int>()
counts[AgreementLevel.Agree] <- 1
let json = JsonSerializer.Serialize counts // {"1":1}
```

The key is the number in quotes, in any culture. A key is read only if it is spelled as a JSON number that the wrapper
accepts. So `"007"`, `"+7"` and `" 7"` throw `JsonException`, although System.Text.Json reads the first two as keys of
type `int`. NaN and infinity cannot be keys. If you derive a converter that writes values in another form, override
`ReadAsPropertyName` and `WriteAsPropertyName` too, or its keys stay numbers.

Two names can still be the same key, such as `"1"` and `"1.0"` for a `double` or `decimal`, or `"0"` and `"-0"` for a
signed type. The last value then replaces the earlier ones, as it does for the plain types. To refuse such input, set
`JsonSerializerOptions.AllowDuplicateProperties` to `false`. `YearDate`, `Length`, `Mass` and `Volume` cannot be keys.

A converter does not write a value or key that it could not read back. See [the next section](#missing-empty-and-uninitialized-values).

## Missing, empty and uninitialized values

Every type here is a struct, so a property that nobody set holds the type's default value. The default means something
different for each type:

| Type | Empty text | Default value | Default in JSON | Test for the default |
| --- | --- | --- | --- | --- |
| `Tag`, `Identifier`, `Label` | Rejected | Uninitialized, also called `Empty` | Throws | `!value.IsInitialized` |
| `AlphaCode`, `AlphaNumericCode`, `Etag`, `ContainsPattern` | Rejected | Uninitialized | Throws | `!value.IsInitialized` |
| `Code`, `EmailAddress` | Valid, and so is blank text | `Empty` | `""` | `value.IsEmpty` |
| `LikePattern`, `UriSlug`, `UriAsciiPath` | Valid | `Empty` | `""` | `value.IsEmpty` |
| `YearDate` | Valid | `Empty` | `""` | `value.IsEmpty` |
| `DateMonthOnly` | Rejected | January of year 1 | `"0001-01"` | None, because it is a valid month |
| `AgeInMonths` | Rejected | Zero months | `"0:0"` | None, because zero is a valid age |
| `Length`, `Mass` | Rejected | Zero | `"0 mm"`, `"0g"` | None, because zero is a valid amount |
| `Volume` | Valid in JSON only | No unit, which differs from zero | `""` | `value.Units is null` |
| `UnitCode` | Rejected | Uninitialized | No converter | `value.Text.Length == 0` |

Blank text is text with only whitespace. `Code` and `EmailAddress` read it as `Empty`. `ContainsPattern` and
`LikePattern` keep the spaces. The other text types reject it.

Use a nullable type for a value that can be missing. Parsing checks only the syntax, so check separately that a required
value is present.

```csharp
using System.Text.Json;
using Axiotypic.Values;

var card = new Card(new Label("Writing card"), null, new EmailAddress("ada@example.org"));
Console.WriteLine(JsonSerializer.Serialize(card));
// {"Title":"Writing card","Category":null,"Contact":"ada@example.org"}

var hasRequiredValues = card.Title.IsInitialized && !card.Contact.IsEmpty;
Console.WriteLine(hasRequiredValues); // True

record Card(Label Title, Tag? Category, EmailAddress Contact);
```

```fsharp
open System.Text.Json
open Axiotypic.Values

type Card =
    { Title: Label
      Category: Tag option
      Contact: EmailAddress }

let card =
    { Title = Label "Writing card"
      Category = None
      Contact = EmailAddress "ada@example.org" }

printfn "%s" (JsonSerializer.Serialize card)
// {"Title":"Writing card","Category":null,"Contact":"ada@example.org"}

let hasRequiredValues = card.Title.IsInitialized && not card.Contact.IsEmpty
printfn "%b" hasRequiredValues // true
```

### Upgrade from 0.27.0 or earlier

Up to version 0.27.0, an uninitialized `Tag`, `Identifier`, `Label`, `AlphaCode`, `AlphaNumericCode`, `Etag` or
`ContainsPattern` was written to JSON as `""`, as a value or a dictionary key. The same converter then refused to read
it. Writing one now throws `InvalidOperationException`. So does writing the default of your own wrapper if
its text or number cannot be read back. All JSON that could be read before can still be read.

Change an optional `Tag` property to `Tag?`, and set it to `null` in place of `Tag.Empty`. If you must exchange `""` with
another program, or read old JSON that contains it, derive a converter that accepts it. It then writes `""` too:

```csharp
using Axiotypic.Values;
using Axiotypic.Values.Text.Json.Serialization;

public sealed class EmptyTagConverter : JsonStringTagConverter
{
    protected override bool TryParse(ReadOnlySpan<char> data, out Tag value)
    {
        value = Tag.Empty;
        return data.IsEmpty || base.TryParse(data, out value);
    }
}
```

Add it to `JsonSerializerOptions.Converters`, or name it in `[JsonConverter]` on one property. `JsonStringIdentifierConverter`
and `JsonStringLabelConverter` work the same way.

## Averages

To average wrappers around a number, use LINQ and convert each value to its number. The mean of integers keeps its
fraction. `Points` below stands for your own wrapper around an `int`.

```csharp
Points[] scores = [(Points)1, (Points)2];
var mean = scores.Average(static v => (int)v); // 1.5
```

```fsharp
let scores = [| Points.op_Explicit 1; Points.op_Explicit 2 |]
let mean = scores.Average(fun v -> int v) // 1.5, with System.Linq open
```

LINQ does not take spans. For a span, pass the same conversion to `ValueCollectionExtensions.Average`:

```csharp
ReadOnlySpan<Points> span = scores;
var mean = ValueCollectionExtensions.Average(span, static v => (int)v); // 1.5
```

```fsharp
let mean = ValueCollectionExtensions.Average(ReadOnlySpan scores, (fun v -> int v)) // 1.5
```

The type that the conversion returns sets the arithmetic, as it does in LINQ:

| Conversion returns | Added as | Mean | If the sum is too large |
| --- | --- | --- | --- |
| `int` | `long` | `double` | Cannot happen in a span |
| `long` | `Int128` (LINQ uses `long`) | `double` | Cannot happen in a span. LINQ throws `OverflowException`. |
| `float` | `double` | `float` | Cannot happen in a span |
| `double` | `double` | `double` | The mean is infinite |
| `decimal` | `decimal` | `decimal` | Throws `OverflowException` |

An empty span or sequence throws `InvalidOperationException`. A `double` holds 15 to 17 significant digits, so convert to
`decimal` if the mean of large integers needs more. Convert a wrapper around a `decimal` to `decimal` to stay in decimal
arithmetic. A `decimal` holds 28 to 29 digits. Each addition and the division round if the exact result needs more.

`AveragePrimitives` is different. It takes only wrappers with a `+` operator. It returns the type inside the wrapper, so
for integers it drops the fraction:

```csharp
scores.AveragePrimitives<Points, int, long>();   // 1
scores.AveragePrimitives<Points, int, double>(); // 1
```

The last type argument is the accumulator, the type used to add and divide. The result is still converted to `int`, toward
zero. A wider accumulator makes overflow less likely, but the sum can still be too large for it. For example, an `int`
cannot hold the sum of 32,769 `ushort` values of 65,535. A `long` can hold the sum of any span of `int` values. Use
`AveragePrimitives` when you need a result of the underlying type.

## Dates and ages

`DateMonthOnly` writes a Gregorian month as `yyyy-MM`. `YearDate` represents a full date, a year alone or an empty value.
A full date needs a day and a four-digit year. An accepted timestamp keeps its written date regardless of the offset,
even at `24:00` or when rounding the seconds would move it to the next day.

In JSON, `YearDate` writes full dates as `"yyyy-MM-dd"`, years as numbers and empty
values as `""`. The number `1` is a legacy spelling of the empty value, so year one
is written as `"0001"`. `AgeInMonths` uses `"years:months"`. Each part may have a sign.

### Keep the precision of a date

A source can give a full date, a month or only a year. Keep what it gives. `YearDate` does not accept a month, so hold
one in a `DateMonthOnly`. Try `YearDate` first, because `DateMonthOnly` also reads a full date and drops its day.

```csharp
using System.Globalization;
using Axiotypic.Values;

foreach (var text in new[] { "2024-05-17", "2024-05", "2024", "", "2023-02-29" })
{
    if (YearDate.TryParse(text, CultureInfo.InvariantCulture, out var date))
    {
        Console.WriteLine(date.IsEmpty ? "empty" : date.HasYearOnly ? $"year {date}" : $"date {date}");
    }
    else if (DateMonthOnly.TryParse(text, CultureInfo.InvariantCulture, out var month))
    {
        Console.WriteLine($"month {month}");
    }
    else
    {
        Console.WriteLine($"invalid {text}");
    }
}
// date 2024-05-17
// month 2024-05
// year 2024
// empty
// invalid 2023-02-29
```

```fsharp
open System.Globalization
open Axiotypic.Values

for text in [ "2024-05-17"; "2024-05"; "2024"; ""; "2023-02-29" ] do
    match YearDate.TryParse(text, CultureInfo.InvariantCulture) with
    | true, date when date.IsEmpty -> printfn "empty"
    | true, date when date.HasYearOnly -> printfn $"year {date}"
    | true, date -> printfn $"date {date}"
    | _ ->
        match DateMonthOnly.TryParse(text, CultureInfo.InvariantCulture) with
        | true, month -> printfn $"month {month}"
        | _ -> printfn $"invalid {text}"
```

Empty text gives `YearDate.Empty`. Check `IsEmpty` first, because that value is neither a date nor a year. Use `YearDate?`
if a date can be missing.

To join on a date or calculate an age, read `FullDate`. It is null for a year alone and for an empty value.
`ToDateOnly` and `ToDateTime` always return a date, and give 1 January 2024 for the year 2024. A join would then match
people whose birthday nobody recorded.

```csharp
using Axiotypic.Values;

Person[] people = [new("Ada", new(2024, 1, 1)), new("Ben", new(2024)), new("Cy", YearDate.Empty)];
Visit[] visits = [new(new(2024, 1, 1), "Clinic A")];

// LINQ to Objects skips null keys, so only Ada matches.
var seenAtBirth = people.Join(
    visits, person => person.Birth.FullDate, visit => (DateOnly?)visit.Date, (person, visit) => person.Name);
Console.WriteLine(string.Join(", ", seenAtBirth)); // Ada

Console.WriteLine(AgeOn(new(2024, 3, 31), people[0].Birth)); // 0:2
Console.WriteLine(AgeOn(new(2024, 3, 31), people[1].Birth) is null); // True

// The age in completed months, or null if the birth date is not fully known
static AgeInMonths? AgeOn(DateOnly date, YearDate birth)
{
    if (birth.FullDate is not { } born)
    {
        return null;
    }

    var age = new DateMonthOnly(date) - new DateMonthOnly(born);
    return date.Day < born.Day ? age.AddMonths(-1) : age;
}

record Person(string Name, YearDate Birth);
record Visit(DateOnly Date, string Place);
```

```fsharp
open System
open System.Linq
open Axiotypic.Values

let people = [ "Ada", YearDate(2024, 1, 1); "Ben", YearDate 2024; "Cy", YearDate.Empty ]
let visits = [ (DateOnly(2024, 1, 1), "Clinic A") ]

// LINQ to Objects skips null keys, so only Ada matches.
let seenAtBirth =
    people.Join(
        visits,
        (fun (_, birth: YearDate) -> birth.FullDate),
        (fun (date, _) -> Nullable date),
        (fun (name, _) _ -> name)
    )

printfn "%s" (String.Join(", ", seenAtBirth)) // Ada

// The age in completed months, or None if the birth date is not fully known
let ageOn (date: DateOnly) (birth: YearDate) =
    birth.FullDate
    |> Option.ofNullable
    |> Option.map (fun born ->
        let age = DateMonthOnly date - DateMonthOnly born
        if date.Day < born.Day then age.AddMonths -1 else age)
```

If you only have a year and month, subtract two `DateMonthOnly` values. The result counts from month to month, so it can
be one more than the completed months.

If an analysis needs a day, choose it where the reader can see it:

```csharp
var month = new DateMonthOnly(2024, 5);
DateOnly start = month.StartOfMonth; // 2024-05-01
DateOnly startOfYear = new DateMonthOnly(2024, 1).StartOfMonth; // 2024-01-01
```

```fsharp
let month = DateMonthOnly(2024, 5)
let start = month.StartOfMonth // 2024-05-01
let startOfYear = DateMonthOnly(2024, 1).StartOfMonth // 2024-01-01
```

`DateMonthOnly.TotalMonths` is `Year * 12 + Month`, so January of year 1 is 13. Use it to order months or to find how far
apart they are. For a number that starts at zero, like `DateOnly.DayNumber`, use
`(month - DateMonthOnly.MinValue).TotalMonths`.

## Lengths, masses and volumes

`Length`, `Mass` and `Volume` hold an amount as a `double`. Each has a factory for every built-in unit, and `From` takes
the unit as an argument. `GetValueIn` returns the amount in another unit.

```csharp
using System;
using Axiotypic.Values.Units;

var route = Length.FromKilometers(1.5);
var dose = Mass.FromMilligrams(250);
var bottle = Volume.From(2, UnitOfVolume.Liter); // The same as Volume.FromLiters(2)

Console.WriteLine(route.GetValueIn(UnitOfLength.Meter)); // 1500
Console.WriteLine(dose.GetValueIn(UnitOfMass.Gram)); // 0.25
Console.WriteLine(bottle.GetValueIn(UnitOfVolume.Milliliter)); // 2000
```

```fsharp
open Axiotypic.Values.Units

let route = Length.FromKilometers 1.5
let dose = Mass.FromMilligrams 250.0
let bottle = Volume.From(2.0, UnitOfVolume.Liter) // The same as Volume.FromLiters 2.0

printfn "%g" (route.GetValueIn UnitOfLength.Meter) // 1500
printfn "%g" (dose.GetValueIn UnitOfMass.Gram) // 0.25
printfn "%g" (bottle.GetValueIn UnitOfVolume.Milliliter) // 2000
```

| Type | Factories | Stored unit |
| --- | --- | --- |
| `Length` | `FromMillimeters`, `FromCentimeters`, `FromMeters`, `FromKilometers` | Millimeters |
| `Mass` | `FromMilligrams`, `FromGrams`, `FromKilograms`, `FromOunces`, `FromPounds` | Grams |
| `Volume` | `FromMicroliters`, `FromMilliliters`, `FromLiters`, `FromCubicMillimeters`, `FromCubicCentimeters`, `FromCubicMeters` | The unit it was given |

A factory throws `ArgumentOutOfRangeException` if the amount is not finite, or is too large once it is converted to
millimeters, grams or microliters. It stores negative zero as zero. A null unit throws `ArgumentNullException`. The
default `Volume` has no unit, so `GetValueIn` throws `InvalidOperationException`.

`GetValueIn` returns a plain number, and you must keep track of its unit. To change the unit that a `Volume` carries,
create another one: `Volume.From(bottle.GetValueIn(UnitOfVolume.Milliliter), UnitOfVolume.Milliliter)`. A `Length` or
`Mass` has only its stored unit, so choose another when you format it, as in `route.ToString(UnitOfLength.Meter)`. For
[decimal quantities](#decimal-quantities), `UnitConverter` returns a new quantity that carries the target unit.

The older `ConvertValueTo`, `Volume.Liter`, `Volume.Milliliter`, `Volume.CubicCentimeter` and `Volume.CubicMeter` still
work and give the same results as `GetValueIn` and the matching factories.

### Custom units

You can define a `UnitOfMass` or a `UnitOfVolume`, but not a `UnitOfLength`. Give its size in grams or microliters, then
pass it to `From` or `GetValueIn`.

```csharp
using System;
using System.Text.Json;
using Axiotypic.Values.Units;

var cup = new UnitOfVolume(250_000, "metric cup", "cup");
var flour = Volume.From(2, cup);
Console.WriteLine(flour); // 2 cup
Console.WriteLine(flour.GetValueIn(UnitOfVolume.Milliliter)); // 500

var json = JsonSerializer.Serialize(flour); // 500000 μL, with the μ escaped
Console.WriteLine(JsonSerializer.Deserialize<Volume>(json) == flour); // True
```

```fsharp
open System.Text.Json
open Axiotypic.Values.Units

let cup = UnitOfVolume(250_000.0, "metric cup", "cup")
let flour = Volume.From(2.0, cup)
printfn "%O" flour // 2 cup
printfn "%g" (flour.GetValueIn UnitOfVolume.Milliliter) // 500

let json = JsonSerializer.Serialize [| flour |] // 500000 μL, with the μ escaped
let read = nonNull (JsonSerializer.Deserialize<Volume[]> json)
printfn "%b" (read[0] = flour) // true
```

Parsing knows only the built-in units. So `Volume.TryParse` returns `false` for `"2 cup"`, and reads an abbreviation that
your unit shares with a built-in one as the built-in unit. To write text that must be read back as an equal volume, use
microliters, because equality compares them and converting to another unit can change the last digit. Use the invariant
culture on both sides. The `2,5` that a French culture writes is read as 25 by an American one.

```csharp
using System.Globalization;
using Axiotypic.Values.Units;

var flour = Volume.From(2, new UnitOfVolume(250_000, "metric cup", "cup"));
var text = flour.ToStringInvariant(UnitOfVolume.Microliter); // 500000 μL
var read = Volume.Parse(text, CultureInfo.InvariantCulture); // Equal to flour
```

```fsharp
open System.Globalization
open Axiotypic.Values.Units

let flour = Volume.From(2.0, UnitOfVolume(250_000.0, "metric cup", "cup"))
let text = flour.ToStringInvariant UnitOfVolume.Microliter // 500000 μL
let read = Volume.Parse(text, CultureInfo.InvariantCulture) // Equal to flour
```

JSON is safe without that step. A volume in a custom unit is written in microliters. The volume read back is equal,
but its unit is the microliter. A `Mass` never keeps a custom unit, because it stores only grams.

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
given, except that JSON replaces a [custom unit](#custom-units). The default `Volume` has no unit and is written as `""`
in JSON. It differs from a volume of zero.

Because of that default, `Volume.Units` and `IQuantity<TAmount, TUnits>.Units` can be null. `Length.Units` and
`Mass.Units` never are. In C#, check the units before you use them.

```csharp
using System;
using Axiotypic.Values.Units;

Volume[] volumes = [default, Volume.FromLiters(0)];
foreach (var volume in volumes)
{
    Console.WriteLine(volume.Units is { } units ? units.Abbreviation : "not set"); // not set, then L
}
```

In F#, match the units with `null`.

```fsharp
open Axiotypic.Values.Units

for volume in [ Unchecked.defaultof<Volume>; Volume.FromLiters 0.0 ] do
    match volume.Units with
    | null -> printfn "not set"
    | units -> printfn $"{units.Abbreviation}"
```

In JSON, the decimal separator is always a point, and digits cannot be grouped. Reading `"2,5 L"` or `"1,250.5 L"` throws
`JsonException`. Write `"2.5 L"` or `"1250.5 L"`.

To read text that a person typed, call `TryParse` with their culture. Digits can be grouped only where that culture groups
them. In en-US, `"1,250.5 L"` is read, and `"2,5 L"` is refused because it probably has a decimal comma. In de-DE,
`"2,5 L"` is 2.5 liters, and `"2.5 L"` is refused. `"2,500 L"` is 2500 liters in en-US and 2.5 liters in de-DE, so the
wrong culture can still give a wrong amount.

F# callers can use this API directly or add `Axiotypic.Values.FSharp` for typed bindings.

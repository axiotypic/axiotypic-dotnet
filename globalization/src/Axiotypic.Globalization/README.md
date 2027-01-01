# Axiotypic.Globalization

Use `LanguageTag` for language tags such as `en-GB` and `zh-Hant`. Use the shorter code types when the field requires a
particular ISO code. Use `Money` for an amount in a currency. The package targets .NET 11.

| Type | Accepted input | Stored form |
| --- | --- | --- |
| `LanguageTag` | Language tags up to 35 ASCII characters | Original case |
| `LanguageCode2` | ISO 639-1 two-letter language codes | Lowercase |
| `CountryCode` | Official and user-assigned ISO 3166-1 two-letter country codes | Uppercase |
| `CountryCode3` | Official ISO 3166-1 three-letter country codes | Uppercase |
| `CurrencyCode` | ISO 4217 three-letter currency codes, and four withdrawn ones | Uppercase |

## Parse and compare

The C# examples use reflection for JSON. To run one as a file-based app, use
`dotnet run --file App.cs -p:PublishAot=false --` with a reference to this package.

```csharp
using System;
using System.Text.Json;
using Axiotypic.Globalization;

var tag = LanguageTag.FromString("en-gb");
Console.WriteLine(tag == LanguageTag.EnglishUk);       // True
Console.WriteLine(tag.LanguagePartEquals(LanguageTag.EnglishUs)); // True
Console.WriteLine(tag.ToStringFormatted());           // en-GB
Console.WriteLine(JsonSerializer.Serialize(tag));     // "en-gb"

var country = CountryCode.FromString("gb");
Console.WriteLine(JsonSerializer.Serialize(country)); // "GB"
```

Tag comparison ignores case. `ToString()` and JSON preserve the input case. `ToStringFormatted()` and the `N` format for
character and UTF-8 buffers apply conventional casing to language, script and region subtags.

The parser checks syntax and rejects repeated variants and extension singletons, such as `de-1901-1901` and
`en-a-foo-A-bar`. It accepts private-use tags such as `x-a`. It does not check subtags against a registry. Its
35-character limit excludes some longer tags.

`GetCultureInfo` depends on the cultures available on the host. .NET caches each culture it returns, so check incoming
tags against the cultures you support before calling it. `FromCultureInfo` maps the invariant culture to `und`
(undetermined). It throws `ArgumentOutOfRangeException` for a nonempty name that fails the tag parser, such as a
name with an underscore.

## Look up codes

`IsoLanguageCodes` and `IsoCountryCodes` expose the code sets the parsers use.
The sets match ISO 639-1 and ISO 3166-1 as of December 2026. They exclude withdrawn codes, such as
`sh` and `AN`, and exceptionally reserved codes, such as `EU`.

For example, `CountryCode.FromString("XK")` succeeds because XK is user-assigned.
Check `IsoCountryCodes.OfficiallyAssignedAlpha2.Contains(country)` when a field requires
an official code. The package does not supply display names or choose a language for a country.

A country, language or currency code created with `default` holds no code. Formatting, serializing or converting
it throws an `InvalidOperationException`. Compare a value with `default` to test for one. A `LanguageTag` created with
`default` is empty instead. It formats as empty text. Writing it to JSON throws `InvalidOperationException`, because the
text could not be read back.

## Read a country field that can be missing

`"NA"` is the country code for Namibia. `NaValue<CountryCode>.Parse(text, null)` treats it as missing. Use the column's
rules to decide whether a field is missing, then parse any present text with `CountryCode.Parse` before wrapping it.

Here only `null` means missing. An empty string or a malformed code such as `"N1"` throws `FormatException`.

```csharp
using System;
using System.Text.Json;
using Axiotypic;
using Axiotypic.Globalization;

static NaValue<CountryCode> ReadCountry(string? text)
{
    return text is null ? NaValue<CountryCode>.Na : CountryCode.Parse(text);
}

Console.WriteLine(JsonSerializer.Serialize(ReadCountry("NA"))); // "NA"
Console.WriteLine(JsonSerializer.Serialize(ReadCountry(null))); // null
```

```fsharp
open Axiotypic
open Axiotypic.Globalization

let readCountry (text: string | null) =
    match text with
    | null -> NaValue<CountryCode>.Na
    | code -> NaValue<CountryCode>.op_Implicit(CountryCode.Parse(code))
```

## Money and currencies

`Money` holds a `decimal` amount and a `CurrencyCode`. Amounts in different currencies are unequal. Adding, subtracting
or ordering them throws `CurrencyMismatchException`. `TryCompare` returns `false` instead.

```csharp
using System;
using System.Globalization;
using System.Text.Json;
using Axiotypic.Globalization;

var price = Money.BritishPound(12.345m);
var total = price + Money.BritishPound(5m);
var culture = CultureInfo.InvariantCulture;
Console.WriteLine(total.Amount.ToString(culture));                            // 17.345
Console.WriteLine(price.RoundToCurrencyPrecision().Amount.ToString(culture)); // 12.35
Console.WriteLine(price.ToString("G", culture));                              // GBP 12.345
Console.WriteLine(price.ToString("C", culture));                              // GBP £12.35
Console.WriteLine(JsonSerializer.Serialize(price));                           // {"amount":"12.345","currency":"GBP"}
```

- **Totals.** `Money.Sum` takes the currency of the total, so the sum of no values is zero in that currency. To add up a
  property, use `lines.Sum(line => line.Price, CurrencyCode.BritishPound)`. A value in another currency throws.
- **Zero.** `Money.Zero(CurrencyCode.Euro)` is zero euros, which does not equal zero pounds. To test an amount in any
  currency, use `IsZero`, `IsPositive` and `IsNegative`.
- **Minor units.** Many payment services count in cents. `Money.FromMinorUnits(1250, CurrencyCode.UsDollar)` is 12.50 US
  dollars, and `ToMinorUnits` turns it back into 1250. ISO 4217 gives the size of the unit, and the yen has no smaller
  one, so 1250 units of yen are 1250 yen. If a service uses another size, or ISO 4217 gives the currency no minor unit,
  as for gold and `XXX`, pass the number of decimals. `ToMinorUnits` requires a whole number of units that fits in a
  `long`. Trailing zeros are fine.
- **Splitting.** `Split` and `SplitByRatio` give shares in whole minor units that add up to the amount. `Split(3)` turns
  100 US dollars into 33.34, 33.33 and 33.33. `SplitByRatio([70, 30])` cuts each share to whole cents, then gives the
  cents left over to the shares that lost most, the earlier one first if two lost the same. To share a discount between
  the lines of an order, use their amounts as the ratio. Each weight must be nonnegative and at least one must be
  positive. Both methods use `ToMinorUnits`. For a currency with no minor unit or a different unit size, pass the
  number of decimals, as in `Split(3, 4)` or `SplitByRatio([70, 30], 4)`. Limit the number of shares when it comes from
  outside your application. Each share takes a slot in the result array.
- **Rounding.** An amount is a `decimal`, which holds 28 or 29 significant digits. `RoundToCurrencyPrecision` rounds it
  to the currency's minor unit and leaves it unchanged if there is none. `Round` and the constructors that take a number
  of decimals round it to that number. The default rule rounds midpoints away from zero, so 2.5 becomes 3.
- **Text.** The default format and `C` round to the minor unit, or to two decimals if the currency has none. To store or
  exchange an amount as text, use `G` with the invariant culture, which keeps every digit. `N`, `F` and custom formats
  are for display, and `Money.Parse` cannot always read them back. Use trusted formats. A large precision can produce
  a very long string.
- **Parsing.** `Money.Parse` needs a currency code before the number. It accepts thousands separators only where the
  culture writes them, so with the invariant culture it reads `EUR 1,250` as 1250 euros and refuses `EUR 12,50`. A
  grouped number cannot start with a zero, so it refuses `EUR 0,125` too. Text such as `KWD 1,234` can mean
  either 1234 or 1.234, so give a culture that writes numbers in the same way. A minus sign goes before the number.
  `USD 5-` and `USD (5)` are refused in every culture, because `EUR 5,-` is a usual way to write a whole price.
- **Separators.** `Money` uses the separators that a culture has for numbers, in every format and when it parses. A few
  cultures have others for currency. In `en-NL`, .NET writes 1250 euros as `€1,250`, but `Money` reads `EUR 1,250` as
  1.25 euros. To read such text, copy the culture's `NumberFormatInfo` and set its number separators to its currency
  ones.
- **JSON.** A string preserves the amount's digits for readers that parse JSON numbers as `double`. To write a single
  string such as `"GBP 12.345"`, apply `JsonStringMoneyConverter` from `Axiotypic.Globalization.Text.Json` to the
  property. Both converters read both forms, accept a JSON number for `amount` and refuse thousands separators. The
  limit is 256 characters for the single string or 256 bytes of JSON each for `amount` and `currency`, excluding quotes.
- **No currency.** `default(Money)` is zero with no currency code, which `IsDefault` reports. Any other amount needs a
  code. The default value round-trips as `{"amount":"0","currency":""}` or `""`. For a transaction without a currency,
  use `CurrencyCode.NoCurrency` (`XXX`).

`CurrencyInfo` gives a currency's numeric code and minor unit, from the
[ISO 4217 list](https://www.six-group.com/en/products-services/financial-information/data-standards.html) published on
2026-09-17. `CurrencyCode` also reads `ANG`, `BGN`, `SLL` and `ZWL`, which ISO has withdrawn, and
`CurrencyInfo.IsWithdrawn` identifies them. The package has no currency names or exchange rates, and does not choose a
currency for a country.

### Look up currency details

Use the Boolean overload of `TryGetCurrencyInfo` to check for details before reading them. The parameterless overload
returns the same details or `null`. In F#, pass the output by reference to select the Boolean overload.

```csharp
using System;
using Axiotypic.Globalization;

var code = CurrencyCode.UsDollar;
CurrencyInfo? details = code.TryGetCurrencyInfo();
if (code.TryGetCurrencyInfo(out var info))
{
    Console.WriteLine(info.DecimalDigits); // 2
}
```

```fsharp
open Axiotypic.Globalization

let code = CurrencyCode.UsDollar
let details = code.TryGetCurrencyInfo()
let mutable info: CurrencyInfo | null = null
if code.TryGetCurrencyInfo(&info) then
    printfn "%d" (nonNull info).DecimalDigits // 2
```

For `CurrencyCode.NoCurrency` and an uninitialized code, the Boolean overload returns `false` and sets `info` to `null`.
Use `CurrencyInfo.GetInfo(code)` if you want an `InvalidOperationException` in either case.

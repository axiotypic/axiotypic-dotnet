# Axiotypic.Globalization

Use `LanguageTag` for language tags such as `en-GB` and `zh-Hant`. Use the shorter code types
when the field requires a particular ISO code. Use `Money` for an amount in a currency. The package
targets .NET 11.

| Type | Accepted input | Stored form |
| --- | --- | --- |
| `LanguageTag` | Language tags up to 35 ASCII characters | Original case |
| `LanguageCode2` | ISO 639-1 two-letter language codes | Lowercase |
| `CountryCode` | Official and user-assigned ISO 3166-1 two-letter country codes | Uppercase |
| `CountryCode3` | Official ISO 3166-1 three-letter country codes | Uppercase |
| `CurrencyCode` | ISO 4217 three-letter currency codes, and four withdrawn ones | Uppercase |

## Parse and compare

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

Tag comparison ignores case. `ToString()` and JSON preserve the input case.
`ToStringFormatted()` and the `N` format for character and UTF-8 buffers apply conventional
casing to language, script and region subtags.

The parser checks syntax and rejects repeated variants and extension singletons, such as
`de-1901-1901` and `en-a-foo-A-bar`. It accepts private-use tags such as `x-a`.
It does not check subtags against a registry. Its 35-character limit excludes some longer
tags.

`GetCultureInfo` depends on the cultures available on the host, and .NET keeps each culture that it returns until the
process ends. Check a tag that comes from outside against the cultures you support before you call it.
`FromCultureInfo` throws an `ArgumentOutOfRangeException` if the culture's name is not a language tag. .NET gives such a
name to a culture with a sort order and no region, so `de-u-co-phonebk` becomes `de_phoneboo`.

## Look up codes

`IsoLanguageCodes` and `IsoCountryCodes` expose the code sets the parsers use.
The sets match ISO 639-1 and ISO 3166-1 as of December 2026. They exclude withdrawn codes, such as
`sh` and `AN`, and exceptionally reserved codes, such as `EU`.

For example, `CountryCode.FromString("XK")` succeeds because XK is user-assigned.
Check `IsoCountryCodes.OfficiallyAssignedAlpha2.Contains(country)` when a field requires
an official code. The package does not supply display names or choose a language for a country.

A country, language or currency code created with `default` holds no code. Formatting, serializing or converting
it throws an `InvalidOperationException`. Compare a value with `default` to test for one. A `LanguageTag` created with
`default` is empty instead. It formats and serializes as empty text, which cannot be read back.

## Money and currencies

`Money` holds a `decimal` amount and a `CurrencyCode`. Adding, subtracting or comparing amounts in different
currencies throws a `CurrencyMismatchException`. `TryCompare` returns `false` instead.

```csharp
using System;
using System.Globalization;
using System.Text.Json;
using Axiotypic.Globalization;

var price = Money.BritishPound(12.345m);
Console.WriteLine(price.RoundToCurrencyPrecision().Amount);        // 12.35
Console.WriteLine(price.ToString("G", CultureInfo.InvariantCulture)); // GBP 12.345
Console.WriteLine(price.ToString("C", CultureInfo.InvariantCulture)); // GBP £12.35
Console.WriteLine(JsonSerializer.Serialize(price));                // {"amount":"12.345","currency":"GBP"}
```

- **Rounding.** An amount is a `decimal`, which holds 28 or 29 significant digits. `RoundToCurrencyPrecision` rounds it
  to the currency's minor unit, with midpoints away from zero unless you name another mode. `Round` and the constructors
  that take a number of decimals round midpoints to the even digit, as `Math.Round` does, unless you name another mode.
- **Text.** The default format and `C` round to the minor unit, or to two decimals if the currency has none. To store or
  exchange an amount as text, use `G` with the invariant culture, which keeps every digit. `N`, `F` and custom formats
  also work.
- **Parsing.** `Money.Parse` reads a number without a code as an amount with no currency. It accepts thousands
  separators, and .NET ignores where they are, so with the invariant culture `EUR 12,50` is 1250 euros.
- **JSON.** The amount is a string, so that a reader that parses numbers as `double` cannot lose precision. To write
  `"GBP 12.345"` instead, put `JsonStringMoneyConverter` from `Axiotypic.Globalization.Text.Json` on the property. Both
  converters read both forms. They refuse thousands separators, and text far longer than any they write. The limit is
  256 characters in the string form, and 256 bytes of JSON for each value in the object form.
- **No currency.** `Money.Zero` has the code `XXX`. `default(Money)` has no code at all, which `IsDefault` reports.

`CurrencyInfo` gives a currency's numeric code and minor unit, from the
[ISO 4217 list](https://www.six-group.com/en/products-services/financial-information/data-standards.html) published on
2026-09-17. `CurrencyCode` also reads `ANG`, `BGN`, `SLL` and `ZWL`, which ISO has withdrawn, and
`CurrencyInfo.IsWithdrawn` identifies them. The package has no currency names or exchange rates, and does not choose a
currency for a country.

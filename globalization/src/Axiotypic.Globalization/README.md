# Axiotypic.Globalization

Use `LanguageTag` for language tags such as `en-GB` and `zh-Hant`. Use the shorter code types
when the field requires a particular ISO code. The package targets .NET 11.

| Type | Accepted input | Stored form |
| --- | --- | --- |
| `LanguageTag` | Language tags up to 35 ASCII characters | Original case |
| `LanguageCode2` | ISO 639-1 two-letter language codes | Lowercase |
| `CountryCode` | Official and user-assigned ISO 3166-1 two-letter country codes | Uppercase |
| `CountryCode3` | Official ISO 3166-1 three-letter country codes | Uppercase |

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
tags. Creating a `CultureInfo` also depends on the cultures available on the host.

## Look up codes

`IsoLanguageCodes` and `IsoCountryCodes` expose the code sets the parsers use.
For example, `CountryCode.FromString("XK")` succeeds because XK is user-assigned.
Check `IsoCountryCodes.OfficiallyAssignedAlpha2.Contains(country)` when a field requires
an official code. The package does not supply display names or choose a language for a country.

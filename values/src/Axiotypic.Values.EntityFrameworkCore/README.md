# Axiotypic.Values.EntityFrameworkCore

Use these EF Core value converters to store `Axiotypic.Values` types in ordinary columns. For language, country and
currency codes, use `Axiotypic.Globalization.EntityFrameworkCore`.

## Map a type

To convert every property of a type, name its converter in `ConfigureConventions`:

```csharp
using Axiotypic.Values;
using Axiotypic.Values.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
{
    configurationBuilder.Properties<Tag>().HaveConversion<TagToStringConverter>();
    configurationBuilder.Properties<EmailAddress>().HaveConversion<EmailAddressToStringConverter>();
}
```

To convert one property, pass the converter's `Default` instance in `OnModelCreating`:

```csharp
modelBuilder.Entity<Child>().Property(child => child.Age).HasConversion(AgeInMonthsToInt16Converter.Default);
```

## Stored values

| Property type | Converter | Stored value |
| --- | --- | --- |
| `AlphaCode`, `AlphaNumericCode`, `Code`, `EmailAddress`, `Identifier`, `Label`, `LikePattern`, `Tag`, `UriAsciiPath`, `UriSlug` | The type name followed by `ToStringConverter` | The text, in its original case |
| `YearDate` | `YearDateToStringConverter` | A four-digit year, a date such as `2026-12-22`, or an empty string |
| `DateMonthOnly` | `DateMonthOnlyToDateOnlyConverter` | The first day of the month |
| `AgeInMonths` | `AgeInMonthsToInt16Converter`, `AgeInMonthsToInt32Converter` | The number of months |
| `Length` | `LengthToDoubleConverter` | Millimeters |
| `Mass` | `MassToDoubleConverter` | Grams |
| `BinaryValue` | `BinaryValueToByteArrayConverter` | The bytes |
| `BinaryValue` | `BinaryValueToBase64StringConverter` | Base64 text |

The converters use the invariant culture. Invalid text throws `FormatException`. A nonfinite length or mass throws
`ArgumentOutOfRangeException`. Use the 32-bit age converter if the number of months can fall outside -32,768 to 32,767.
The 16-bit converter throws `OverflowException` outside that range.

EF Core passes nulls through without calling a converter. Use nullable properties for optional codes, identifiers,
labels and tags that reject empty text. For example, `Tag.Empty` writes an empty string that the converter cannot read.

Each converter exposes `ToStore` and `FromStore` so compiled models can call them.

## Your own types

To write a converter for your own value type, mark a partial class with
[`[EfCoreValueConverter<TValue, TStore>]`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/values/src/Axiotypic.Values.Generators/README.md#ef-core-value-converters)
and reference `Axiotypic.Values.Generators`.

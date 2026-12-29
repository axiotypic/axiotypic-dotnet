# Axiotypic.Globalization.EntityFrameworkCore

Use these EF Core value converters to store language tags and ISO codes in text columns. Map `Money` as a complex
property with a currency converter.

## Map a type

To convert every property of a type, name its converter in `ConfigureConventions`.

```csharp
using Axiotypic.Globalization;
using Axiotypic.Globalization.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
{
    configurationBuilder.Properties<CountryCode>().HaveConversion<CountryCodeToStringConverter>();
    configurationBuilder.Properties<CurrencyCode>().HaveConversion<CurrencyCodeToStringConverter>();
    configurationBuilder.Properties<LanguageTag>().HaveConversion<LanguageTagToStringConverter>();
}
```

To convert one property, pass the converter's `Default` instance to `HasConversion` in `OnModelCreating`.

| Property type | Stored text |
| --- | --- |
| `CountryCode`, `CountryCode3`, `CurrencyCode` | Uppercase, such as `GB`, `GBR` and `GBP` |
| `LanguageCode2` | Lowercase, such as `en` |
| `LanguageTag` | Conventional case, such as `en-GB`, whatever case the tag had |

Each converter is named after its type, followed by `ToStringConverter`. Reading an invalid code or tag throws
`FormatException`. The converters refuse to write uninitialized codes and `default(LanguageTag)`. The empty text of a
default tag cannot be read back. For a missing value, use a nullable property. EF Core passes nulls through without
calling a converter.

## Map money

In `OnModelCreating`, map the amount and currency to separate columns.

```csharp
modelBuilder.Entity<Price>().ComplexProperty(price => price.Amount, money =>
{
    money.Property(m => m.Amount).HasColumnName("Amount").HasPrecision(19, 4);
    money.Property(m => m.CurrencyCode).HasColumnName("Currency").HasConversion(CurrencyCodeToStringConverter.Default);
});
```

Choose the precision and scale your amounts need. Database providers differ in how they handle excess digits. If you
want the currency's rounding rule, call `RoundToCurrencyPrecision` before saving. Saving `default(Money)` throws
because it has no currency code. Use zero in a currency, such as `Money.Zero(CurrencyCode.BritishPound)`, or make
the property nullable and map it with `ComplexProperty<Money>(...)`.

A nullable property has two nullable columns, so the database can hold an amount with no currency. A query that reads
such a row throws an `ArgumentException`. In a bulk update such as `ExecuteUpdate`, set both columns. A check constraint
can require that both are null or neither is.

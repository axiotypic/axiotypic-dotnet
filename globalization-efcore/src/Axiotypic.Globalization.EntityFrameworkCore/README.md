# Axiotypic.Globalization.EntityFrameworkCore

Use these EF Core value converters to store language tags and ISO codes in text columns, and to map `Money` to an
amount and a currency.

## Map a type

To convert every property of a type, name its converter in `ConfigureConventions`:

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

Each converter is named after its type, followed by `ToStringConverter`. Reading text that is not a valid code throws a
`FormatException`. EF Core passes database nulls through without calling a converter.

## Map money

Map `Money` as a complex property, which stores the amount and the currency in two columns:

```csharp
modelBuilder.Entity<Price>().ComplexProperty(price => price.Amount, money =>
{
    money.Property(m => m.Amount).HasColumnName("Amount").HasPrecision(19, 4);
    money.Property(m => m.CurrencyCode).HasColumnName("Currency").HasConversion(CurrencyCodeToStringConverter.Default);
});
```

Set the precision that your currencies need. The database rounds an amount with more digits than its column holds, so
call `RoundToCurrencyPrecision` first if the rounding matters. `default(Money)` has no currency code, so saving it
throws, and so does a query that compares a currency code with `default`. Use zero in a currency, such as
`Money.Zero(CurrencyCode.BritishPound)`, or make the property nullable and map it with `ComplexProperty<Money>(...)`.

A nullable property has two nullable columns, so the database can hold an amount with no currency. A query that reads
such a row throws an `ArgumentException`. In a bulk update such as `ExecuteUpdate`, set both columns. A check constraint
can require that both are null or neither is.

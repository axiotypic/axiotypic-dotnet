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

Each converter exposes `ToStore` and `FromStore` so compiled models can call them.

## Missing and empty values

EF Core passes nulls through without calling a converter. Use a nullable property for an optional value, such as `Tag?`
in C# or `Nullable<Tag>` in F#:

```csharp
public class Card
{
    public int Id { get; set; }
    public Label Title { get; set; }  // Required. Saving a card without a title throws.
    public Tag? Category { get; set; } // Optional. A missing category is NULL in the database.
}
```

```fsharp
type Card() =
    member val Id = 0 with get, set
    member val Title = Label.Empty with get, set // Required. Saving a card without a title throws.
    member val Category = Nullable<Tag>() with get, set // Optional. A missing category is NULL in the database.
```

| Type | Default value | Stored as |
| --- | --- | --- |
| `AlphaCode`, `AlphaNumericCode`, `Identifier`, `Label`, `Tag` | Uninitialized | Nothing. The converter throws `InvalidOperationException`. |
| `Code`, `EmailAddress`, `LikePattern`, `UriAsciiPath`, `UriSlug`, `YearDate` | `Empty` | An empty string |
| `DateMonthOnly` | January of year 1 | `0001-01-01` |
| `AgeInMonths`, `Length`, `Mass` | Zero | `0` |
| `BinaryValue` | No bytes | No bytes, or an empty string as Base64 |

`SaveChanges` reports the exception as the inner exception of a `DbUpdateException`. A required `EmailAddress` or `Code`
can still be empty, so check `IsEmpty` before you save.

### Find empty text that is already stored

Up to version 0.27.0, the converters stored an uninitialized value as an empty string and then could not read the row.
A migration that adds a required column to a table with rows also fills it with empty strings, unless you give it
another default.

Look for these rows before you change a mapping. Use SQL, because a LINQ query that compares with `Tag.Empty` throws:

```sql
SELECT COUNT(*) FROM Card WHERE Category = '';
```

If the value is optional:

1. Make the property nullable, and add a migration that lets the column hold nulls.
2. In the same migration, after that change, replace the empty strings:

   ```csharp
   migrationBuilder.Sql("UPDATE Card SET Category = NULL WHERE Category = ''");
   ```

If the value is required, give each of these rows a valid value. Leave the empty strings of `Code`, `EmailAddress`,
`LikePattern`, `UriAsciiPath`, `UriSlug` and `YearDate`, because there they are valid.

## Your own types

To write a converter for your own value type, mark a partial class with
[`[EfCoreValueConverter<TValue, TStore>]`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/values/src/Axiotypic.Values.Generators/README.md#ef-core-value-converters)
and reference `Axiotypic.Values.Generators`.

### Dates with times

EF Core saves a tracked property only if its new value differs from the old one. `DateTime` equality ignores the `Kind`,
`DateTimeOffset` equality ignores the offset, and a generated wrapper compares in the same way. If you change only the
`Kind` or the offset, `SaveChanges` therefore does nothing. To save these changes, add a comparer:

```csharp
// ToBinary includes the Kind, and tells apart the two local times that share a clock reading when summer time ends.
public sealed class RecordedAtComparer() : ValueComparer<RecordedAt>(
    (left, right) => ((DateTime)left).ToBinary() == ((DateTime)right).ToBinary(),
    value => value.GetHashCode());

public sealed class SentAtComparer() : ValueComparer<SentAt>(
    (left, right) => ((DateTimeOffset)left).EqualsExact(right),
    value => value.GetHashCode());
```

```csharp
configurationBuilder.Properties<RecordedAt>().HaveConversion<RecordedAtToStringConverter, RecordedAtComparer>();
configurationBuilder.Properties<SentAt>().HaveConversion<SentAtToStringConverter, SentAtComparer>();
```

The comparer affects only EF Core. The wrappers still compare as before elsewhere.

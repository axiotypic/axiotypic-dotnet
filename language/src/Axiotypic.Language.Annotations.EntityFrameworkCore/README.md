# Axiotypic.Language.Annotations.EntityFrameworkCore

Use these EF Core value converters to store annotation values in text columns. If your application
only parses annotations, it can use `Axiotypic.Language.Annotations` on its own.

## Map a property

In `OnModelCreating`, choose the converter for the property's type. For a sentence, an attribute collection or a word
feature collection, also pass the converter's `Comparer` as the second argument to `HasConversion`.

```csharp
using Axiotypic.Language.Annotations.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

// Inside OnModelCreating(ModelBuilder modelBuilder)
var annotation = modelBuilder.Entity<Annotation>();
annotation.Property(a => a.Index).HasConversion(TokenIndexToStringConverter.Default);
annotation.Property(a => a.Sentence).HasConversion(
    SentenceToJsonStringConverter.Default,
    SentenceToJsonStringConverter.Comparer);
annotation.Property(a => a.Attributes).HasConversion(
    ReadOnlyAttributeValueCollectionToStringConverter.Default,
    ReadOnlyAttributeValueCollectionToStringConverter.Comparer);
annotation.Property(a => a.Features).HasConversion(
    ReadOnlyWordFeatureValueCollectionToStringConverter.Default,
    ReadOnlyWordFeatureValueCollectionToStringConverter.Comparer);
```

The [value comparers](https://learn.microsoft.com/en-us/ef/core/modeling/value-comparers) copy standalone collections
and sentence comments. A sentence snapshot shares its immutable tokens and words. If any token or word has a derived
type, the comparer copies the records because they can have mutable properties. To edit a loaded annotation, assign a
new collection or a copy of the sentence to the property. The six value types below need only their converter.

## Stored values

| Property type | Text in the database |
| --- | --- |
| `TokenIndex` | A word ID (`1`), multiword token range (`3-5`) or empty node ID (`4.1`) |
| `TokenText` | The original text, including whitespace |
| `PosTag`, `TreebankPosTag`, `UniversalPosTag` | The tag with its original case |
| `UniversalRelationTag` | The relation and any subtype, such as `nmod:gen` |
| `ReadOnlyAttributeValueCollection`, `ReadOnlyWordFeatureValueCollection` | Fields separated by `\|`, or an empty string for an empty collection |
| `Sentence` | A JSON object with the sentence, its tokens, words and comments |

For each type except `Sentence`, use the type name followed by `ToStringConverter`.

Use columns that can store Unicode for `TokenText`, `PosTag`, `Sentence` and attribute collections. A column with a
limited character set can lose text. Check the encoding of existing columns before storing tags in a new script.

The database compares a stored `TokenIndex` as text, so `10` can sort before `2`. For numeric order, sort after
loading or store the number in its own column.

The text converters throw `FormatException` when they cannot parse a stored value.

The sentence converter throws `JsonException` for the JSON literal `null` or malformed JSON. Valid JSON can still
fail a model check. For example, a null token raises `ArgumentException`. The converter uses
[relaxed JSON escaping](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/character-encoding#serialize-all-characters),
so the stored string can contain `&` and `<`. Never insert it directly into HTML or a script.

## Missing values

Each tag, `TokenText` and `TokenIndex` is a struct, so a property that nobody set holds `default`. That is not a valid
value. Its converter throws `InvalidOperationException` rather than store text that it could not read back, and
`SaveChanges` reports this as the inner exception of a `DbUpdateException`.

Make a property nullable if its value can be missing. EF Core stores null without calling the converter.

```csharp
public class Annotation
{
    public int Id { get; set; }
    public TokenText Text { get; set; } // Required. Saving an annotation without text throws.
    public UniversalRelationTag? Relation { get; set; } // Optional. A missing relation is NULL in the database.
}
```

```fsharp
type Annotation() =
    member val Id = 0 with get, set
    member val Text = TokenText() with get, set // Required. Saving an annotation without text throws.
    member val Relation = Nullable<UniversalRelationTag>() with get, set // Optional. A missing relation is NULL in the database.
```

### Find stored values that cannot be read

Up to version 0.27.0, the converters stored a default as an empty string, or as `0` for a `TokenIndex`. They could not
read the row again. Look for these rows with SQL, because a LINQ query that compares with `default` throws:

```sql
SELECT COUNT(*) FROM Annotation WHERE Relation = '';
SELECT COUNT(*) FROM Annotation WHERE "Index" = '0';
```

If the value is optional, make the property nullable and add a migration that lets the column hold nulls. In the same
migration, after that change, replace the text that cannot be read:

```csharp
migrationBuilder.Sql("UPDATE Annotation SET Relation = NULL WHERE Relation = ''");
```

If the value is required, give each of these rows a valid value. Do not change the empty strings of attribute and word
feature collections, because there they are valid.

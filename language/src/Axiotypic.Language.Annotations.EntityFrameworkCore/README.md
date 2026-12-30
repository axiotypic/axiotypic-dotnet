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

The text converters throw `FormatException` when they cannot parse a stored value. A tag, `TokenText` or `TokenIndex`
set to `default` can be saved but cannot be read back. Set these properties or make them nullable. EF Core passes
database nulls through without calling a converter.

The sentence converter throws `JsonException` for the JSON literal `null` or malformed JSON. Valid JSON can still
fail a model check. For example, a null token raises `ArgumentException`. The converter uses
[relaxed JSON escaping](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/character-encoding#serialize-all-characters),
so the stored string can contain `&` and `<`. Never insert it directly into HTML or a script.

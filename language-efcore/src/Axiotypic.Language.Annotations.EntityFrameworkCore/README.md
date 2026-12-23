# Axiotypic.Language.Annotations.EntityFrameworkCore

Use these EF Core value converters to store annotation values in text columns. If your application
only parses annotations, it can use `Axiotypic.Language.Annotations` on its own.

## Map a property

In `OnModelCreating`, choose the converter for the property's type. For a sentence, an attribute
collection or a word feature collection, also pass the converter's `Comparer` as the second
argument to `HasConversion`.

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

The feature and attribute collections, and the comments of a sentence, expose `ICollection<T>` for
deserialization. If code edits one of them in place after loading, EF Core's default snapshot can share
the same object and miss the edit. Each comparer copies the original values, including nested word
features and attributes, so `SaveChanges()` can detect the change. The tokens and words of a sentence
refuse edits, so assign a changed copy of the sentence to the property instead. The other six properties
are value types and only need their converter.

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

`TokenText`, `PosTag`, `Sentence` and the attribute collections can contain any script, so their columns
must be Unicode, which is the EF Core default. If you set `IsUnicode(false)`, SQL Server stores `?` for
characters outside the column's code page. A `PosTag` column that was created as non-Unicode needs a
migration.

A database sorts and compares a stored `TokenIndex` as text, so `10` comes before `2`. To sort or
compare positions, do it after loading, or store the number in a column of its own.

These converters throw a `FormatException` for stored text that is not valid for its type. The
`default` value of a tag, `TokenText` or `TokenIndex` is not valid, although it can be saved. Set
these properties, or make them nullable.

EF Core passes database nulls through without calling a converter. The sentence converter rejects
the JSON literal `null` and malformed JSON with a `JsonException`. It uses relaxed JSON escaping
to preserve characters such as `&` and `<`. Encode the text before displaying it in HTML.

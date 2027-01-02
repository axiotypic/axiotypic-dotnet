# Axiotypic.Language.Annotations

Use this .NET 11 library to read and write annotated sentences. A `Document` groups sentences under an optional language
tag. A `Token` holds the text as written and its syntactic words. For example, the token "can't" can contain the words
"ca" and "n't". Each `Word` can carry a lemma, part of speech, grammatical features and a dependency relation. Use
`IAnnotator` to supply an annotation service.

## Read one CoNLL-U sentence and write JSON

```csharp
using System;
using System.Text.Json;
using Axiotypic.Globalization;
using Axiotypic.Language.Annotations;

var sentence = Sentence.FromConllu(
    "# text = Birds fly.\n" +
    "1\tBirds\tbird\tNOUN\tNNS\tNumber=Plur\t2\tnsubj\t_\t_\n" +
    "2\tfly\tfly\tVERB\tVBP\tTense=Pres\t0\troot\t_\tSpaceAfter=No\n" +
    "3\t.\t.\tPUNCT\t.\t_\t2\tpunct\t_\t_");

Console.WriteLine(sentence.Words[0].Lemma); // bird
Console.WriteLine(sentence.Words[0].HeadIndex); // 2

var document = new Document { Language = LanguageTag.EnglishUk, Sentences = [sentence] };
var json = JsonSerializer.Serialize(document);
var copy = JsonSerializer.Deserialize<Document>(json);
Console.WriteLine(copy!.Sentences[0].Text); // Birds fly.
```

`Sentence.Tokens` retains multiword groups. `Sentence.Words` lists the words in order. A word's `HeadIndex` points to
its parent by the one-based word index. Zero marks the root. Use `sentence.ToString()` to format a sentence as CoNLL-U.

In JSON, a token can have no words. The reader ignores the token's `id`. The writer derives it from the word indexes
and uses `1` for a token without words. CoNLL-U requires at least one word per token.

The JSON converters throw `InvalidOperationException` for a tag, `TokenText` or `TokenIndex` that is `default`, because
they could not read it back. For a missing value, use a nullable property, such as `Word.Relation`.

## Which collections can change

`Sentence.Tokens`, `Token.Words` and the values of a feature or attribute are snapshots. To change the tokens, make a
copy, such as `sentence with { Tokens = [.. sentence.Tokens, token] }`. The copy gets its own list of words.

A document keeps the sentence collection you supply. A sentence keeps its comments. These collections and the feature
and attribute collections on words and tokens reject edits through `ICollection<T>`. To add a comment, use
`sentence with { Comments = [.. sentence.Comments, "# note"] }`. JSON and CoNLL-U writers reject null items.

## How token and word attributes combine

A single-word token and its word share one CoNLL-U row. The reader gives them the same `MISC` collection. If you
supply separate collections, the writer lists token attributes first, then word attributes with other names.
A multiword token keeps its own row and attributes separate from its words.

## What CoNLL-U preserves

Pass one sentence at a time to `Sentence.FromConllu`. The reader supports basic
[Universal Dependencies](https://universaldependencies.org/format.html) and multiword tokens. It skips enhanced
dependencies (`DEPS`) and empty nodes. Between words of a multiword token, an empty node must follow its word.
For example, `1-2`, `1`, `1.1`, `2` yields one token with two words. On a range row the reader keeps only `ID`, `FORM`
and `MISC`. Use JSON to keep the `DocumentId` and `Index` of a sentence.

- The reader takes the first `# sent_id`, `# text` and valid `# lang` as `Id`, `Text` and `Language`. It trims white
  space around the values. The writer skips duplicate properties and writes other comments after `# text`, including
  `# lang` lines it cannot parse.
- Without `# text`, the reader joins token texts with spaces, except after `SpaceAfter=No`. The writer replaces each
  CR, LF or CRLF in `Text` with one space. Without an `Id`, it uses `Index` as the `sent_id`.
- A word needs a `UPOS` tag. The reader treats `_` in `LEMMA` or `XPOS` as a missing value, even for a literal
  underscore. It accepts missing heads and relations. It does not check that the heads form a tree.
- Forms and lemmas use `TokenText` (1 to 1,024 UTF-16 code units). Language-specific tags use `PosTag` (1 to 64 units
  in any script, such as `名詞-普通名詞-一般`). The library accepts spaces in `XPOS`, although CoNLL-U disallows them.
- Dependency tags allow one lowercase ASCII subtype after a base relation, such as `nmod:gen`. The whole tag can
  contain up to 32 characters. Each treebank defines its subtypes.
- In `FEATS`, each name, layer and value accepts 1 to 32 ASCII letters or digits. The reader trims values and skips
  empty ones. The writer preserves their order. For Universal Dependencies, follow its capitalization rules and sort
  features and their values alphabetically.
- An empty `FEATS`, `DEPS` or `MISC` field becomes `_`. The reader skips empty items between vertical bars.
  A feature name and layer pair or a case-sensitive `MISC` name can occur only once per field.
- A `MISC` name cannot be empty, start with white space or contain `=`, `|`, tabs or line breaks. A flag such as
  `Compound` has no values. The flag `_` is reserved for an empty field. Commas separate values, even in JSON.
  The reader keeps trailing spaces and empty values, so `Gloss=` has one value and `Gloss=,` has two.

For `WordFeature` and `AttributeValue`, `MaxSerializedCharLength` is a starting buffer size. Long attributes and
features with several values can need more space. Retry `TryFormat` with a larger buffer or call `ToString()`.

## Invalid input

Limit the size of untrusted input before parsing. The library has no fixed limit on sentence length, attribute
length or the number of items in a collection.

The reader accepts empty input and blank lines before the first row. After a row, a blank line ends the sentence.
The reader throws `FormatException` for a second sentence, a malformed row or words numbered out of order. Word numbers
must start at 1. In a ten-column row, a leading tab means the ID is missing, even if the form starts with `#`.

Errors identify the line and, where possible, the column. They can include field values of up to 128 UTF-16 code
units. The reader omits values with control or format characters, line or paragraph separators, or invalid UTF-16.
Treat messages as input data when logging, especially if the text is private.

The writer throws `FormatException` for empty fields, tabs or line breaks in fields, negative heads, tokens without
words, gaps in word numbering or a single-word token whose text differs from its word form. It also rejects
`default(LanguageTag)`, which would leave the `# lang` comment empty. Use `null` for an unknown language.

Stored text must have complete surrogate pairs. A pair represents one character, such as an emoji, in two UTF-16 code
units.

`TokenIndex` adapts code from [CoNLL-U](https://github.com/ArthurDevNL/CoNLL-U).
The package includes its MIT license in `THIRD-PARTY-NOTICES.txt`.

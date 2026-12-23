# Axiotypic.Language.Annotations

Use this .NET 11 library to read and write annotated sentences. A `Document` groups
sentences with an optional language tag. Each `Token` holds the text as written and
one or more syntactic words. For example, the single token "can't" can contain the
words "ca" and "n't". Each `Word` can carry a lemma, part of speech, grammatical
features and a dependency relation.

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

`Sentence.Tokens` retains multiword groups. `Sentence.Words` lists the words in order.
A word's `HeadIndex` points to its parent by the one-based word index. Zero marks the root.
Use `sentence.ToString()` to format a sentence as CoNLL-U.

`Tokens` and `Words` refuse edits, even through `ICollection<T>`. To change them, make a copy, such as
`sentence with { Tokens = [.. sentence.Tokens, token] }`.

## How token and word attributes combine

A single-word token and its word share one CoNLL-U row. The reader exposes the row's
`MISC` field on both objects. When writing, token attributes come first and win any
name conflicts. The writer then appends the remaining word attributes. A multiword
token keeps its own row and attributes separate from its words.

## Scope

- Pass one sentence at a time to `Sentence.FromConllu`. It throws a `FormatException`
  for a second sentence, for a row that is not valid, or for words that are not numbered in order
  from 1. The message gives the line, the column and the value.
- The `# sent_id`, `# lang` and `# text` comments become `Id`, `Language` and `Text`.
  `Comments` keeps the other comments, which are written after `# text`.
- Without a `# text` comment, the reader joins the token texts with spaces, except after
  `SpaceAfter=No`. Without an `Id`, the writer uses `Index` as the `sent_id`.
- CoNLL-U text does not hold the `DocumentId` or the `Index` of a sentence. JSON holds both.
- The reader supports basic Universal Dependencies and multiword tokens. It skips
  enhanced dependencies (the `DEPS` column), empty-node rows, and features on the row
  of a multiword token, such as `Typo=Yes`.
- The reader does not check that each `HEAD` is a word in the sentence, or that the heads form a tree.
- `_` in `LEMMA` or `XPOS` is read as no value, even if the lemma is an underscore. `UPOS` must have
  a value.
- An empty `FEATS`, `DEPS` or `MISC` column is read as `_`, although CoNLL-U does not allow an empty column.
- The writer keeps features in the order you give. Universal Dependencies requires alphabetical order.
- Writing throws a `FormatException` for content that CoNLL-U cannot represent, such as an
  empty field, a tab or line break in a field, a negative head, a token without
  consecutive words, a token of one word whose text differs from the form of the word, or
  words that are not numbered in order from 1. A line break in `Text` is written as a space.
  White space around `Id` and `Text` is not kept.
- Dependency tags support one lowercase ASCII subtype after a universal base relation,
  such as `nmod:gen`. The reader checks the syntax and the 32-character limit.
  The treebank defines the meaning of each subtype.
- A name in the `MISC` column can be any text without `=`, `|`, tabs or line breaks that does
  not start with white space.
  An item without `=`, such as `Compound`, is a flag: it has a name and no values. The reader
  rejects a sentence with an empty or repeated name, although Universal Dependencies allows both.
- Token forms and lemmas use `TokenText`, which accepts 1 to 1,024 UTF-16 code units.
  Language-specific tags (the `XPOS` column) use `PosTag`, which accepts 1 to 64 UTF-16 code
  units in any script, such as `名詞-普通名詞-一般`.
- No text can contain half of a surrogate pair, which is what remains when a string is cut in the middle
  of a character such as an emoji. JSON and UTF-8 files cannot hold it. To replace each half with U+FFFD first,
  use `Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text))`.
- `IAnnotator` is the interface for supplying an annotation service. The package
  does not include a trained language model.

`TokenIndex` adapts code from [CoNLL-U](https://github.com/ArthurDevNL/CoNLL-U).
The package includes its MIT license in `THIRD-PARTY-NOTICES.txt`.

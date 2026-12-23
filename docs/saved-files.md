# Rules for saved files

Four libraries will save a model to a file: design schemas in Modeling, fits in Regression, draws in Bayesian and
pipelines in Learning. This page gives them one set of rules. A saved file outlives the program that wrote it, so
each rule takes the simple choice that a later version can extend.

Four tasks write the code:

- [S4](https://github.com/axiotypic/axiotypic-dotnet/issues/61) for schemas;
- [S5](https://github.com/axiotypic/axiotypic-dotnet/issues/62) for fits;
- [N4](https://github.com/axiotypic/axiotypic-dotnet/issues/73) for draws;
- [L2](https://github.com/axiotypic/axiotypic-dotnet/issues/84) for pipelines.

Some words used below:

- A **manifest** is the readable JSON part of a file. It says what the file holds.
- An **array** is a block of numbers stored in binary form after the manifest.
- A **design schema** records how training data became the columns of a model: names, category keys, centers and
  scales. New rows need the same treatment.
- A **comparer** is the rule that says whether two category keys are equal, for example whether `North` equals `north`.

The rules start from the [Measurements catalog format](../measurements/src/Axiotypic.Measurements/README.md). They
keep its strict reader, its limits and its closed list of types. They add arrays, a format name and a rule for comparers.

## The file

A file has five parts, in this order, with nothing before, between or after them.

| Part | Size in bytes | Content |
| --- | --- | --- |
| Mark | 8 | The ASCII text `AXIOTYP1`. The last character is the version of this layout. |
| Manifest length | 8 | A signed 64-bit integer, little-endian |
| Manifest | As stated | One JSON object in UTF-8, with no byte order mark |
| Arrays | From the manifest | The values of each array, in the order that the manifest lists them |
| Checksum | 32 | The SHA-256 hash of every earlier byte |

**One reader and one writer.** They belong in `Axiotypic.Numerics`, which all four libraries use, and stay internal.
Four copies of the code that handles untrusted lengths would drift apart.

**Checksum.** It finds accidental damage, such as one changed bit in a coefficient. It does not show who wrote the
file. Anyone who changes a file can compute a new checksum.

### Why not ZIP

| Option | For | Against |
| --- | --- | --- |
| **This layout** (recommended) | The manifest gives the exact file length, so the reader can check it before it allocates an array. It can read a stream that cannot seek. | No existing tool opens it. We must document and maintain it. |
| ZIP with `manifest.json` and one entry per array | Common tools open it. .NET 11 [checks each entry's checksum](https://learn.microsoft.com/dotnet/core/compatibility/core-libraries/11/ziparchive-entry-crc32-validation). | In a trial, `ZipArchive` accepted two entries with one name, and extra bytes at the end. It [loads the list of entries before a program can count them](https://learn.microsoft.com/dotnet/standard/io/zip-tar-best-practices#memory-and-performance-considerations), and holds the whole file in memory if the stream cannot seek. We would write the extra checks. |
| One JSON file with arrays as Base64 text | Simplest to write | Arrays grow by a third. The manifest is no longer readable. |

All three need only the .NET libraries. ZIP is a sound second choice. The recommended layout has fewer cases to check.
A short Python script read a file in this layout. [Safetensors](https://huggingface.co/docs/safetensors/index), a
format for machine learning models, uses a similar one.

There is no compression. Random draws hardly compress: Deflate left 96% of the size of a million normal draws.
Compressed data can also expand to far more than its stored size. A caller can compress the whole file.

## The manifest

The top level has exactly three fields:

- `trainingData`: what the file keeps from the training rows. See [Training data](#training-data).
- `content`: the saved object, with its own `format` and `version`. A schema saved alone has the same content as one
  embedded in a fit.
- `arrays`: a list with the `name`, `type` and `shape` of each array. It is empty if there are none.

The names of the formats are `axiotypic.design-schema`, `axiotypic.regression-fit`, `axiotypic.posterior` and
`axiotypic.pipeline`.

This is a logistic regression with one numeric input, one category and an intercept. The long numbers come from a
real fit of 16 made-up rows.

```json
{
  "trainingData": "none",
  "content": {
    "format": "axiotypic.regression-fit",
    "version": 1,
    "family": "binomial",
    "link": "logit",
    "status": "success",
    "observations": 16,
    "iterations": 7,
    "deviance": 13.644028362727635,
    "logLikelihood": -6.822014181363818,
    "coefficients": { "array": "coefficients" },
    "covariance": { "array": "covariance" },
    "covarianceFactor": { "array": "covarianceFactor" },
    "schema": {
      "format": "axiotypic.design-schema",
      "version": 1,
      "intercept": true,
      "inputs": [
        { "name": "age", "kind": "continuous", "type": "float64", "center": 10.25, "divisor": 1 },
        {
          "name": "site", "kind": "categorical", "type": "string", "comparer": "ordinalIgnoreCase",
          "keys": ["North", "South", "East"], "coding": "treatment", "reference": 1
        }
      ],
      "terms": [[0], [1]],
      "columns": ["Intercept", "age", "site[North]", "site[East]"]
    }
  },
  "arrays": [
    { "name": "coefficients", "type": "float64", "shape": [4] },
    { "name": "covariance", "type": "float64", "shape": [4, 4] },
    { "name": "covarianceFactor", "type": "float64", "shape": [4, 4] }
  ]
}
```

The example shows the shared rules. S4 and S5 settle the fields inside `schema` and `content`.

**Strict reading.** The reader rejects an unknown, repeated, missing or null field, a comment, and text that is not
valid Unicode. The writer leaves out an optional field that has no value. It rejects unpaired surrogates, which are
halves of a Unicode character, before it writes anything.

**Text for choices.** A choice such as a link or a coding is written as a fixed word, never as the number of a .NET
enumeration. An array of choices uses `uint8` codes, and the manifest lists the word for each code.

**Shared parts are saved once.** If two parts of a model use the same groups or schema, the file holds it once and
both refer to its position in a list. The libraries compare these objects by identity, so two equal copies would
not work together after a reload.

**Saved state.** The file holds the values that the calculation reads, which can differ from the public
properties. A Gaussian fit, for example, predicts from scaled weights, not from its rounded `Coefficients`. Without
this rule predictions could not be equal bit for bit.

## Arrays

- **Element types:** `float64`, `int32`, `int64` and `uint8`. True and false are `uint8` values 1 and 0. No model
  needs another type today.
- **Byte order:** little-endian, the order of the x64 and Arm64 machines that .NET runs on. A big-endian machine
  swaps the bytes.
- **Order of values:** row-major, so the last index changes fastest. Draws have the shape `[chain, draw, element]`.
- **Shape:** one to eight dimensions, each at least 1. A single number goes in the manifest.
- **Names:** 1 to 200 ASCII letters, digits, `.`, `-` and `_`, unique in the file. A name is only a label and never
  a file path. Names that users choose, such as `β`, stay in the manifest.
- **References:** `content` refers to an array as `{ "array": "name" }`. Each array is used exactly once.
- **Large integers:** an integer with no fixed size is stored as bytes in a `uint8` array, two's complement and
  little-endian. An `int64` array gives where each one starts. Ridge models need this.

## NaN and infinity

JSON has no number for NaN (not a number) or infinity.

| Option | Result |
| --- | --- |
| **The strings `"NaN"`, `"Infinity"` and `"-Infinity"`** (recommended) | Readable, and the names that [System.Text.Json](https://learn.microsoft.com/dotnet/api/system.text.json.serialization.jsonnumberhandling) uses |
| `null` | One value for three meanings |
| Not allowed in the manifest | Every single value that can be NaN needs its own array |

- An array holds the exact 64 bits of each value, including NaN, infinity and negative zero.
- In the manifest, a finite number is a JSON number in the shortest form that gives the same value back. A trial wrote
  and read 999,513 finite values and changed none.
- Each format says which fields and arrays may hold a value that is not finite. The reader rejects one anywhere else.
- The reader also rejects a JSON number that is too large. .NET reads `1e999` as infinity without an error.

## Versions

There are two kinds of version. The mark holds the version of the layout. Each `format` has its own `version`, a whole
number that starts at 1. An embedded schema keeps its own, so it can change without changing the formats around it.

- **Any change gets a new version**, even a new optional field or type name. A strict reader would reject it anyway,
  and the version gives a clearer error.
- **A reader rejects an unknown format or version.** It checks these before the other fields, so a file from a newer
  library gives that error and not "unknown field".
- **A writer writes only the newest version.** An older library therefore cannot read a file from a newer one if the
  format has changed.
- **A newer library must read every version that a stable release has written.** Previews carry no promise.

| Option for older versions | Result |
| --- | --- |
| **Read all of them** (recommended) | Each version needs one more reader, and a saved test file that stays in the repository |
| Read the last two | Less code, but a file can stop loading after an upgrade |
| Read only the newest | Every upgrade means fitting every model again |

Dropping a version is a [breaking change](versioning.md#version-numbers). It needs a major release and a way to convert.

## Category keys and comparers

A category is saved with its type, its comparer and its keys in order. Text keys are saved exactly as given. Integer
keys are JSON numbers with no fraction or exponent, and `bool` keys are `true` or `false`. Some tools outside
.NET round integers above 2^53, but the .NET reader does not.

**Key types.** `string`, `bool`, and the signed and unsigned integers from 8 to 64 bits, with the names that
[Numerics](../numerics/src/Axiotypic.Numerics/SeriesDataTypeLabel.cs) uses, such as `int32`. A type that allows
missing values has its own name, such as `na_int32`. The match is exact, including case. Saving fails for any other
type, such as a date, a fraction or an application's own type. A later version can add one.

A numeric input uses the same names, plus `float16`, `float32`, `float64`, `decimal` and the `na_` forms of the floats.

**Comparers.** The file names one of three:

| Name | Meaning | Allowed for |
| --- | --- | --- |
| `ordinal` | Text is equal if every UTF-16 code unit is equal. This is the .NET default for text. | `string`, `na_string` |
| `ordinalIgnoreCase` | The same, after .NET's culture-free mapping to upper case | `string` only. .NET has no such comparer for the type that allows missing text. |
| `default` | Numbers and true or false are equal if their values are equal | All other key types |

| Option | Result |
| --- | --- |
| Ordinal only | Safest, but models that ignore case cannot be saved |
| **Ordinal, with or without case** (recommended) | .NET [recognizes both](https://learn.microsoft.com/dotnet/api/system.stringcomparer.iswellknownordinalcomparer), and neither depends on the user's culture |
| Culture comparers too | Results depend on the culture and on the [version of its data](https://learn.microsoft.com/dotnet/core/extensions/globalization-icu), so a key could match on one machine and not on another |

- **An unsupported comparer fails when the caller saves**, before the first byte. This covers culture comparers and an
  application's own comparers. The error names the input and the comparer.
- **Sorted sets need care.** A `SortedSet<string>` with no stated comparer uses the current culture, so it cannot be
  saved. One that uses an ordinal comparer can.
- The reader checks that the keys are distinct under the saved comparer. `ordinalIgnoreCase` uses the runtime's own
  table of letters. If a later .NET changes that table, two keys could become equal. The load then fails and does not
  merge them.
- Integer keys from a file go into a lookup with a random seed, as the Numerics JSON readers do now. Otherwise a
  file could list many keys that share one hash and make the load very slow.

## Limits

Limits have defaults, and a caller can change each one. The writer applies the same limits, so a file saved
with the defaults also loads with them.

| Limit | Default | Based on |
| --- | --- | --- |
| Whole file | 1 GiB | 4 chains of 1,000 draws for about 33,500 values, at 8 bytes each |
| Manifest | 16 MiB | About 430,000 keys of 36 characters, the length of a UUID. The parser needs more memory than the text: a trial with the worst case took 192 MiB. |
| Nesting in the manifest | 16 levels | The deepest planned file is a pipeline that embeds a varying block, at 11 levels |
| Arrays in a file | 4,096 | About 1,000 model variables with four arrays each |
| Columns in a design | 100,000 | The covariance of that many coefficients would need 80 GB |

An array also cannot have more elements than a .NET array allows, which is 2,147,483,591.

**Check before allocating.** The reader works in this order:

1. Check the mark and the manifest length.
2. Read and check the manifest, including every type, shape and reference. Multiply shapes without overflow.
3. Compare the exact length that the manifest implies with the limit, and with the stream if it knows its length.
4. Read the arrays. If the stream does not know its length, enlarge each array only as bytes arrive.
5. Check the checksum, then each format's own rules. Only then return an object.

**Values can also cost memory.** Two categories of 20,000 keys fit in a small file, but their interaction has about 400
million columns. Compute such a size and check it before building anything. Check the range of every number that sets
a size, a shift or a number of steps, such as an exponent.

**Dimensions must agree.** Each format lists the sizes that must match, such as coefficients and columns.

## Errors

- **Saving** something unsupported throws `NotSupportedException`.
- **Loading** a bad file throws `FormatException`. Both messages start with a fixed word, as in the catalog format.
  The words include `UnknownFormat`, `UnknownVersion`, `UnknownField`, `UnknownType`, `UnknownStep`,
  `UnsupportedComparer`, `LimitExceeded`, `DimensionMismatch`, `Truncated`, `TrailingData` and `Damaged`.
- **Using** an operation that needs the training data after a reload throws `InvalidOperationException`. Its message
  starts with `TrainingDataRequired`.

`FormatException` lets us add a more specific exception type later without breaking callers. `InvalidDataException`
does not, because it is sealed. Messages give the place in the manifest, not the keys or values.

## Training data

A file holds no training data unless the model needs it. The `trainingData` field always says which case applies.

| Value | The file holds |
| --- | --- |
| `none` | Fitted results only, such as coefficients, centers, keys and draws |
| `derived` | Also values computed from the rows that are not themselves results. Examples are cross products of the columns, or one value for each row. |
| `rows` | Also training inputs or responses |

The documentation of each format says what it keeps and why. A caller can read the value before saving, and a loaded
object reports it.

`none` does not mean anonymous. Category keys can be names or student numbers, and a group effect describes one group.
Say so wherever a library documents saving. With few rows, `derived` values can reveal the rows themselves.

## Types and code

- **No type is created from a name in a file.** Each reader compares the name with a fixed list in the code, and each
  entry calls code that was compiled with the library.
- **Only registered types load.** In version 1 the list is part of the library, and applications cannot add to it.
  Saving an application's own step or model fails.
- **No functions are saved.** A caller who used one, such as an F# prediction function, supplies it again.
- Use `JsonDocument` and `Utf8JsonWriter`, not reflection-based serialization. This is what lets a trimmed or
  [Native AOT](https://learn.microsoft.com/dotnet/core/deploying/native-aot/) program read a file. A trial program
  that wrote and read this layout gave the same results with and without Native AOT on Linux x64, and no warnings.

## Who owns the schema

Modeling owns `axiotypic.design-schema`. It gives the other libraries a function to write a schema as a JSON value,
one to read it back, and one to check it before saving starts. This is how the catalog format is embedded today.

- A schema has **no arrays**, so it can sit at any place in another manifest. Centers, scales and keys go in the JSON.
- It covers the population columns, the groups and the varying blocks. A varying block is a set of coefficients that
  differ between groups.
- It can hold groups with no population columns, because a Bayesian model can use groups alone.
- It saves the column names. The code that builds a name from a key can depend on the current culture.
- Regression, Bayesian and the later Learning adapter embed it and do not define their own.

## The rules in each format

| Rule | Design schema (S4) | Regression fit (S5) | Posterior draws (N4) | Learning pipeline (L2) |
| --- | --- | --- | --- | --- |
| Format | `axiotypic.design-schema` | `axiotypic.regression-fit` | `axiotypic.posterior` | `axiotypic.pipeline` |
| Older versions | Reads all | Reads all, with any older schema inside | Reads all, with any older schema inside | Reads all |
| In the manifest | Everything | Family, link, status, degrees of freedom, single values | Variables, dimensions, labels, seed, random stream scheme, counts, settings, the three kinds of diagnostics | Steps in order, feature count, element type, single values |
| In arrays | None | Coefficients, covariance and its factor, solver weights, group effects | Draws and their logarithms by chain, raw log weights, the source of each draw, statistics for each transition | Means, scales, weights, exact ridge numbers |
| Element types | None | `float64`, `int32` for exponents | `float64`, `int32`, `uint8` for stop reasons | `float64`, `int32`, `int64` and `uint8` for exact numbers |
| Limits that matter most | Columns, manifest | Columns, file | File, arrays | File, range of exponents |
| Sizes that must match | Keys, coding, terms and column names | Coefficients, covariance and schema. Group effects and keys. | Chains, draws, variable lengths, labels, weights and sources | Features in every step and in the model |
| Keys and comparers | Saved here | From the schema | From the schema, including groups used alone | None. Features are positions until the schema adapter exists. |
| NaN and infinity | Not allowed | Allowed where a fit has none: covariance with no degrees of freedom, likelihood of a perfect fit | Allowed for draws with zero weight, their log weights and weight checks | Not allowed |
| Training data | `none` | `none`. `derived` if S5 saves summaries for small-sample tests of mixed models. | `none`. `derived` with pointwise likelihoods or a curve's value at each training point. | `none`. `derived` for ridge, which keeps cross products or exact results made from them. |
| Registered names | Input kinds, codings, key types | Families, links, methods | Transforms, sampler, stream scheme | Standardizer, ridge, ordinary least squares, mean |
| Schema | Owns it | Embeds one | Embeds a list, one for each block of coefficients that needs its own | None yet. The adapter will embed one. |

Every format can follow every rule. Three cases need care:

- **Ridge.** A fitted ridge model can keep sums made from the training rows, so that it can solve again with exact
  arithmetic when rounding would spoil a prediction. L2 must save them, or solve before saving and store the exact
  result. Both fit these rules. Dropping them would change some predictions.
- **Posteriors.** A posterior is tied in memory to the model that produced it. A file cannot save that tie. After a
  reload the caller declares the model again, and Bayesian checks names, lengths, transforms and schemas. It cannot
  check that the priors or data are the same, so the documentation must say so. Curves add fields later, and that
  change gets a new version.
- **Gaussian processes in Learning.** They keep training rows. They are not in the first version of the pipeline
  format. When they are added, their files say `rows`.

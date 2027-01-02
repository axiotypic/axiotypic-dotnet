# Rules for saved files

Six libraries save their results to a file: design schemas, regression predictors, analysis plans and run records in
Modeling, fits in Regression, draws in Bayesian, pipelines, frame predictors, classifiers, clusters and boosted trees in
MachineLearning, item banks and their fits in ItemResponse, and simulated studies in Statistics. They share these rules.
A saved file outlives the program that wrote it, so each rule takes the simple choice that a later version can extend.

Some words used below:

- A **manifest** is the readable JSON part of a file. It says what the file holds.
- An **array** is a block of numbers stored in binary form.
- A **design schema** records how training data became the columns of a model: names, category keys, centers and
  scales. New rows need the same treatment.
- A **comparer** is the rule that says whether two category keys are equal, for example whether `North` equals `north`.

The rules start from the [Measurements catalog format](../site/guides/measurements/exchange-data.qmd#catalog-format).
They keep its strict reader, limits and closed list of types. They add arrays, a format name and a rule for comparers.

Modeling also saves three files that hold no model. An analysis plan states a question. It follows these rules but not the
layout of the file, as [its section](#the-fields-of-an-analysis-plan) explains. A [run record](#the-fields-of-a-run-record)
says what each method of a plan answered for one study, and it follows the layout too. A
[public report](#the-fields-of-a-public-report) has the parts of a record that its authors share. It is plain JSON, as a
plan is.

## The file

A file uses the published [safetensors](https://github.com/huggingface/safetensors#format) layout. It has a header that
lists the arrays, then the arrays themselves with no gaps. Our manifest and checksum are two of those arrays.

| Part | Content |
| --- | --- |
| Header length | 8 bytes, a little-endian integer |
| Header | JSON that gives the name, type, shape and position of each array. It starts with `"__metadata__": { "axiotypic": "1" }`, which marks the file as ours and gives the version of these layout rules. |
| `manifest` | The first array: the manifest as UTF-8 text, with no byte order mark, in `uint8` values |
| The model's arrays | In the same order as in the header |
| `sha256` | The last array: the SHA-256 hash of every earlier byte in the file, 32 `uint8` values |

**Padding.** Spaces at the end make the lengths of the header and the manifest multiples of 8. The model's
arrays go in order of value size, largest first. A program can then read each value in place.

**One reader and one writer.** They belong in `Axiotypic.Numerics`, which all six libraries use, and stay internal.
Four copies of the code that handles untrusted lengths would drift apart. Three small types are public, because callers
of every library need them: `SavedFileLimits` sets the [limits](#limits), `SavedTrainingData` gives the
[training data](#training-data) value, and `SavedFileInfo` [says what a file holds](#ask-what-a-file-holds).

**Checksum.** It finds accidental damage, such as one changed bit in a coefficient. It does not show who wrote the
file. Other safetensors readers ignore it. If another tool saves the file again, our reader can reject it.

### Why safetensors

We expect people to open these files outside .NET, so a layout that other tools can read is worth the extra checks.

| Option | For | Against |
| --- | --- | --- |
| **Safetensors** (chosen) | Existing readers open the arrays by name. The layout is documented. The header gives the exact file length before any array is read. | There are two JSON parts to check. It has no checksum of its own. The Python reader accepted a repeated name, so ours must check. |
| Our own layout: length, manifest, arrays, checksum | One JSON part and the fewest checks | No existing tool opens it. |
| ZIP with `manifest.json` and one entry per array | Common tools open it. .NET 11 [checks each entry's checksum](https://learn.microsoft.com/dotnet/core/compatibility/core-libraries/11/ziparchive-entry-crc32-validation). | .NET accepted two entries with one name, and extra bytes at the end. It [loads the list of entries before a program can count them](https://learn.microsoft.com/dotnet/standard/io/zip-tar-best-practices#memory-and-performance-considerations). |
| One JSON file with arrays as Base64 text | Simplest to write | Arrays grow by a third. The manifest is no longer readable. |

None needs a new .NET package. In a trial, the safetensors package for Python opened a file that .NET wrote, and every
array matched. The manifest is an array because the `__metadata__` part of the header holds only strings. There it
would be JSON escaped inside a string.

There is no compression. Deflate left 96% of the size of a million normal draws, and compressed data can expand to far
more than its stored size. A caller can compress the whole file.

## The manifest

The top level has exactly two fields:

- `trainingData`: what the file keeps from the training rows. See [Training data](#training-data).
- `content`: the saved object, with its own `format` and `version`. A schema saved alone has the same content as one
  embedded in a fit.

The names of the formats are `axiotypic.design-schema`, `axiotypic.regression-fit`, `axiotypic.regression-predictor`,
`axiotypic.posterior`, `axiotypic.pipeline`, `axiotypic.frame-ridge`, `axiotypic.frame-logistic`,
`axiotypic.frame-multinomial-logistic`, `axiotypic.sparse-pipeline`, `axiotypic.text-pipeline`,
`axiotypic.binary-classifier`, `axiotypic.text-classifier`, `axiotypic.multiclass-classifier`,
`axiotypic.text-multiclass-classifier`, `axiotypic.clusters`, `axiotypic.boosted-trees`, `axiotypic.item-bank`,
`axiotypic.item-response-fit`, `axiotypic.study-simulation`, `axiotypic.run-record`, `axiotypic.fit-record` and
`axiotypic.sampling-record`. An `axiotypic.analysis-plan` and an `axiotypic.public-report` are
[plain JSON](#the-fields-of-an-analysis-plan) and do not have this layout.

This is a logistic regression with one numeric input, one category and an intercept. The long numbers come from a real
fit of 16 made-up rows.

```json
{
  "trainingData": "none",
  "content": {
    "format": "axiotypic.regression-fit",
    "version": 5,
    "family": "binomial",
    "link": "logit",
    "observations": 16,
    "iterations": 7,
    "degreesOfFreedom": 12,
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
  }
}
```

The header of this file lists `coefficients` with shape `[4]`. It lists `covariance` and `covarianceFactor` with shape
`[4, 4]`. [Who owns the schema](#who-owns-the-schema) lists the fields inside `schema`, and
[The fields of a regression fit](#the-fields-of-a-regression-fit) lists the others inside `content`.

**Strict reading.** The reader rejects an unknown, repeated, missing or null field, a comment, and text that is not
valid Unicode. The writer leaves out an optional field that has no value. It rejects unpaired surrogates, which are
halves of a Unicode character, before it writes anything.

**Text for choices.** A choice such as a link or a coding is written as a fixed word, never as the number of a .NET
enumeration. An array of choices uses `uint8` codes, and the manifest lists the word for each code.

**Shared parts are saved once.** If two parts of a model use the same groups or schema, the file holds it once and both
refer to its position in a list. The libraries compare these objects by identity, so two equal copies would not work
together after a reload.

**Saved state.** The file holds the values that the calculation reads, which can differ from the public properties. A
Gaussian fit, for example, predicts from scaled weights, not from its rounded `Coefficients`. Without this rule
predictions could not be equal bit for bit.

## Arrays

- **Element types:** the shared reader and writer support 12 types. The header uses the safetensors names.

  | Kind | Types | Names in the header |
  | --- | --- | --- |
  | Floating point | `float16`, `float32`, `float64` | `F16`, `F32`, `F64` |
  | Signed integer | `int8`, `int16`, `int32`, `int64` | `I8`, `I16`, `I32`, `I64` |
  | Unsigned integer | `uint8`, `uint16`, `uint32`, `uint64` | `U8`, `U16`, `U32`, `U64` |
  | True or false | `bool`, one byte that must be 0 or 1 | `BOOL` |

- **Types in each format:** each format lists the types that it uses, and its reader rejects the others. A format that
  starts to use another of the 12 types gets a new version. Adding a type to the 12 changes the layout version.
- **Byte order:** little-endian, the order of the x64 and Arm64 machines that .NET runs on. A big-endian machine swaps
  the bytes.
- **Order of values:** row-major, so the last index changes fastest. Draws have the shape `[chain, draw, element]`, except
  in a [regression predictor](#the-fields-of-a-regression-predictor), which does not keep chains apart.
- **Shape:** one to eight dimensions, each at least 1. A single number goes in the manifest.
- **Names:** 1 to 200 ASCII letters, digits, `.`, `-` and `_`, unique in the file. `manifest`, `sha256` and
  `__metadata__` are taken. Safetensors gives the last one its own meaning in the header. A name is only a label and
  never a file path. Names that users choose, such as `β`, stay in the manifest.
- **References:** `content` refers to an array as `{ "array": "name" }`. Each of the model's arrays is used exactly
  once.
- **Large integers:** ridge models need integers with no fixed size. A `uint8` array holds their bytes, two's
  complement and little-endian. An `int64` array gives where each one starts.

## NaN and infinity

JSON has no number for NaN (not a number) or infinity.

| Option | Result |
| --- | --- |
| **The strings `"NaN"`, `"Infinity"` and `"-Infinity"`** (chosen) | Readable, and the names that [System.Text.Json](https://learn.microsoft.com/dotnet/api/system.text.json.serialization.jsonnumberhandling) uses |
| `null` | One value for three meanings |
| Not allowed in the manifest | Every single value that can be NaN needs its own array |

- An array holds the exact bits of each value, including NaN, infinity and negative zero.
- In the manifest, a finite number is a JSON number in the shortest form that gives the same value back. A trial wrote
  and read 999,513 finite values and changed none.
- Each format says which fields and arrays may hold a value that is not finite. The reader rejects one anywhere else.
- The reader also rejects a JSON number that is too large. .NET reads `1e999` as infinity without an error.

## Versions

There are two kinds of version. The header holds the version of the layout rules. Each `format` has its own `version`,
a whole number that starts at 1. An embedded schema keeps its own, so it can change without changing the formats around
it.

- **Any change gets a new version**, even a new optional field or type name. A strict reader would reject it anyway, and
  the version gives a clearer error. A version that no stable release has written yet can still change in place. Version
  2 of `axiotypic.regression-fit` changed twice in this way.
- **A reader rejects an unknown format or version.** It checks these before the other fields and before the types of
  the arrays, so a file from a newer library gives that error and not "unknown field".
- **A writer writes only the newest version.** An older library therefore cannot read a file from a newer one if the
  format has changed. There are four exceptions. An [analysis plan](#the-fields-of-an-analysis-plan) without a
  reference population or a method with code of its own, a regression model of [boosted
  trees](#the-fields-of-boosted-trees), and a sampling record that names no target and no starting values for only
  some parameters keep an earlier version, because a newer one only adds a part that they do not have. A [text
  pipeline](#the-fields-of-a-text-pipeline) or [classifier](#the-fields-of-a-text-classifier) gets the oldest version
  that has its steps.
- **A newer library must read every version that a stable release has written.** Previews and builds of `main` carry no
  promise. If a version changed after such a build, its files may not load, and the error may name a field and not the
  version.

| Option for older versions | Result |
| --- | --- |
| **Read all of them** (chosen) | Each version needs one more reader, and a saved test file that stays in the repository |
| Read the last two | Less code, but a file can stop loading after an upgrade |
| Read only the newest | Every upgrade means fitting every model again |

Dropping a version is a [breaking change](versioning.md#version-numbers). It needs a major release and a way to convert.

## Category keys and comparers

A category is saved with its type, its comparer and its keys in order. Text keys are saved exactly as given. Integer
keys are JSON numbers with no fraction or exponent, and `bool` keys are `true` or `false`. Some tools outside .NET
round integers above 2^53, but the .NET reader does not.

**Key types.** `string`, `bool`, and the signed and unsigned integers from 8 to 64 bits, with the names that
[DataFrames](../numerics/src/Axiotypic.DataFrames/SeriesDataTypeLabel.cs) uses, such as `int32`. A type that allows missing
values has its own name, such as `na_int32`. The match is exact, including case. Saving fails for any other type, such
as a date, a fraction or an application's own type. A later version can add one.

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
| **Ordinal, with or without case** (chosen) | .NET [recognizes both](https://learn.microsoft.com/dotnet/api/system.stringcomparer.iswellknownordinalcomparer), and neither depends on the user's culture |
| Culture comparers too | Results depend on the culture and on the [version of its data](https://learn.microsoft.com/dotnet/core/extensions/globalization-icu), so a key could match on one machine and not on another |

- **An unsupported comparer fails when the caller saves**, before the first byte. This covers culture comparers and an
  application's own comparers. The error names the input and the comparer.
- **Sorted sets need care.** A `SortedSet<string>` with no stated comparer uses the current culture, so it cannot be
  saved. One that uses an ordinal comparer can.
- The reader checks that the keys are distinct under the saved comparer. `ordinalIgnoreCase` uses the runtime's own
  table of letters. If a later .NET changes that table, two keys could become equal. The load then fails and does not
  merge them.
- Integer keys from a file go into a lookup with a random seed, as the JSON readers of DataFrames do now. Otherwise a file
  could list many keys that share one hash and make the load very slow. The row numbers, ancestors and groups of a
  posterior do the same. The keys of boosted trees are in increasing order, so a search finds one without such a lookup.

## Limits

Limits have defaults, and a caller can change each one. The writer applies the same limits, so a file saved with the
defaults also loads with them.

| Limit | Default | Based on |
| --- | --- | --- |
| Whole file | 1 GiB | 4 chains of 1,000 draws for about 33,500 values, at 8 bytes each |
| Manifest | 16 MiB | About 430,000 keys of 36 characters, the length of a UUID. The parser needs more memory than the text: in a trial, 16 MiB of empty JSON arrays took 368 MiB. |
| Header | 2 MiB | 4,096 arrays with the longest names and shapes need about 1.2 MiB |
| Nesting in the manifest | 16 levels | The deepest planned file is a pipeline that embeds a varying block, at 11 levels |
| Arrays in a file | 4,096, with the manifest and the checksum | About 2,000 model variables with two arrays each |
| Columns in a design | 100,000 | The covariance of that many coefficients would need 80 GB |

The limit on columns also covers the total width of all varying blocks, because many blocks can share one wide design.
The reader adds up the designs of those blocks as it reads them. It stops at the first one that goes over the limit.
In a file of draws, the limit covers the columns of all the designs together. Many large designs fit in 16 MiB of text,
and each column needs far more memory than its name.

An array also cannot have more elements than a .NET array allows, which is 2,147,483,591.

**Check before allocating.** The reader works in this order:

1. Check the header length, then read the header. Check the layout version first.
2. Check every name, type, shape and position. Multiply shapes without overflow. Reject gaps and overlaps.
3. Compare the exact length that the header implies with the limit, and with the stream if it knows its length.
4. Read and check the manifest, including every reference to an array. Then check that the format uses the type of each
   array. A file of another format therefore fails with `UnknownFormat`, whatever its arrays hold.
5. Read the arrays. If the stream does not know its length, enlarge each array only as bytes arrive.
6. Check the checksum, then each format's own rules. Only then return an object.

**Values can also cost memory.** Two categories of 20,000 keys fit in a small file, but their interaction has about 400
million columns. Compute such a size and check it before building anything. Check the range of every number that sets a
size, a shift or a number of steps, such as an exponent.

**Time can grow faster than the file.** Loading a fixed-effect fit multiplies its covariance factor by itself to check
the covariance, so the time grows with the cube of the columns. In a trial, 1,000 columns took 0.3 seconds and 4,000
took half a minute. The default limits allow about 8,000. A mixed-effects fit factors its matrices, so the time grows
with the cube of the columns and of the variance parameters. A program that loads files from other people should lower
the limit on columns or on the whole file.

A prediction can also cost more than the load. The exact numbers of a ridge model can have large negative exponents,
which take no space in the file. In a trial, one prediction from a file of 1.4 MiB used 2.1 GiB of memory. A program
that predicts with ridge files from other people should limit the memory of its process.

**A long name can have many uses.** A name has no limit of its own, and a short reference such as `[0, 1]` can use it
again. Look up each name once, then compare positions or objects. Do not store text that repeats a name for each use,
such as the name of an interaction.

**Dimensions must agree.** Each format lists the sizes that must match, such as coefficients and columns.

## Errors

- **Saving** something unsupported throws `NotSupportedException`. A caller that replaces a file saves to a new file and
  then moves it over the old one, because `File.Create` empties the old file before `Save` can fail.
- **Loading** a bad file throws `FormatException`. Both messages start with a fixed word, as in the catalog format. The
  table below lists the words.
- **Using** an operation that needs the training data after a reload throws `InvalidOperationException`. Its message
  starts with `TrainingDataRequired`.

| Problem | Words |
| --- | --- |
| Something that this version does not know | `UnknownFormat`, `UnknownVersion`, `UnknownField`, `UnknownType`, `UnknownStep` |
| Something known that is not supported here | `UnsupportedComparer`, `UnsupportedContent` |
| A field or key that is absent or given twice | `MissingField`, `RepeatedField`, `RepeatedKey` |
| A value or part that breaks a rule | `InvalidJson`, `InvalidLayout`, `InvalidReference`, `InvalidText`, `InvalidValue` |
| Sizes | `LimitExceeded`, `DimensionMismatch` |
| A file that is not intact | `Truncated`, `TrailingData`, `Damaged` |

`FormatException` lets us add a more specific exception type later without breaking callers. `InvalidDataException`
does not, because it is sealed. Messages give the place in the manifest, not the keys or values.

## Ask what a file holds

Each loader accepts only its own formats. A program that receives a file can ask `SavedFileInfo.Read` which format it
has, and then call the right loader. This example takes a plan from its own file or from the record of a run.

```csharp
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling.Plans;

static AnalysisPlan LoadPlan(Stream file)
{
    var info = SavedFileInfo.Read(file);
    file.Position = 0; // Go back to the start, because Read has moved past the manifest.
    return info.Format switch
    {
        "axiotypic.analysis-plan" => AnalysisPlan.Load(file),
        "axiotypic.run-record" => RunRecord.Load(file).Plan,
        _ => throw new NotSupportedException("The file holds neither a plan nor a run record."),
    };
}
```

```fsharp
open System
open System.IO
open Axiotypic.Numerics.Serialization
open Axiotypic.Statistics.Modeling.Plans

let loadPlan (file: Stream) =
    let info = SavedFileInfo.Read file
    file.Position <- 0L // Go back to the start, because Read has moved past the manifest.

    match info.Format with
    | "axiotypic.analysis-plan" -> AnalysisPlan.Load file
    | "axiotypic.run-record" -> (RunRecord.Load file).Plan
    | _ -> raise (NotSupportedException "The file holds neither a plan nor a run record.")
```

| Property | Value |
| --- | --- |
| `Format`, `Version` | The name and version of the saved object, as the file gives them |
| `TrainingData` | The [training data](#training-data) value, or `null` for a file that does not have one, which is an analysis plan or a public report |
| `Length` | The length of the whole file in bytes, as the header gives it. A plan and a public report have no header, so for these it is the number of bytes read. |

- **It reads only the header and the manifest,** with the limits, strict parsing and errors of a loader. It leaves the
  stream open just after the manifest. A plan or a public report is all manifest, so the call reads it to the end. Go
  back to the start of the file before loading. If the stream cannot seek, copy it to memory or to a file first.
- **It describes a format, or a version of a format, that the library does not know.** A version above the one that a
  loader reads means that a newer library wrote the file. The name is text from the file, so check it before you put it
  in a log or a page.
- **It refuses a newer version of the file layout.** The header gives [that version](#versions), and this library cannot
  read the rest of such a file. The message of the `FormatException` starts with `UnknownVersion`.
- **It does not check the rest.** The checksum, the arrays and the other fields can be wrong, and the file can still fail
  to load. If the stream does not know its length, the file can also be cut short. Use the loader before you trust the
  content.
- **No method loads every format.** The closed list of types in each library is what makes loading safe.

## Training data

A file holds no training data unless the model needs it. The `trainingData` field says which case applies. A file that is
plain JSON has no such field. A plan has nothing from a study. A public report has rounded results, and what its authors
release.

| Value | The file holds |
| --- | --- |
| `none` | Fitted results only, such as coefficients, centers, keys and draws |
| `derived` | Also values computed from the rows that are not themselves results. Examples are cross products of the columns, or one value for each row. |
| `rows` | Also training inputs or responses |

The documentation of each format says what it keeps and why. A caller can read the value before saving, and a loaded
object reports it.

The value describes a file, and not an object in memory. A regression fit has the same value before a save and after a
reload. Use `HasTrainingRows` to check whether a fit still has its rows.

`none` does not mean anonymous. Category keys can be names or student numbers, and a group effect describes one group.
The documentation must say so. With few rows, `derived` values can reveal the rows themselves.

## Types and code

- **No type is created from a name in a file.** Each reader compares the name with a fixed list in the code, and each
  entry calls code that was compiled with the library.
- **Only registered types load.** In version 1 the list is part of the library, and applications cannot add to it.
  Saving an application's own step or model fails.
- **No functions are saved.** A caller who used one, such as an F# prediction function, supplies it again.
- Use `JsonElement` and `Utf8JsonWriter`, not reflection-based serialization. A trimmed or [Native
  AOT](https://learn.microsoft.com/dotnet/core/deploying/native-aot/) program can then read a file. A trial program
  that wrote and read this layout gave the same results with and without Native AOT on Linux x64, and no warnings.

## Who owns the schema

Modeling owns `axiotypic.design-schema`. It gives the other libraries a function to write a schema as a JSON value, one
to read it back, and one to check it before saving starts. This is how the catalog format is embedded today.

- A schema has **no arrays**, so it can sit at any place in another manifest. Centers, scales and keys go in the JSON.
- It covers the population columns, the groups and the varying blocks. A varying block is a set of coefficients that
  differ between groups.
- It can hold groups with no population columns, because a Bayesian model can use groups alone.
- It saves the column names. The code that builds a name from a key can depend on the current culture.
- Regression, Bayesian and the MachineLearning frame adapter embed the same schema.

**Fields of version 1.** `intercept`, `inputs`, `terms` and `columns` are always present. They describe the population
columns, and all four are empty or `false` if there are none. Each term gives the position of one input, or of two for
an interaction. Three lists are optional:

| List | Each item |
| --- | --- |
| `groups` | The `name` of a group, with the `type`, `comparer` and `keys` of its category keys |
| `designs` | The columns of varying blocks that do not use the population columns, in the same four fields. Blocks can share an item. |
| `varying` | One varying block: the position of its `group`, the position of its `design`, and its `covariance`, which is `unstructured` or `diagonal`. A block with no `design` field uses the population columns. |

This schema has a population line in `x`. The intercept and slope vary by school, and so does a slope in `z`.

```json
{
  "format": "axiotypic.design-schema",
  "version": 1,
  "intercept": true,
  "inputs": [{ "name": "x", "kind": "continuous", "type": "float64", "center": 0, "divisor": 1 }],
  "terms": [[0]],
  "columns": ["Intercept", "x"],
  "groups": [{ "name": "school", "type": "int32", "comparer": "default", "keys": [3, 1, 2] }],
  "designs": [
    {
      "intercept": false,
      "inputs": [{ "name": "z", "kind": "continuous", "type": "float64", "center": 0.5, "divisor": 1 }],
      "terms": [[0]],
      "columns": ["z"]
    }
  ],
  "varying": [
    { "group": 0, "covariance": "unstructured" },
    { "group": 0, "design": 0, "covariance": "diagonal" }
  ]
}
```

- **Loading a schema alone.** `DesignSchema.Load` rejects a file that has groups or no population columns, with the word
  `UnsupportedContent`. A `DesignSchema` has no place for groups, and leaving them out would hide a loss. The other
  libraries read such a schema through internal code.
- **Coding without an intercept.** The file saves the coding that the model uses, and not whether the caller chose it.
  The reader and the builder both allow at most one input with full indicators, and none with an intercept. The
  builder and the formulas also report an error when there is no intercept and a category has no chosen coding, unless
  one category uses full indicators. The reader does not. A saved coding is already fixed, and
  `RegressionSpec.Without` can remove the intercept from a valid model.

## The fields of a regression fit

Regression owns `axiotypic.regression-fit`. Version 1 holds the fixed-effect fits: Gaussian, logistic and Poisson.
Version 2 adds [mixed-effects fits](#a-mixed-effects-fit) and does not change the fields of the others. Version 3 lets a
singular mixed fit have a Kenward-Roger adjustment, and changes nothing else. Version 4 adds `covarianceMethod` to mixed
fits, and changes nothing else. Version 5 adds `modeErrors` to the varying blocks of mixed fits, and changes nothing else.
The library writes version 5 and reads all five.

Only a successful fit has a file, so there is no field for its outcome. The fields of a fixed-effect fit are:

| Field | Content |
| --- | --- |
| `family` and `link` | `gaussian` with `identity`, `binomial` with `logit`, or `poisson` with `log` |
| `offset` | `fixed` or `logExposure`. Absent if the training data had no offset. A prediction needs the same kind. |
| `observations` | The number of training rows |
| `iterations` | The number of steps that the solver took. It is 0 for Gaussian fits. |
| `schema` | The design schema, with population columns and no groups |
| `degreesOfFreedom` | The observations less the columns |
| `deviance` and `logLikelihood` | As the fit reports them |
| `coefficients` and `covariance` | In the column order of the schema |
| `covarianceFactor` | Logistic and Poisson only. A matrix F with F Fᵀ equal to the covariance. Tests and intervals use it. |
| `residualVariance` | Gaussian only |
| `residualNorm` and `residualExponent` | Gaussian only. The square root of the sum of squared residuals is the first times two to the power of the second, which is from -2148 to 2046. The norm is zero, or from 1 up to 2. |
| `solver` | Gaussian only. Absent if the intercept is the only column. |

A Gaussian fit predicts from scaled numbers, because the rounded coefficients can lose digits. The fields of `solver`
hold them. One entry of each array belongs to each column:

| Field | Content |
| --- | --- |
| `weights` | The fitted weights. `smallWeights` is a second part, present if the responses differ very widely in size or if one part would lose digits that the tests need. |
| `origins` and `exponents` | The solver divides a predictor by two to the power of its exponent, then subtracts its origin. |
| `responseOrigin` and `responseExponent` | The same for the response, as two numbers |
| `rSquared` and `fStatistic` | R² and the joint F statistic of the slopes |
| `covarianceFactor` | A square root of the covariance in the scaled units, before the residual variance is applied |
| `standardErrors` and `statistics` | The standard error and the t statistic of each coefficient |

A Gaussian fit refuses its tests [if rounding could change
them](../site/guides/regression/rounding-in-tests.qmd). It decides that from
`weights`, `smallWeights`, `covarianceFactor` and the residual norm, so a loaded fit makes the same decision.

With no degrees of freedom the covariance holds only NaN, and `fStatistic`, `covarianceFactor`, `standardErrors` and
`statistics` are absent.

**NaN and infinity.** These fields of a fixed-effect fit can hold a value that is not finite. The reader rejects one in
any other field.

| Field | Infinity | NaN |
| --- | --- | --- |
| `covariance` | See "Checks" below | Every entry with no degrees of freedom. For other fits see "Checks" below. |
| `deviance` | Gaussian only, if it is too large for a `float64` | Never |
| `residualVariance` | If it is too large for a `float64` | With no degrees of freedom |
| `logLikelihood` | For a perfect Gaussian fit, whose residual norm is zero | Never |
| `rSquared` | Never | If the total sum of squares is zero |
| `fStatistic` and `statistics` | For a perfect fit, or if one is too large for a `float64` | For a perfect fit, if the estimate is also zero |
| `standardErrors` | If one is too large for a `float64` | Never |

**Training data.** A fixed-effect fit always says `none`. It has no value for each row, so fitted values, residuals
and leverages are not saved. `WithErrors` reads the rows again, so it needs a new fit. Everything else in the file is
still calculated from the rows:

- The covariance factor and the residual norm come from the training predictors and responses, as the coefficients and
  the covariance do. They summarize all rows.
- If the values of a design column lie close together for their size, its origin gives the value nearest zero exactly.
  That value belongs to one training row, after the centers and scales of the schema. `responseOrigin` gives one
  training response in the same way, less its offset. Do not share a Gaussian file if no single value may be known.
- With no degrees of freedom, the predictors and the coefficients give the responses back.

**Checks.** The covariance must be symmetric and must match its factor. The reader allows a relative difference of
1e-9 for rounding, measured against the product of the two standard errors. Below the normal range of a `float64` it
also allows one of the smallest steps for each column. A variance can be infinite only if a `float64` cannot hold it.
Any other entry can be infinite or NaN only if a sum of the sizes of its terms is too large for one. For a Gaussian
fit, `deviance` and `residualVariance` must be exactly what the residual norm gives. The reader does not check that
the weights, coefficients, standard errors and statistics agree with each other.

**Loading.** `GeneralizedLinearModel.Load<TFit>` fails with `UnsupportedContent` if the file holds another type of fit.
`GeneralizedLinearModel.Load<RegressionFit>` accepts any of them.

### A mixed-effects fit

The field `method` marks a mixed fit. With p population coefficients, a block of q local columns and G groups:

| Field | Content |
| --- | --- |
| `method` | `maximumLikelihood` or `restrictedMaximumLikelihood` for `gaussian`, and `laplace` or `adaptiveQuadrature` for the others |
| `quadratureOrder` | The number of nodes, from 1 through 256. Only `adaptiveQuadrature` has it, and always. That method also needs one varying block with one column. |
| `family`, `link`, `offset`, `observations` | As in a fixed-effect fit |
| `iterations` and `projectedGradientNorm` | The convergence record |
| `factorization` | `dense` or `sparse` |
| `dispersion` | The residual variance, or 1 for counts |
| `logLikelihood` | As the fit reports it |
| `covarianceMethod` | The formula of `covariance`: `knownVariances` or `curvature`, which only counts can have. A file from before version 4 does not have this field, and its formula is `knownVariances`. |
| `coefficients` and `covariance` | The p population coefficients and their covariance |
| `covarianceFactor` | A matrix F with F Fᵀ equal to the covariance. The small-sample tests use it. |
| `varying` | One item for each varying block of the schema, in order. `covariance` is the q × q group covariance, `modes` has shape `[G, q]`, and `singular` says whether the covariance is near a boundary. `modeErrors` has the shape of `modes` and holds the standard error of each. It is absent if the fit came from a file from before version 5. |
| `satterthwaite` | Gaussian only, and always present |
| `kenwardRoger` | REML only, and present if the caller asked for it |
| `schema` | The design schema, with its groups and varying blocks |

**Small-sample tests.** Both methods need only a few small matrices, which the file holds. s is the number of variance
parameters: q for a diagonal block and q (q + 1) / 2 for an unstructured one, added over the blocks. V is the
covariance of the responses, X the population design and E the derivative of V for one parameter.

| Field | Array | Shape | Content |
| --- | --- | --- | --- |
| `satterthwaite` | `root` | `[p, p]` | The upper triangular U with UᵀU = Xᵀ V⁻¹ X, for a residual variance of 1 |
| | `products` | `[s, p, p]` | Qᵀ E Q for each parameter, where Q is an orthonormal basis of the population columns |
| | `scales` | `[s + 1]` | A scale for each parameter, and one for the residual variance |
| | `information` | `[s + 1, s + 1]` | The observed information, divided by the scales of its row and column |
| `kenwardRoger` | `covariance` | `[p, p]` | The adjusted covariance |
| | `covarianceFactor` | `[p, p]` | A matrix with the same property as F, for the adjusted covariance |
| | `derivatives` | `[s, p, p]` | A matrix M for each parameter. The derivative of the covariance is F M Fᵀ, with the F of the fit. |
| | `weights` | `[s + 1, s + 1]` | The inverse of the expected information |

A fit can have no such tests. The field then has only `unavailable`, with the reason: `singular`, `notInterior`,
`indefinite`, `outOfRange`, `unidentified` or `lostDigits`. A loaded fit gives the same error as the original.

A singular fit always has the reason `singular` for `satterthwaite`. In version 2 it has the same reason for
`kenwardRoger`. From version 3 it has the adjustment there, or one of the last two reasons. It keeps the reason `singular`
only if it came from a file of version 2, because the adjustment needs the training rows. No other fit can have that
reason.

**Training data.** A Gaussian mixed fit says `derived`, and the others say `none`. The matrices for the tests are sums
over all rows, and none has a value for each row or each group. They add 8 ((s + 1) p² + s + 1 + (s + 1)²) bytes for
Satterthwaite's method, and 8 ((s + 2) p² + (s + 1)²) for the adjustment. For a random intercept and slope with two
coefficients each adds 288 bytes. They depend on the predictors and on the sizes of the groups, and can tell more about
both than the covariance does. With very few rows or groups, they can narrow down single values. The modes describe
single groups in every mixed fit. If a group has only one row, its mode describes that row.

The errors of the modes tell more, because they depend on the rows of each group. Take a Poisson model with one varying
intercept. Let v be the variance between groups, above zero. Let b be the mode of a group and s its error. The total of
the responses in the group is then 1/s² + (b − 1)/v, whatever the predictors and exposures. The file has all three
numbers. If a group has one row, the total is its response. If a binomial or Gaussian model has one varying intercept
and no predictors, the file gives the number of trials or rows in each group, and the total of its responses.

In other count models with one group for each row, the file and the other inputs (predictors, offsets and trial counts)
give the responses back. The file of a count model says `none` in all these cases. Do not share such a file if no single
response, or no total of a group, may be known.

**Checks.** Every number must be finite, and each covariance symmetric. The two covariances of the coefficients must
match their factors, as in a fixed-effect fit, and have no negative variance. The covariance of a group has no factor in
the file, so it has rules of its own. It must have no negative variance. A pair can exceed the product of its two
standard errors only by a relative 1e-9. No combination of its q columns can have a negative variance, except for an
allowance of 1e-9 q on the diagonal of the correlations. The reader checks neither rule for a variance below 1e-290,
because such a number has lost digits. A diagonal block must have no covariance between its columns. No value of
`modeErrors` can be negative. `root` needs a positive diagonal. `information` and `weights` must be positive definite.

Each block needs at least two group keys and as many observations as columns, with a minimum of 2. The minimum is 3
for a Gaussian block with an intercept. Keys without observations are valid. If a group and a predictor have the same
name, they need the same type of key, and a factor needs a level in common with the group.

The reader does not check that the matrices agree with the estimates. These checks take time in proportion to the cube
of the number of coefficients and of the number of variance parameters.

`Save` fails with `InvalidValue` if a number in an array is not finite. This happens if the squares of a predictor
overflow. It fails with `LimitExceeded` if the fit has more than 46,340 group effects in groups with observations and
the file must have the Kenward-Roger adjustment, because no .NET array can hold the matrix for its calculation.

**Loading.** `GeneralizedLinearMixedModel.Load` fails with `UnsupportedContent` for a fixed-effect fit, and
`GeneralizedLinearModel.Load` does so for a mixed one.

## The fields of a regression predictor

Modeling owns `axiotypic.regression-predictor`. It is a fitted regression reduced to what a prediction needs. A program
that references only Modeling can load it, pass a data frame and get a mean for each row. `ToPredictor` on a fit makes
one from estimates, and `ToPredictor` on a compiled Bayesian model makes one from draws. [Saved predictors for
regression models](saved-predictors.md) explains why the format exists.

This is the content of a Poisson regression of visits in two sites, with the hours of each row as its exposure:

```json
{
  "format": "axiotypic.regression-predictor",
  "version": 1,
  "source": "estimate",
  "family": "poisson",
  "link": "log",
  "response": "events",
  "offset": { "kind": "logExposure", "name": "hours", "type": "int32" },
  "elementType": "float64",
  "coefficients": { "array": "coefficients" },
  "covarianceFactor": { "array": "covarianceFactor" },
  "libraryVersion": "0.26.0",
  "label": { "name": "visits" },
  "schema": {
    "format": "axiotypic.design-schema",
    "version": 1,
    "intercept": true,
    "inputs": [
      {
        "name": "site", "kind": "categorical", "type": "string", "comparer": "ordinal",
        "keys": ["a", "b"], "coding": "treatment", "reference": 0
      }
    ],
    "terms": [[0]],
    "columns": ["Intercept", "site[b]"]
  }
}
```

A predictor comes from one of two sources. An **estimate** has one set of coefficients, from a fit by least squares or
maximum likelihood. A **posterior** has one set for each draw of a Bayesian fit. Version 1 describes both, so that a
program needs one format. Package versions 0.26.0 and 0.27.0 refuse a posterior with the word `UnsupportedContent`, and
later versions read both.

These fields are the same for both sources:

| Field | Content |
| --- | --- |
| `source` | `estimate` or `posterior` |
| `family` and `link` | As in a [regression fit](#the-fields-of-a-regression-fit) |
| `response` | Optional. The name of the response |
| `offset` | Absent if the model has none. Otherwise its `kind`, which is `fixed` or `logExposure`, with the `name` and the numeric `type` of its column. Exposures are not logs. |
| `trials` | Binomial only, and optional. The `name` and the numeric `type` of the column with the number of trials |
| `elementType` | `float64` or `float32`, for the arrays of floating-point numbers. An estimate always has `float64`. |
| `libraryVersion` | The version of Axiotypic that made the predictor. It can end with the commit that built the library. A program that loads the predictor and saves it again keeps this version. |
| `label` | Optional facts from the caller, at least one: `name`, `created` and `sourceSha256`. The time has the form `2026-05-01T09:30:00.0000000+00:00`. The hash is that of the full file that the predictor came from, in lower case. |
| `schema` | The design schema, with population columns. Every group has a varying block. |

With p population columns, a varying block of q columns, G groups and D draws, the numbers are:

| Field | Estimate | Posterior |
| --- | --- | --- |
| `draws` | Absent | D, the number of draws. Chains are not kept apart, and draws with a weight of zero are left out. |
| `coefficients` | `[p]` | `[D, p]` |
| `residualScale` | Gaussian only. The residual standard deviation as one number. Absent for a fixed-effect fit with no degrees of freedom. | Gaussian only. An array of shape `[D]` |
| `degreesOfFreedom`, `residualNorm` and `residualExponent` | Gaussian without groups, and optional. All three or none, as in a regression fit | Absent |
| `solver` | Gaussian without groups. Absent if the intercept is the only column | Absent |
| `covarianceFactor` | Logistic and Poisson without groups, and optional. A matrix F of shape `[p, p]` with F Fᵀ equal to the covariance | Absent |
| `varying` | One item for each varying block of the schema, in order. `effects` has the shape `[G, q]`. | The same, with the shape `[D, G, q]`. `factor` has the shape `[D, q (q + 1) / 2]`. |
| `weights` | Absent | Present only if the draws have unequal weights. Shape `[D]`, always `float64`, with a sum of 1 |
| `checks` | With groups only. `singular` says whether the covariance of any block is near a boundary. | `divergences`, `rHat`, `bulkEffectiveSampleSize`, `tailEffectiveSampleSize` and `modelProved` |

**Solver of a Gaussian estimate.** A Gaussian fit predicts from scaled numbers, so the predictor keeps them.
Without them its predictions would not have the same bits as those of the fit. `solver` holds `weights`, `smallWeights`,
`origins`, `exponents`, `responseOrigin` and `responseExponent`, with the meaning that they have in a regression fit. It
also holds `covarianceFactor`, in the scaled units, if the file has `degreesOfFreedom`. It leaves out R², the F statistic
and the tests of the coefficients, because no prediction needs them.

**Uncertainty.** Intervals need the covariance factor, and for a Gaussian fit also the degrees of freedom and the
residual norm. The caller can leave them all out. A mixed fit never has them, because they would not cover the
uncertainty of the group effects.

**Spread for new groups in a posterior.** The effects of a new group in one draw are T z, where z holds independent
standard normal numbers. T is the diagonal matrix of the standard deviations times the Cholesky factor of the
correlation. `factor` holds the lower triangle of T by rows, so a block of two columns has three numbers for each draw.
A block with a diagonal covariance has the same shape, with zeros off the diagonal.

**Checks of a posterior.** These are the number of divergences, the largest rank-normalized R-hat, and the smallest bulk
and tail effective sample sizes over the exported values. One of the last three is absent if it is undefined, for
example because the chains are too short or the draws have weights. R-hat is the string `"Infinity"` if each chain
stayed at one value and these values differ. That is a failure to converge, so the file must not leave it out.
`modelProved` is `true` if the library knew that the draws came from this model. It is `false` after a caller declared
the model again for draws from a file.

**Names.** The response, the offset and the trials have names that differ from each other and from every input and
group. One column can be both an input and a group.

**NaN and infinity.** Two fields can be infinite: `residualScale`, if it is too large for a `float64`, and `rHat` in the
checks of a posterior. Each is then the string `"Infinity"`. No field or array can hold NaN.

**Checks by the reader.** Every array must have the shape that the schema gives. If the file has the residual norm and the
degrees of freedom, `residualScale` must be exactly what they give. The reader does not check that the coefficients
agree with the solver, so a file from an untrusted source can state coefficients that its predictions do not use.

A posterior needs at least one draw. Its residual scales and the diagonal of each `factor` cannot be negative, and the
`factor` of a diagonal block must have zeros off the diagonal. Each of the `weights` must be positive, they must not all
be equal, and their sum can differ from 1 by at most one part in a billion.

**Training data.** The file says `none`. That does not make it anonymous. It has the category keys and the group keys,
which can be names. Each group effect describes one group, and if the group had one row, the effect describes that row.
The solver of a Gaussian estimate can hold one training response and one value of each predictor exactly, as a
[regression fit](#the-fields-of-a-regression-fit) can.

## The fields of a pipeline

MachineLearning owns `axiotypic.pipeline`. Version 2 adds the optional field `weighted` to the exact sums of ridge, and
changes nothing else. The library writes version 2 and reads both. A pipeline has these fields, and all are always
present:

| Field | Content |
| --- | --- |
| `features` | The number of features. Every step has the same number. |
| `elementType` | `float64` |
| `steps` | One `standardizer`, then one model. Each step gives its name in `kind`. |

This ridge model has one feature and has solved its coefficients exactly:

```json
{
  "format": "axiotypic.pipeline",
  "version": 2,
  "features": 1,
  "elementType": "float64",
  "steps": [
    { "kind": "standardizer", "means": { "array": "means" }, "scales": { "array": "scales" } },
    {
      "kind": "ridge",
      "penalty": 3,
      "penalizeIntercept": false,
      "coefficients": { "array": "coefficients" },
      "fastPath": true,
      "interceptResolved": true,
      "solution": {
        "numerators": {
          "starts": { "array": "solution.numerators.starts" },
          "bytes": { "array": "solution.numerators" }
        },
        "exponents": { "array": "solution.exponents" },
        "denominators": {
          "starts": { "array": "solution.denominators.starts" },
          "bytes": { "array": "solution.denominators" }
        },
        "denominatorOf": { "array": "solution.denominatorOf" }
      }
    }
  ]
}
```

**Steps.** The fields marked "optional" are absent when the fit did not need them.

| Step | Fields |
| --- | --- |
| `standardizer` | `means` and `scales`. Optional: `meanRemainders`, the part of each mean that rounding lost, and `multipliers`, which apply to the features first. |
| `mean` | `mean` |
| `ordinaryLeastSquares` | `coefficients`, the rounded public values. The model predicts from `weights`, `origins` and `exponents`, with one value for the intercept and then one for each feature, and from the numbers `responseOrigin` and `responseExponent`. Optional: `smallWeights`, a second part of the weights. |
| `ridge` | `penalty` and `penalizeIntercept`, then the state below |

**One target in ordinary least squares.** If the targets lie close together for their size, the fit measures them from
the one nearest zero. `responseOrigin` × 2^`responseExponent` is then exactly that target. The model needs it to give the
same bits. The file still says `none`, because the value serves as a fitted center. Do not share such a file if no single
target may be known.

**State of ridge.** If every feature is constant and the intercept is not penalized, ridge has only the field `mean`, and
the file says `none`. Every other ridge file says `derived` and has these fields:

| Field | Content |
| --- | --- |
| `coefficients` | The intercept, then the slopes, as the model reports them |
| `fastPath` | Whether a prediction can first try the rounded coefficients |
| `interceptResolved` | Whether a row of zeros can use the reported intercept with no further check |
| `solution` | The coefficients as fractions of large integers, if the model has solved them. They are exact, unless `sums` is also present. |
| `sums` | Exact sums from the training rows, if a later query could need another solve |

At least one of `solution` and `sums` is present. The file holds the state that the model has when it is saved. Solving
first could take very long for a model with many features. Two saves of one model can therefore differ, but they give the
same predictions.

**Exact numbers.** Each group of large integers has the fields `bytes` and `starts`, as [Arrays](#arrays) describes. An
integer with an exponent is odd, or it is zero and its exponent is zero. Its value is the integer times two to that power.

- **In `solution`**, coefficient `i` is `numerators[i]` × 2^`exponents[i]`, divided by the item of `denominators` at
  position `denominatorOf[i]`. The denominators are positive and odd. Coefficients can share one.
- **In `sums`**, `observations` is the number of rows. `values` and `exponents` hold these sums, in this order, for the
  targets y and the standardized columns x and z:
  1. Σy.
  2. Σx for each column.
  3. W Σxy − D Σx Σy for each column. D is 1 plus the squares of `constants`. W is D times the number of rows, plus the
     penalty if the intercept is penalized.
  4. Σxz for each pair of columns, by row of the upper triangle, with the diagonal.

**Weights in `sums`.** If the fit had a row weight other than 0 and 1, `weighted` is `true`. It is otherwise absent.
Every sum above then has the weight v of the row as another factor: `Σvy`, `Σvx`, `W Σvxy − D Σvx Σvy` and `Σvxz`. W is
D times the total weight, plus the penalty if the intercept is penalized. A last item holds the total weight Σv, which
must be positive. `observations` is still a number of rows, without those of weight 0.

**Columns in `sums`.** Ridge treats proportional columns as one group and leaves constant columns out. If a fit has
either, `groups` gives the group of each feature, or -1 for a constant column. `representatives` gives the feature
that stands for each group, and the sums use only these. Two more fields are optional:

- `references` gives the ratios inside each group of several columns, and zero elsewhere. They are reduced by
  their common factor, so they are not copied from a training row.
- `constants` gives the value of each constant column, if the intercept is penalized and a value is not zero.

**Checks.** Exponents have fixed bounds, and no fraction can be too large for a `float64`. The reader also checks the
sums of each pair of columns. Only a solve can show that all sums fit together, so a prediction can still throw
`FormatException`. The reader does not compare `coefficients` with the numbers that predict, here or in ordinary least
squares. A changed file can therefore report slopes that it does not use.

**What cannot be saved.** A pipeline with any other model fails with `UnknownStep` before the first byte. This covers a
Gaussian process, a pipeline inside a pipeline and an application's own model. An application's own regressor can be used
if it returns a model from this library with the right number of features.

**Loading.** `Pipeline.Load<TModel>` fails with `UnsupportedContent` if the file holds another type of model.
`Pipeline.Load<IRegressionModel>` accepts any of them. The property `TrainingData` gives the [training
data](#training-data) value, and throws `NotSupportedException` for a model that this format does not support.
`TryGetSavedTrainingData` returns false for such a model instead. The pipelines for sparse features, documents and
classifiers have the same two members. They look only at the final model, so a save can still fail for another reason.

## The fields of a frame predictor

`Axiotypic.MachineLearning.Modeling` owns `axiotypic.frame-ridge`, `axiotypic.frame-logistic` and
`axiotypic.frame-multinomial-logistic`. Each format saves the rules for preparing named columns and a fitted model. Each
reader checks the format name and the kind of the final step.

Version 2 of the formats for ridge and for two labels adds `imputeMedian`, `rangeScaler` and `interquartileRangeScaler`,
and changes nothing else. The library writes version 2 and reads both. The format for several classes has these steps from
its version 1.

| Field | Content |
| --- | --- |
| `features` | The number of encoded columns. A treatment with three keys gives two columns. |
| `elementType` | `float64` |
| `pipelineVersion` | 2, the version of the [standardizer and ridge fields](#the-fields-of-a-pipeline) |
| `schema` | An embedded [design schema](#who-owns-the-schema) with one main effect per input in input order. The model supplies the intercept. There are no groups or interactions. |
| `labelRule` | Only in `axiotypic.frame-logistic`, which needs it. It gives both labels, the probability threshold and the decision at a tie. A classifier saved from a [threshold selection](machine-learning-api.md#choose-and-test-a-decision-threshold) holds the chosen rule. |
| `classes` and `tieRule` | Only in `axiotypic.frame-multinomial-logistic`, which needs both. They have the meaning and the checks of a [classifier for several classes](#the-fields-of-a-classifier-for-several-classes). |
| `steps` | One preparation step per input in schema order, followed by one `ridge`, `logistic` or `multinomialLogistic` step matching the format. |

Each preparation step gives its `input` name, `version` (1) and `kind`. The name and type must match the
corresponding schema input. The encoded column names must be distinct and match the coding order.

- `imputeMean` replaces NaN with the finite `fill`. From version 2, `imputeMedian` does the same. The two names record
  where the number came from. The schema takes the prepared doubles with center 0 and divisor 1.
- Either of them can have a `scaler`, which applies after filling. The reader checks that the center and scale are finite
  in the original units, the scale is positive and the scaled fill is finite. A constant column has scale 1. The `kind`
  of the scaler is one of these:
  - `standardizer` for one column, with any mean remainder and multiplier. Array names start with the zero-based input
    position, as in `input0.means`.
  - `rangeScaler`, from version 2. It subtracts `center`, the training minimum, and divides by `scale`, the maximum
    minus the minimum.
  - `interquartileRangeScaler`, from version 2. It subtracts `center`, the training median, and divides by `scale`, the
    distance between the quartiles. Optional: `centerRemainder`, the part of the median that rounding lost, which it
    subtracts after `center`, and `multiplier`, which it applies to the value first. With a `multiplier`, the other
    three numbers are in multiplied units. The writer adds one of 2^96 when the distance is too small for a double to
    hold with full precision.
- `trimTreatment` trims text and matches keys using `ordinal` or `ordinalIgnoreCase`. The schema holds the reference
  position. If `unknownLast` is true, the final key represents unseen values and cannot be the reference. Otherwise an
  unseen key fails. A missing string always fails.

For the [attendance fit](../learning/samples/SavedAttendance/README.md), the first step fills missing hours with 1
and scales by the population standard deviation. The second step uses A as the reference and makes one indicator
for B. The model receives two columns, so it needs two slopes and an intercept. The `ridge` step keeps the same
exact numbers as a dense pipeline. A prediction can throw `FormatException` if an exact solve finds inconsistent sums.
The [version 1 fixture](../learning/test/Axiotypic.MachineLearning.Modeling.Tests/SavedFrameRidgeTests.cs) gives the
full manifest and arrays. The [package checks](../learning/eng/README.md) keep the attendance fit as a file, which
C# and F# must both write and read.

For a [binary outcome](../learning/src/Axiotypic.MachineLearning.Modeling/README.md#save-a-binary-classifier),
the `labelRule` and the final `logistic` step use the [classifier fields](#the-fields-of-a-classifier).
The `centers` and `slopes` arrays each have one finite value per encoded column in schema order.
The log odds and probability refer to `positiveLabel`. If the probability equals `threshold`,
`tieIsPositive` selects `positiveLabel` when true and `negativeLabel` when false.

For [several classes](../learning/src/Axiotypic.MachineLearning.Modeling/README.md#save-a-classifier-for-several-classes),
the final `multinomialLogistic` step has the same fields as in a
[file without named columns](#the-fields-of-a-classifier-for-several-classes). Its `centers` have one value per encoded
column, and `slopes` has the shape `[classes, encoded columns]`. This is a format of its own, because the reader in a
released package knows only two labels.

The files omit the frame, target name and row assignments. The classifiers and a mean-only ridge fit report
`trainingData` as `none`. Ridge reports `derived` for cross products or exact results derived from them.
Category keys, class labels and results from small groups can identify individuals in either case.

## The fields of a sparse pipeline

MachineLearning also owns `axiotypic.sparse-pipeline`, for models whose features are a sparse matrix. Version 1 has the
same three fields as a pipeline: `features`, `elementType` and `steps`. The steps are one `sparseRidge`, or one
`sparseScaler` and then one `sparseRidge`. All their fields are always present.

```json
{
  "format": "axiotypic.sparse-pipeline",
  "version": 1,
  "features": 2,
  "elementType": "float64",
  "steps": [
    { "kind": "sparseScaler", "scales": { "array": "scales" } },
    {
      "kind": "sparseRidge",
      "penalty": 3,
      "intercept": 2.5,
      "interceptExponent": 0,
      "slopes": { "array": "slopes" },
      "slopeExponent": 0,
      "iterations": 4,
      "errorBound": 1E-09
    }
  ]
}
```

| Step | Fields |
| --- | --- |
| `sparseScaler` | `scales`. The model divides each feature by its scale. |
| `sparseRidge` | `penalty`, `iterations` and `errorBound`, as the model reports them. The other four give the coefficients. |

**Coefficients.** The intercept is `intercept` × 2^`interceptExponent`. Each slope is its value in `slopes` ×
2^`slopeExponent`. Both exponents are zero, unless a coefficient is so small that a `float64` cannot hold all its
digits. The model then predicts from these values and not from the rounded public ones.

**Why a separate format.** Version 0.22.0 of `Axiotypic.Learning`, the old name of MachineLearning, reads version 1 of
`axiotypic.pipeline`. New steps in that format would have needed a new version. A writer writes only the newest version,
so version 0.22.0 could then have read no new dense file, although nothing in those files had changed.

**Checks.** Every number is finite. The penalty is positive, and `iterations` and `errorBound` are not negative. Each
scale is positive and at least the smallest normal `float64`. The exponents are from -2048 to 2048, and no coefficient can
be too large for a `float64`. The limit on [columns in a design](#limits) does not apply, because each feature takes 8
bytes or more in the file.

**Training data.** The file always says `none`. A slope or a scale can still describe one training row, if no other row
has a value in that column.

**What cannot be saved.** The rules are those of a dense pipeline. An application's own model and a pipeline inside a
pipeline fail with `UnknownStep` before the first byte.

**Loading.** `SparsePipeline.Load<TModel>` reads a file with a scaler, and `SparseRidgeRegressionModel.Load` reads one
without. Each fails with `UnsupportedContent` for the other kind.

## The fields of a text pipeline

MachineLearning also owns `axiotypic.text-pipeline`, for models that take documents. It has the same three fields as a
sparse pipeline, and `features` is the number of words. The steps are one `wordCounter`, then the steps of a
[sparse pipeline](#the-fields-of-a-sparse-pipeline), with the same fields. All fields are always present. Version 2
counts [pairs of words](#pairs-of-words) too, and changes nothing else. Version 3 has [word weights](#word-weights). The
library writes version 3 for a pipeline with weights, version 2 for any other pipeline that counts pairs and version 1
for the rest. It reads all three.

```json
{
  "format": "axiotypic.text-pipeline",
  "version": 1,
  "features": 2,
  "elementType": "float64",
  "steps": [
    { "kind": "wordCounter", "unicodeVersion": "18.0.0", "words": ["café", "the"] },
    { "kind": "sparseScaler", "scales": { "array": "scales" } },
    {
      "kind": "sparseRidge",
      "penalty": 3,
      "intercept": 2.5,
      "interceptExponent": 0,
      "slopes": { "array": "slopes" },
      "slopeExponent": 0,
      "iterations": 4,
      "errorBound": 1E-09
    }
  ]
}
```

**Words.** `words` lists the words in column order. The model counts them in each document. A word is a run of letters
and decimal digits, with the marks that follow them. It is in lower case, and each accent is combined with its letter
where one character exists for both (Unicode normalization form C). Everything else in a document ends a word.

**Checks.** There is one word for each feature. Each word is in the form above, and comes after the previous one in the
order of UTF-16 codes, so none is there twice. The error for a wrong word gives its place and not the word. The words count
toward the [limit on the manifest](#limits). In 16 MiB there is room for about 1.5 million words of eight letters.

**Unicode versions.** MachineLearning gets its character rules from the package `Meziantou.Framework.Unicode`, so they
do not depend on the machine. A later version of the package can use a later version of Unicode, which adds characters
and can change the class of an old one. `unicodeVersion` is the version whose rules gave the words, always with three
numbers. If a loaded model is saved again, the field stays the same. Two things can happen to a file from another
version:

- **A saved word is no longer valid.** It is not one word any more, or has another lower case. The load fails, and the
  error names both versions.
- **Every saved word is still valid.** The load succeeds. A new document that contains such a character can then split in
  another place, so its counts and its prediction can change without an error. For example, U+1AE0 is an accent in newer
  versions of Unicode and belongs to the word around it. In older versions it has no class, so it ends a word.

A document without such a character keeps its words. That is why another version alone does not stop a load. A program can
compare `FittedWordCounter.UnicodeVersion`, which comes from the file, with `WordCounter.CurrentUnicodeVersion`.

**Why a separate format.** Version 0.23.0 of `Axiotypic.Learning` reads version 1 of `axiotypic.sparse-pipeline`. A new
step there would have needed a new version, and version 0.23.0 could then have read no new sparse file.

**Training data.** The file always says `none`, because it holds no document. It does hold the words, which come from the
training documents and can include names.

**What cannot be saved.** The rules are those of a sparse pipeline.

**Loading.** `TextPipeline.Load<TModel>` reads a file with a scaler, with word weights or with neither. The other `Load`
methods fail with `UnknownFormat`.

### Pairs of words

`Transforms.CountWordsAndPairs` also counts each pair of words that follow each other. Version 2 of a text pipeline and
of a [text classifier](#the-fields-of-a-text-classifier) saves such a counter. Its first step is a `wordAndPairCounter`,
with the same fields as a `wordCounter`:

```json
{ "kind": "wordAndPairCounter", "unicodeVersion": "18.0.0", "words": ["café", "café the", "the"] }
```

**Order.** `words` holds the words and the pairs in one list, in column order. `features` is the length of that list. A
pair is its two words with one space (U+0020) between them. No word contains a space, so a text with one is a pair.

**Counting.** A pair is counted where its two words follow each other in a document, whatever separates them. A word that
is not in the list still stands between its neighbors, so they form no pair.

**Checks.** The words have the checks of version 1, and the order covers the whole list. Both words of a pair must be in
the list too, as they are after every fit. The error for a wrong pair gives its place and not the pair.

**One first step for each version.** Version 1 has only a `wordCounter` and version 2 only a `wordAndPairCounter`. The
other one gives `UnsupportedContent`. A plan can count pairs and keep none, because all of them are rare. Its file still
has a `wordAndPairCounter`, so `FittedWordCounter.IncludesPairs` is the same after loading. Without word weights, that
file is version 2.

| Option for pairs | Result |
| --- | --- |
| **As text among the words** (chosen) | One list gives the name of each column. A word is repeated in each of its pairs. |
| As the places of the two words, in an array | A shorter file, but the order of the columns needs a rule of its own |

### Word weights

`Transforms.WeightWords` gives rare words more weight. Version 3 of a text pipeline and of a
[text classifier](#the-fields-of-a-text-classifier) saves such a pipeline. Its first step is a `wordCounter` or a
`wordAndPairCounter`, with the fields and checks above. The second is a `wordWeighter`, and then comes the model:

```json
{ "kind": "wordWeighter", "weights": { "array": "weights" } }
```

**Weights.** `weights` has one number for each feature, in column order. It is ln((1 + n) / (1 + d)) + 1 for a word or
pair in d of the n training documents.

**Prediction.** For a word that occurs k times in a document, the value is (1 + ln k) times its weight. The row is then
divided by the square root of the sum of its squares. A row of zeros stays as it is.

**Checks.** Each weight is from 1, for a word in every training document, to 1 + ln 2³⁰, which is about 21.79. No fit
gives a larger one, because d is at least 1 and n is at most 2³¹ − 1. The file does not hold n, so the reader cannot
check that all the weights come from the same number of documents.

**Always weights, and never scales.** Version 3 without a `wordWeighter`, or with a `sparseScaler`, gives
`UnsupportedContent`. So does a `wordWeighter` in version 1 or 2.

| Option for weights | Result |
| --- | --- |
| **The weight of each word** (chosen) | The same kind of array as the scales. A loaded pipeline predicts from the same numbers. |
| The numbers of documents, n and d | Whole numbers that say more about the training data. Each load must calculate the logarithms again, and another machine can round them differently. |

## The fields of a classifier

MachineLearning also owns `axiotypic.binary-classifier`, for a
[classifier for two labels](machine-learning-api.md#classifiers-for-two-labels). Version 1 has the same three fields as
a pipeline, `features`, `elementType` and `steps`, and a fourth, `labelRule`. All fields are always present, except the
two optional ones of `standardizer`.

```json
{
  "format": "axiotypic.binary-classifier",
  "version": 1,
  "features": 2,
  "elementType": "float64",
  "labelRule": { "positiveLabel": 1, "negativeLabel": 0, "threshold": 0.5, "tieIsPositive": true },
  "steps": [
    { "kind": "standardizer", "means": { "array": "means" }, "scales": { "array": "scales" } },
    {
      "kind": "logistic",
      "penalty": 3,
      "centerLogOdds": 0.5,
      "centers": { "array": "centers" },
      "slopes": { "array": "slopes" },
      "iterations": 4,
      "errorBound": 1E-09
    }
  ]
}
```

**Label rule.** The probabilities are those of `positiveLabel`. A row gets that label if its probability is above
`threshold`, and `negativeLabel` if it is below. `tieIsPositive` says which label a probability equal to `threshold` gives.

After [choosing a threshold](machine-learning-api.md#choose-and-test-a-decision-threshold), call `Save` on the
selection. It writes the refitted classifier with the chosen `labelRule` in the same version 1 format. The usual
loader restores the decision at a tie. The file omits the other thresholds, scores and held-out probabilities.
Saving the underlying probability model directly preserves its original rule.

**Steps.** There is one `logistic` step alone, or a transform and then a classifier. The transform is a `standardizer`,
as in [a pipeline](#the-fields-of-a-pipeline), or a `sparseScaler`, as in
[a sparse pipeline](#the-fields-of-a-sparse-pipeline). The classifier is one of these:

| Step | Fields |
| --- | --- |
| `logistic` | `penalty`, `iterations` and `errorBound`, as the model reports them. The other three give the log odds. |
| `positiveShare` | `positiveShare`, the probability for every row, and `logOdds`, its log odds |

**Log odds.** A logistic model starts from `centerLogOdds`. For each feature it adds the feature minus its value in
`centers`, times its value in `slopes`. The centers are the column means of the training rows. The intercept that the
model reports is the result for a row of zeros, rounded. The model starts from it for sparse features, and keeps what the
rounding lost. The reader calculates both again with exact sums, so they are not in the file.

**Why one format for both kinds of features.** A fitted logistic model takes dense and sparse features, so a model alone
belongs to neither pipeline format. In a pipeline, the first step shows which kind it takes: dense features for a
`standardizer`, and sparse ones for a `sparseScaler`.

**Why a separate format.** The reason is that of a text pipeline. New steps in `axiotypic.sparse-pipeline` would have
needed a new version, and version 0.23.0 of `Axiotypic.Learning` could then have read no new file of a sparse regression
model.

**Checks.** Every number is finite. The labels differ, and the threshold is from 0 to 1. The penalty is positive, and
`iterations` and `errorBound` are not negative. The intercept cannot be too large for a `float64`. `positiveShare` lies
between 0 and 1, and `logOdds` must give the same probability apart from rounding. The limit on
[columns in a design](#limits) does not apply.

**Training data.** The file always says `none`. The means, scales and slopes still come from the training rows. They can
describe one row, if no other row has a value in that column.

**What cannot be saved.** An application's own model and a pipeline inside a pipeline fail with `UnknownStep` before the
first byte. A `positiveShare` model has no method to save it alone.

**Loading.** `Pipeline.LoadClassifier<TModel>` reads a file with a standardizer, `SparsePipeline.LoadClassifier<TModel>`
one with a scaler, and `LogisticClassificationModel.Load` one with a model alone. Each fails with `UnsupportedContent`
for the other two kinds, and the message names the right method.

## The fields of a text classifier

MachineLearning also owns `axiotypic.text-classifier`, for a classifier for two labels that takes documents. It has the
same four fields as [a classifier](#the-fields-of-a-classifier), and `features` is the number of words. All fields are
always present. Version 2 counts [pairs of words](#pairs-of-words) too, and changes nothing else. Version 3 has
[word weights](#word-weights). The library chooses the version as for a text pipeline, and reads all three.

```json
{
  "format": "axiotypic.text-classifier",
  "version": 1,
  "features": 2,
  "elementType": "float64",
  "labelRule": { "positiveLabel": 1, "negativeLabel": 0, "threshold": 0.5, "tieIsPositive": true },
  "steps": [
    { "kind": "wordCounter", "unicodeVersion": "18.0.0", "words": ["café", "the"] },
    { "kind": "sparseScaler", "scales": { "array": "scales" } },
    {
      "kind": "logistic",
      "penalty": 3,
      "centerLogOdds": 0.5,
      "centers": { "array": "centers" },
      "slopes": { "array": "slopes" },
      "iterations": 4,
      "errorBound": 1E-09
    }
  ]
}
```

**Steps.** In version 1 there is one `wordCounter`, then one `sparseScaler` if the pipeline scales the counts, and then
one `logistic` or `positiveShare` step. The word counter has the fields and checks of
[a text pipeline](#the-fields-of-a-text-pipeline), and follows the same rules for a file from another version of
Unicode. The label rule, the scaler and the classifier have the fields and checks of
[a classifier](#the-fields-of-a-classifier).

**A chosen threshold.** After [choosing a threshold](machine-learning-api.md#choose-and-test-a-decision-threshold) on
documents, call `Save` on the selection. It writes the refitted pipeline with the chosen `labelRule` in the same
format, and the usual loader reads it. Saving the probability model itself keeps the rule of its plan.

**Columns.** The file holds no column numbers. The first word belongs to the first scale or weight, center and slope,
and so on. Words are compared and ordered by their UTF-16 code units, as in a text pipeline. The reader rejects a word
that is repeated or out of order, and any list of words or numbers whose length is not `features`.

**Settings of the word counter.** A caller cannot change how a document is split, so `kind` and `unicodeVersion` say all
that a prediction needs. `minDocuments` only decides which words and pairs are in the list, so the file leaves it out.

**Why a separate format.** Version 0.26.0 of `Axiotypic.MachineLearning` reads version 1 of `axiotypic.text-pipeline` and
of `axiotypic.binary-classifier`. New steps in either would have needed a new version. Version 0.26.0 could then have
read no new file of that format.

**Training data.** The file always says `none`, because it holds no document. It does hold the words, which can include
names. A scale or a slope can also describe one document, if no other document has that word.

**What cannot be saved.** The rules are those of a classifier, but here a `positiveShare` model needs no scaler.

**Loading.** `TextPipeline.LoadClassifier<TModel>` reads a file with or without a scaler. The other methods fail with
`UnknownFormat`.

## The fields of a classifier for several classes

MachineLearning also owns `axiotypic.multiclass-classifier`, for a
[classifier for several classes](machine-learning-api.md#classifiers-for-several-classes). Version 1 has the same three
fields as a pipeline, `features`, `elementType` and `steps`, and two others, `classes` and `tieRule`. All fields are
always present, except the two optional ones of `standardizer`.

```json
{
  "format": "axiotypic.multiclass-classifier",
  "version": 1,
  "features": 2,
  "elementType": "float64",
  "classes": ["below", "expected", "above"],
  "tieRule": "firstDeclared",
  "steps": [
    { "kind": "standardizer", "means": { "array": "means" }, "scales": { "array": "scales" } },
    {
      "kind": "multinomialLogistic",
      "penalty": 3,
      "centerScores": { "array": "centerScores" },
      "centers": { "array": "centers" },
      "slopes": { "array": "slopes" },
      "iterations": 4,
      "errorBound": 1E-09
    }
  ]
}
```

**Classes.** `classes` lists the labels in the order that the caller declared. The columns of the probabilities have this
order, and so does every array with a value per class. The reader never sorts the labels.

**Tie rule.** A row gets the class with the largest probability. `firstDeclared` says that the first of several equal ones
in `classes` wins. It is the only rule, but the file names it. A reader then knows which class a tie gives, and another
rule would need another word.

**Steps.** There is one `multinomialLogistic` step alone, or a `standardizer`, as in
[a pipeline](#the-fields-of-a-pipeline), and then one of these:

| Step | Fields |
| --- | --- |
| `multinomialLogistic` | `penalty`, `iterations` and `errorBound`, as the model reports them. The three arrays give the scores. |
| `classShares` | `shares`, the probability of each class for every row |

**Scores.** The score of a class starts from its value in `centerScores`. For each feature it adds the feature minus its
value in `centers`, times the slope of the class for the feature. `slopes` has the shape `[classes, features]`, so the
slopes of the first class come first. The probabilities are proportional to the exponentials of the scores. The
intercepts that the model reports are the scores of a row of zeros, rounded. The reader calculates them again with exact
sums, so they are not in the file.

**Why a separate format.** Version 0.27.0 of `Axiotypic.MachineLearning` reads version 1 of
`axiotypic.binary-classifier`. That format has two numbers as labels and a threshold, which do not fit three classes. A
new version of it could not have been read by version 0.27.0, even for two labels.

**Checks.** There are at least two labels, none is blank and no two are the same. They match by their exact characters,
as in the [declared classes](machine-learning-api.md#classifiers-for-several-classes). A repeated label gives
`RepeatedKey`. The message names its position and not the label, because a label can be a name. An array with
another number of classes or features gives `DimensionMismatch`. Every number is finite, and no intercept can be too large
for a `float64`. The penalty is positive, and `iterations` and `errorBound` are not negative. Each share is from 0 to 1,
and they add up to 1 within 10⁻⁶. The limit on [columns in a design](#limits) does not apply.

**Training data.** The file always says `none`. The means, scales and slopes still come from the training rows. They can
describe one row, if no other row has a value in that column.

**What cannot be saved.** An application's own model and a pipeline inside a pipeline fail with `UnknownStep` before the
first byte. A label with half of a Unicode character fails with `InvalidText`. A `classShares` model has no method to
save it alone.

**Loading.** `Pipeline.LoadMulticlassClassifier<TModel>` reads a file with a standardizer, and
`MultinomialLogisticClassificationModel.Load` reads one with a model alone. Each fails with `UnsupportedContent` for the
other kind, and the message names the right method.

## The fields of a text classifier for several classes

MachineLearning also owns `axiotypic.text-multiclass-classifier`, for a classifier for several classes that takes
documents. It has the same five fields as [a classifier for several classes](#the-fields-of-a-classifier-for-several-classes),
and `features` is the number of words. All fields are always present.

```json
{
  "format": "axiotypic.text-multiclass-classifier",
  "version": 1,
  "features": 2,
  "elementType": "float64",
  "classes": ["billing", "delivery", "returns"],
  "tieRule": "firstDeclared",
  "steps": [
    { "kind": "wordCounter", "unicodeVersion": "18.0.0", "words": ["café", "the"] },
    { "kind": "sparseScaler", "scales": { "array": "scales" } },
    {
      "kind": "multinomialLogistic",
      "penalty": 3,
      "centerScores": { "array": "centerScores" },
      "centers": { "array": "centers" },
      "slopes": { "array": "slopes" },
      "iterations": 4,
      "errorBound": 1E-09
    }
  ]
}
```

**Steps.** There is one `wordCounter` or `wordAndPairCounter`, then perhaps one `sparseScaler` or one `wordWeighter`, and
then one `multinomialLogistic` step. The first has the fields and checks of
[a text pipeline](#the-fields-of-a-text-pipeline), with its rules for [pairs of words](#pairs-of-words) and for a file from
another version of Unicode. [Word weights](#word-weights) are also the same. The classes, the tie rule and the last step
have the fields and checks of a classifier for several classes.

**One version.** The two older formats for documents gained pairs and weights in versions 2 and 3. No library reads this
format without them, so version 1 has both.

**Why a separate format.** The label rule of `axiotypic.text-classifier` has two numbers and a threshold. The format
`axiotypic.multiclass-classifier` takes numbers and not text. New steps in either would have needed a new version.

**Training data.** The file always says `none`, because it holds no document. It does hold the words and the labels, which
can include names. A scale, a weight or a slope can also describe one document, if no other document has that word.

**What cannot be saved.** An application's own model and a pipeline inside a pipeline fail with `UnknownStep` before the
first byte. A label with half of a Unicode character fails with `InvalidText`.

**Loading.** `TextPipeline.LoadMulticlassClassifier<TModel>` reads every file of this format. The other methods fail with
`UnknownFormat`.

## The fields of clusters

MachineLearning also owns `axiotypic.clusters`, for the centers of [k-means clusters](machine-learning-api.md#k-means).
[Principal components](machine-learning-api.md#principal-components) can come before them. Version 1 has the same three
fields as a pipeline, `features`, `elementType` and `steps`. All fields are always present.

```json
{
  "format": "axiotypic.clusters",
  "version": 1,
  "features": 3,
  "elementType": "float64",
  "steps": [
    {
      "kind": "principalComponents",
      "components": 2,
      "rank": 3,
      "totalVariance": 5.5,
      "means": { "array": "means" },
      "meanRemainders": { "array": "meanRemainders" },
      "axes": { "array": "axes" },
      "variances": { "array": "variances" }
    },
    {
      "kind": "kMeans",
      "clusters": 4,
      "sumOfSquaredDistances": 1.5,
      "iterations": 7,
      "centers": { "array": "centers" }
    }
  ]
}
```

**Steps.** There is one `kMeans` step alone, or one `principalComponents` step and then one `kMeans` step.

| Step | Fields |
| --- | --- |
| `principalComponents` | `means`, `meanRemainders` and `axes` give the components. `components` is their number. `rank`, `totalVariance` and `variances` are as the model reports them. |
| `kMeans` | `centers` gives the clusters. `clusters` is their number. `sumOfSquaredDistances` and `iterations` are as the model reports them. |

**Projection.** `axes` has one row per component and one column per feature, so its shape is `[2, 3]` here. To get
component `k` of a new row, subtract `means` and `meanRemainders` from the row. Then multiply each difference by the entry
of axis `k` for that feature, and add the products. `meanRemainders` is the part of each mean that rounding lost. The
features must have the same order as in training. The order of the additions depends on the processor, so the last digits
of a component can too.

**Clusters.** `centers` has one row per cluster. It has one column per component after a projection, so its shape is
`[4, 2]` here, and one column per feature without one. The row of a center is the number of its cluster, from 0. A new
row gets the number of the center with the smallest squared distance. If several distances are equal, the lowest number
wins. Another reader must calculate each distance in `float64` in these steps to give the same number to every row:

1. For each column in order, subtract the center from the row and square the difference.
2. With fewer than 16 columns, add the squares in order. With 16 or more, start four totals, and leave out the columns
   after the last multiple of four. Add the square of column `j`, from 0, to total `j` mod 4. Then add total 2 to total
   0, total 3 to total 1, and the second of these sums to the first. Add the squares of the other columns to it in order.
3. If the result is infinite or at most 10⁻²⁹⁰, replace it. Take the largest absolute difference `s`. If `s` is 0 or
   infinite, it is the result. Otherwise divide each difference by `s`, square it, and add the squares in order. Multiply
   the sum by `s`, and then by `s` again.

Round after every operation, and do not fuse a multiplication with an addition. Rounding can decide between two centers
that are equally close. For example, the squared distance from a row of zeros to `(1, 1, 1, 2²⁷)` and to `(2²⁷, 1, 1, 1)`
is 2⁵⁴ + 3. The steps give 2⁵⁴ + 4 for the first and 2⁵⁴ for the second, so the second wins. The steps and the rule for
ties are part of the `kind`, so no field repeats them. Another rule would need another `kind` or a new version.

**Why a separate format.** The steps of a pipeline end in a model that predicts a number, and these files give cluster
numbers. New steps in `axiotypic.pipeline` would also have needed a new version. Version 0.27.0 of
`Axiotypic.MachineLearning` could then have read no new file of a regression pipeline. The existing formats do not change.

**Checks.** Every number is finite. The numbers of features, components, clusters and iterations are at least 1. `rank`
is from `components` to `features`. The variances are positive and do not increase, and `totalVariance` is at least
their sum. The squares of each axis add up to 1, within 10⁻⁶. `sumOfSquaredDistances` is not negative. The reader does
not check that the axes are at right angles to each other, or that the reported sums fit the centers. A changed file can
therefore report values that no fit would give.

**Training data.** The file always says `none`, because it holds no list of rows and no cluster number of a training
row. The means, axes and centers still come from the rows. Each center is the mean of the rows that its cluster had
before the last iteration. If that was one row, or several equal rows, the center is that row, or its components. The
last iteration can then move rows, so the sizes of the clusters at the end do not rule this out. If the components keep
all the variance, the means and axes turn those back into the row. Do not share such a file if no single row may be
known.

**What cannot be saved.** The file has no names for the columns or the clusters. It cannot continue a fit, because it has
neither the rows nor the settings, such as the seed and the tolerance. Principal components have no file of their own.

**Loading.** `FittedKMeansPipeline.Load` reads a file with a projection, and `KMeansModel.Load` one without. Each fails
with `UnsupportedContent` for the other kind, and the message names the right method.

## The fields of boosted trees

MachineLearning also owns `axiotypic.boosted-trees`, for a sequence of regression trees.
`Axiotypic.MachineLearning.Trees` writes it. A prediction starts at `start` and adds the value of the leaf that a row
reaches in each tree, in order. There are three versions, and the library reads them all:

| Version | The library writes it for |
| --- | --- |
| 1 | A regression model in which every feature is a number |
| 2 | A regression model with [columns of categories](#columns-of-categories) |
| 3 | A [classifier for two labels](#boosted-trees-for-two-labels), with or without such columns |

This regression model has two trees and six nodes:

```json
{
  "format": "axiotypic.boosted-trees",
  "version": 1,
  "features": 2,
  "nodes": 6,
  "trees": 2,
  "start": 5,
  "gains": { "array": "gains" },
  "roots": { "array": "roots" },
  "numbers": { "array": "numbers" },
  "children": { "array": "children" },
  "columns": { "array": "columns" },
  "missingLeft": { "array": "missingLeft" }
}
```

`gains` has one value per feature and `roots` has one per tree. The other arrays have one value per node.

| Array | Type | Meaning |
| --- | --- | --- |
| `gains` | `float64` | The total gain of the splits on each feature. It can be infinite if a `float64` cannot hold it. |
| `roots` | `int32` | The position of the first node of each tree |
| `numbers` | `float64` | For a split, the largest value that goes left. For a leaf, what it adds to a prediction, with the learning rate included. |
| `children` | `int32` | For a split, the position of its left child. The right child is the next node. For a leaf, 0. |
| `columns` | `int32` | For a split, the position of its feature. For a leaf, 0. |
| `missingLeft` | `bool` | For a split, whether a missing value goes left. For a leaf, false. |

A model without trees has `nodes` and `trees` of 0. It leaves out the last five arrays, because an array cannot be
empty.

**Checks.** `start` and `numbers` are finite, and no gain is negative or NaN. The first tree starts at node 0, and
each later one starts after the one before. A child comes after its parent and in the same tree, so every prediction
ends. Each node has exactly one parent, except the first of each tree.

**Training data.** The file says `derived`, or `none` for a model without trees. The numbers of the splits are the edges
of bins, and come from the training rows: each is halfway between two values of a feature, equals one, or is the next
`float64` below one. If the split only separates missing values from the others, the number is the largest finite
`float64`. A leaf with one row can reveal its target. For regression, `start` is the mean or the median of the training
targets.

**What is left out.** The file does not hold the settings of the fit, the row counts of the leaves, or the scores and
rows of early stopping. A loaded model can predict but not continue training.

### Columns of categories

A column can hold [categories](../learning/src/Axiotypic.MachineLearning.Trees/README.md#split-on-categories), which the
caller gives as whole numbers. The file lists each of these columns in `categories`. Version 2 always has this field, and
version 3 leaves it out if every feature is a number. There is at least one column in the list:

```json
"categories": [
  { "column": 0, "type": "int32", "comparer": "default", "keys": [3, 7, 40] }
]
```

| Field | Meaning |
| --- | --- |
| `column` | The position of the feature. The columns are in increasing order. |
| `type`, `comparer` | Always `int32` and `default`, under the [rules for category keys](#category-keys-and-comparers) |
| `keys` | The categories of the training rows, from 0 to 2,147,483,647 and in increasing order. The list is empty if every training value was missing. |
| `kept` | Only for more than 254 keys. The positions in `keys` of the 254 that the model tells apart, in increasing order. The others are pooled: they are known, but count as missing. |

A split on such a column has no cut, so its value in `numbers` is 0. The array `keysLeft` says where the categories go
instead. It has the type `bool`. For each of these splits, in the order of the nodes, it has one value for each key that
the model tells apart, in the order of `keys`. True means that the key goes left. A missing, pooled or new category
follows `missingLeft`. The file leaves out `keysLeft` if no tree splits on categories.

The first split of a model with the column above could have the values true, false and true. It sends 3 and 40 to the
left, and 7 to the right.

**Checks.** Each column is a feature, and no column or key occurs twice. The length of `keysLeft` follows from the
splits and their columns, so a split cannot name a category that the file does not list. A column without keys has no
split.

**Training data.** Categories alone do not change the value, because [category keys](#training-data) count as results.
They can still identify people or places. The file has the numbers of the categories, not their names. Keep the list of
names with the file.

**Size.** The keys are in the manifest, so the limit of 16 MiB allows more than a million of them. A model with more
needs a higher limit.

### Boosted trees for two labels

A classifier has all the fields above and one more, `labelRule`, after `start`. It is the same object as in
[a classifier](#the-fields-of-a-classifier):

```json
"start": -1.25,
"labelRule": { "positiveLabel": 2, "negativeLabel": 7, "threshold": 0.3, "tieIsPositive": false }
```

**Meaning.** `start` is the log odds of `positiveLabel` before any tree. The value of a leaf is a change in the log odds,
with the learning rate included. For each row, `start` plus the value of one leaf from each tree gives the final log odds
f. The probability of `positiveLabel` is 1 / (1 + exp(−f)), and the label rule turns that into a label. The gains are
those of the approximation to the log loss that chose the splits.

**Checks.** The labels are finite and differ, and the threshold is from 0 to 1. The reader checks the trees and the
categories as in a regression model.

**Training data.** The value follows the same rule. `start` is the log odds of the positive share of the training weight.
A leaf with few rows can reveal their labels.

**A chosen threshold.** After [choosing a threshold](machine-learning-api.md#choose-and-test-a-decision-threshold), call
`Save` on the selection. It writes the refitted trees with the chosen rule. Saving the model itself keeps the rule of
the plan.

**Loading.** `BoostedTreesRegressionModel.Load` reads versions 1 and 2, and `BoostedTreesClassificationModel.Load` reads
version 3. Each fails with `UnsupportedContent` for the other kind, and the message names the right method.

## The fields of a posterior

Bayesian owns `axiotypic.posterior`. One format holds every kind of draws. Version 2 adds the transform `scaledLogit`
with its bounds, an array of transforms for a block whose columns differ, and the settings of an approximate curve.
Version 3 adds `responses`. Version 4 adds `stickBreaking` for proportions. Version 5 adds one-sided bounds, separate
transforms for elements without a design schema, the log likelihood kind `censored`, the field `withoutTrials` of a log
likelihood, the groups of the rows and columns of a table or of the categories of proportions, the design of calculated
coefficients, and the `tuning` of the sampler.

The library writes version 5 and reads versions 1 to 5. Package version 0.23.0 reads only version 1.
Versions 0.24.0 and 0.25.0 read versions 1 and 2. Versions 0.26.0 and 0.27.0 read versions 1 to 3.

| Field | Content |
| --- | --- |
| `kind` | `prior`, `posterior`, `updated`, `resampled` or `imported` |
| `chains`, `draws` | The number of chains, and the number of draws in each |
| `seed` | The seed of the first draws. A later step uses the same seed with its own update number, unless the caller gives another. |
| `randomStreams` | `philox4x64-10-v1`, the [scheme](../bayesian/Sampling.md#random-streams) that turns a seed into random numbers |
| `moveCount` | How often each draw has moved, over all updates |
| `schemas` | Optional. Each item is an `axiotypic.design-schema`, and holds either columns or one set of groups. |
| `dimensions` | Optional. The named dimensions of the parameters and variables. |
| `parameters` | Every parameter of the model, in order, even one that the caller did not keep. For draws that began with an import, only the parameters that a later update added. Absent if there are none. |
| `variables` | The draws of each variable that the caller kept |
| `responses` | From version 3. The [likelihood of each response](#the-likelihood-of-each-response) that the original fit observed. Absent if it observed none, and for draws that began with the prior or an import. |
| `logLikelihoods` | Optional, and only for `posterior`. The log likelihoods that the caller added for LOO and WAIC. |

This small fit has one positive parameter and one response:

```json
{
  "format": "axiotypic.posterior",
  "version": 5,
  "kind": "posterior",
  "chains": 4,
  "draws": 1000,
  "seed": 42,
  "randomStreams": "philox4x64-10-v1",
  "moveCount": 0,
  "parameters": [{ "name": "scale", "length": 1, "transform": "log" }],
  "variables": [
    { "parameter": 0, "values": { "array": "values.0" }, "coordinates": { "array": "coordinates.0" } }
  ],
  "responses": [{ "name": "y", "distribution": "Normal" }],
  "sampler": {
    "method": "nuts",
    "warmup": 1000,
    "adaptMass": true,
    "targetAcceptance": 0.9,
    "maxDepth": 10,
    "maxEnergyIncrease": 1000,
    "logDensity": { "array": "sampler.logDensity" },
    "energy": { "array": "sampler.energy" },
    "meanAcceptance": { "array": "sampler.meanAcceptance" },
    "maximumEnergyIncrease": { "array": "sampler.maximumEnergyIncrease" },
    "depth": { "array": "sampler.depth" },
    "leapfrogSteps": { "array": "sampler.leapfrogSteps" },
    "termination": { "array": "sampler.termination" },
    "terminations": ["turning", "divergence", "maximumDepth"],
    "tuning": {
      "parameters": 1,
      "chains": [
        {
          "initialStepSize": 0.25, "stepSize": 0.6800278874487694, "massUpdates": 5, "meanAcceptance": 0.886586224416761,
          "divergences": 8, "maximumDepthHits": 0, "leapfrogSteps": 3452
        },
        {
          "initialStepSize": 0.5, "stepSize": 0.7961909040620881, "massUpdates": 5, "meanAcceptance": 0.88742511343858,
          "divergences": 7, "maximumDepthHits": 0, "leapfrogSteps": 3462
        },
        {
          "initialStepSize": 0.5, "stepSize": 0.6805553749793125, "massUpdates": 5, "meanAcceptance": 0.887580901355491,
          "divergences": 9, "maximumDepthHits": 0, "leapfrogSteps": 3360
        },
        {
          "initialStepSize": 0.25, "stepSize": 0.6630421843669778, "massUpdates": 5, "meanAcceptance": 0.886555300225534,
          "divergences": 7, "maximumDepthHits": 0, "leapfrogSteps": 3308
        }
      ],
      "inverseMass": { "array": "sampler.inverseMass" }
    }
  }
}
```

**Labels.** `schemas` and `dimensions` list each item once. Other parts refer to an item by its position in the list,
counted from 0. Two effects that use the same groups therefore still share them after a reload. Two dimensions can have
the same name and different labels or lengths, so tell them apart by position and not by name. If a parameter has both
a dimension and a schema, its labels are the columns of the schema.

| Item | Fields |
| --- | --- |
| Dimension | `name` and `length`. Optional: `schema`, the position of its groups, which allows none of the others; `elementNames`, a different name for each element, in order; `rowSchema` and `columnSchema`, the positions of the groups of the rows and the columns of a table, which need `elementNames` for its cells and allow neither `trainingRows` nor `curve`; `trainingRows`, which is `true` if there is one value for each training row; and `curve`, the [settings of an approximate curve](#the-settings-of-a-curve), which allows neither groups nor `trainingRows`. |
| Parameter | `name`, `length` and `transform`. The transform is `identity`, `log`, `logit`, `scaledLogit`, `stickBreaking`, `lowerLog`, `upperLog` or an array. The rules below give the bounds. Optional fields are `dimension`, `schema` for the columns of a design and `proportionGroups` for grouped proportions. |
| Variable that is a parameter | `parameter`, the position of the parameter, and `values`. Every transform except `identity` also requires `coordinates`, the values on the scale where the sampler works. |
| Variable that is a calculation | `name`, `length`, `values` and an optional `dimension`. A group effect also has `schema` and `column`, the design of its varying block and the position of the column that it multiplies. From version 5, coefficients that the model calculates have `schema` and no `column`. |
| Variable that was imported | `name`, `length`, `values` and `imported`, which is `true`. Nothing says whether it is a parameter or a calculation. If it has the coefficients of a curve, `curveBasis` gives the `center` and `halfWidth` of the interval of its basis functions. |

When transforms or bounds differ across elements, `transform` is an array with one entry per element in order.
Versions 2 to 4 require a design schema for such an array. For example,
`["identity", {"transform": "scaledLogit", "lower": 2, "upper": 5}]` describes a real intercept and a slope between
2 and 5. Use an object for an entry with explicit bounds and a name for any other entry. The block keeps coordinates
for every element. When all elements share a transform and bounds, put the transform name and any bounds on the
parameter itself.

**The design of calculated coefficients.** A model can sample standardized values and calculate the coefficients of a
design from them. The parameter with the standardized values has only the names of the columns. The calculation has
`schema`, the position of the design, and one value for each of its columns in order. Its dimension cannot have `schema`,
`rowSchema` or `columnSchema`. Version 4 and earlier cannot hold such a calculation, and a file of those versions needs
`column` with every `schema` of a calculation. Early builds of version 5 did not write this form or read it. None of them
was a stable release.

**Shape of the draws.** The arrays `values` and `coordinates` have the shape chains, draws, elements. The coordinates are
saved because the logarithm of a rounded value is not always the coordinate that produced it.

For `stickBreaking`, each set of K proportions has K − 1 coordinates. Each coordinate is the log odds of taking a
fraction of the remaining total. The required `dimension` describes the shares in category order. Each share is between
zero and one. The shares in each set must sum to one within 1e-12. This transform takes no bounds or design schema.

Only `stickBreaking` can have `proportionGroups`, the position of a schema with group keys and no design columns. With G
groups, the file lists all K shares of the first group, then all K shares of the second, and so on. Without
`proportionGroups`, use G = 1. The parameter's `length` and the last axis of `coordinates` both count G × (K − 1)
coordinates. The last axis of `values` has length G × K. With `proportionGroups`, the dimension cannot have a `schema`.

If the categories have groups too, `columnSchema` in the dimension gives the position of a schema with their K keys.
The element names only join the text of the keys, so they do not show the type of a key. No other parameter can have a
dimension with `columnSchema`, and none can have one with `rowSchema`.

A file without `columnSchema` has only the names of the categories. Version 4 has no such field, and early builds of
version 5 did not write it, even if the categories had keys. No stable release wrote either. These files still load. A
model whose categories have keys refuses them, because the file cannot show that the keys are the same.

Three transforms require explicit finite bounds. A value can round to a bound. A model that uses the draws for
prediction must have the same bounds.

| Transform | Required fields | Coordinate of x |
| --- | --- | --- |
| `scaledLogit` | `lower` and `upper`, with `lower` less than `upper` | Log odds of (x − lower)/(upper − lower) |
| `lowerLog` | Only `lower` | log(x − lower) |
| `upperLog` | Only `upper` | −log(upper − x) |

**Log likelihoods.** Each item has these fields:

| Field | Content |
| --- | --- |
| `name` | The name of the response. Each item has a different one. |
| `distribution` | The name of its distribution, only for display |
| `kind` | `probability`, `density` or, from version 5, `censored` |
| `length` | The number of observations or groups |
| `groups` | Optional. An `int32` array with the key of each group, if the values are totals for groups. |
| `values` | The log likelihoods, with the shape chains, draws, observations or groups |
| `withoutTrials` | Optional, from version 5, and only for `probability`. A `uint8` array with a 1 for each observation or group that has no trials at all, and a 0 for each other one. Absent if there is no 1. |

For `censored`, at least one measurement has a reported range. Each such row contributes a log probability and
each exact value contributes a log density. The file omits the reports and the limits for entry into the sample.

The standard error of a score leaves out the units that `withoutTrials` marks. Early builds of version 5 did not write
the field, and no stable release did. A file without it still loads, and its scores then count every unit.

**Diagnostics.** Each kind of diagnostics has its own part:

| Part | Fields | Present for |
| --- | --- | --- |
| `sampler` | The settings of the original run, and one item for each of its transitions. `termination` holds positions in the list `terminations`. | Draws that began with the sampler |
| `import` | What the file from another program said about the original run | Draws that began with an import |
| `update` | `number`, `originalDraws`, `inputDraws`, `outputDraws`, `seed` and `earlierWeightFailure`. The numbers of draws are for one chain. | `updated` and `resampled` |
| `weightCheck` | `effectiveSampleSize`, `maximumWeight`, `paretoK`, `threshold`, `smoothed` and `tiedMaximum`, for the weights of the last update | `updated`, `resampled`, and `imported` with weights |
| `resampling` | `seed`, `distinctAncestors`, and `ancestors`, the draw that each row came from | `resampled` |
| `moves` | The settings and results of the moves after a selection | `resampled`, if the draws moved |

In `sampler`, `method` is `nuts`. The other settings have these limits:

| Setting | Values |
| --- | --- |
| `warmup` | A whole number from 1 to the largest `int32` |
| `adaptMass` | `true` or `false` |
| `targetAcceptance` | A number above 0 and below 1. Neither end is allowed. |
| `initialStepSize` | A finite number whose half is above 0 in `float64`. Present only if the caller chose the first step size. |
| `maxDepth` | A whole number from 1 to 30 |
| `maxEnergyIncrease` | A finite number above 0 |

`terminations` lists at least one of the words `turning`, `divergence` and `maximumDepth`, each at most once and in any
order. `termination` holds positions in that list, counted from 0. For example, if the list is
`["divergence", "turning"]`, then 0 means a divergence.

The arrays in `sampler` have the shape chains, original draws. They describe the original run and never the new rows,
so their size can differ from `draws`. Each has one type and range:

| Array | Type | Values |
| --- | --- | --- |
| `logDensity` | `float64` | Finite |
| `energy` | `float64` | Finite, and no lower than minus the log density |
| `meanAcceptance` | `float64` | From 0 to 1 |
| `maximumEnergyIncrease` | `float64` | 0 or more. Infinity after a step that failed. |
| `depth` | `int32` | From 0 to `maxDepth` |
| `leapfrogSteps` | `int32` | 1 or more |
| `termination` | `uint8` | A position in `terminations`, counted from 0 |

At depth d, the sampler has completed d doublings in 2^d − 1 steps. Below `maxDepth`, it can attempt up to 2^d more
steps in a doubling that it discards. `leapfrogSteps` counts all attempts.

- `maximumDepth` requires all doublings up to `maxDepth`.
- `divergence` requires at least one extra step and occurs exactly when `maximumEnergyIncrease` exceeds `maxEnergyIncrease`.
- `turning` requires at least one complete doubling. A turn can occur at its end or after an even number of extra steps,
  when two parts of the next doubling meet.

`energy` is the kinetic energy of the selected state minus its log density. The file holds it because the kinetic energy
depends on the momentum, which is not saved. The diagnostics of estimates, such as R-hat, are not saved. The library
computes them again from the draws, and E-BFMI from the energies. The number of chains that could run at once is not
saved either, because it does not change the draws. After a reload, `MaxDegreeOfParallelism` has its default value.

**What warm-up learned.** `sampler` has the optional part `tuning` from version 5. An older file does not have it, and
neither does the file that a newer library makes from its draws.

| Field | Content |
| --- | --- |
| `parameters` | How many parameters the original fit had. They come first in the list, because an update adds its own after them. For the kind `posterior` this is all of them. |
| `chains` | One item for each chain, in order, with the fields below |
| `inverseMass` | The squared scale of each coordinate of those parameters: a `float64` array of positive numbers with the shape chains, coordinates |

| Field of a chain | Values |
| --- | --- |
| `initialStepSize`, `stepSize` | The first step size of warm-up, and the one that every retained transition used. Each has the limits of `initialStepSize` in the settings, and the first must equal that setting if it is present. |
| `massUpdates` | How often warm-up changed the scales. If `adaptMass` is `false` or `warmup` is below 20, this must be 0 and every inverse mass 1. Otherwise it is from 1 to `warmup`. |
| `meanAcceptance` | The average over the transitions of warm-up, from 0 to 1 |
| `divergences`, `maximumDepthHits` | How many of these transitions stopped for each reason. The sum is at most `warmup`. |
| `leapfrogSteps` | The total over warm-up, at least 1 for each transition and at most 2^`maxDepth` − 1. A transition that reached the maximum depth took all of them. |

**Imports.** `import` keeps what a file from another program says about the original run. It is present instead of
`sampler`, because such a file does not have the settings, the energies or the reasons to stop.

| Field | Content |
| --- | --- |
| `format` and `version` | `netmc` and 1. [Import a fit from NetMC](../bayesian/Move-from-NetMC.md#import-a-fit-from-netmc) describes this format. |
| `updates` | The number of updates before the import. The next one has the number after it. |
| `moves` | How often the last of those updates moved each draw, or 0. Above 0, each chain selected from its own draws, so R-hat can compare the chains. |
| `originalDraws` | The number of draws of the original run in each chain. `draws` can be a multiple of it, because an update can make several draws from each one. |

It also has six arrays with one item for each original draw. `logDensity`, `meanAcceptance`, `depth` and `leapfrogSteps`
have the types and ranges in the table above, but `depth` goes up to 31. `stepSize` holds `float64` values above 0.
`diverged` holds `uint8` values, 1 for a divergence and 0 for any other draw.

A file of kind `imported` has only imported variables. It has `weights` and `weightCheck` if the original file had
weights, and then `moves` is 0. The library calculates that check from the raw weights, because the original file has
none.

**Moves.** `moves` holds the settings and results of the moves after the last selection:

| Field | Content |
| --- | --- |
| `movesPerParticle` | How often each draw moved, from 1 |
| `stepSize` | The step size of the moves, a finite number whose half is above 0 in `float64` |
| `maxDepth` | The largest depth of a transition, from 1 to 30 |
| `transitions` | The number of transitions, which is `movesPerParticle` times the draws of all chains |
| `divergences`, `maximumDepthHits` | How many transitions diverged, and how many stopped at the largest depth |
| `meanAcceptance` | The average acceptance of the transitions, from 0 to 1 |
| `parentAcceptanceRate` | The share of accepted proposals for the fitted values, from 0 to 1. The proposal can be the same fitted draw. |
| `distinctParents` | How many different fitted draws the result uses, from 1 to the draws of all chains |
| `rejectedStarts`, `rejectedMass` | How many weighted draws had no finite log density to start from, from 0, and their share of the weight, from 0 to 1. The selection leaves them out. |

**Tuned moves.** `moves` has the optional part `tuning` if the call chose its own step size. A file without it holds moves
with a step size that the caller fixed.

| Field | Content |
| --- | --- |
| `succeeded` | Whether tuning found a step size that moves every new parameter, and the recorded sweeps moved at least three quarters of the draws of each chain |
| `transitions`, `divergences`, `meanAcceptance` | The discarded transitions, how many of them diverged, and their average acceptance |
| `distinctStarts` | How many different draws the tuning started from, from 1 to 8 |
| `newParameters` | How many parameters the update added. They are the last ones in `parameters`. If `sampler` has `tuning`, they cannot include a parameter that its `parameters` counts. |
| `scales` | An array with one positive scale for each element of the new parameters, in order |

The text of `Warning` is not saved, because the library makes it from `succeeded` and `distinctStarts`.

**Weights and sources.** These parts let a later update continue in the same way:

- **`weights`** is present for `updated`, and for `imported` with weights. `rawLogWeights` holds the log weights before
  smoothing. Summaries use the saved `normalized` weights. Each must be between 0 and 1, inclusive, and their sum must
  be within 10⁻⁶ of 1. A raw log weight of minus infinity requires a normalized weight of zero.
- **`sources`** is present for `resampled`, and for `updated` after a selection. Original draws with the same number
  descend from one source. The numbers count up from 0 in the order of first use.
- **`separateChains`** is optional, and `true` if no source has draws in two chains because each chain was selected and
  moved from its own draws. R-hat then has a meaning. The next moves also stay inside the chains. `import.moves` says
  the same about a selection that NetMC made, and this field about every later one. The reader rejects `true` for one
  chain, for two chains that share a source and for an ancestor from another chain. It also rejects `true` if `rowIds`
  is present, or if `moveCount` shows no moves after any import, because the last selection then had no moves.
- **`rowIds`** gives rows the same number if they are copies of one row. It is absent after a move, which makes
  new rows.

**Checks.** The reader compares every size, position, name and range. It rejects a part that the kind does not use and a
label that nothing uses. It also rejects a history that contradicts itself. Draws that moved after any import, or that
carry an earlier failed check, need `sources`. Updated draws with several chains need `sampler` or `import`, because
draws from the prior have one chain. The first update starts from the original draws, so nothing before it can add rows,
select them or fail a check. The first update after an import can start from more rows, if NetMC had already updated the
draws. If it also moved them, each row counts as an original draw, because nothing says which rows are copies. Copies of
one ancestor have the same row number, and copies of one row have the same source. `distinctAncestors` is the number of
different row numbers. After a move, only its upper limit is checked. `threshold` must fit the number of sources. A
transition ends with `divergence` exactly when its energy increase is above `maxEnergyIncrease`. In `moves`, the sum of
`divergences` and `maximumDepthHits` cannot exceed `transitions`, since each move stops for only one reason.
`paretoK` is NaN exactly when `tiedMaximum` is true. A draw with a raw log weight of minus infinity can hold NaN because
a later parameter has no value there. Any other draw must be finite. The reader does not check that `values` agree with
`coordinates`, or that `rawLogWeights`, `normalized` and `weightCheck` agree with each other. It also accepts a log
likelihood above 0 for the kind `probability`, and does not compare `logLikelihoods` with `responses`.

**What the file leaves out:**

- **The draws before an update.** The file holds only the updated draws. `OriginalFit` is null after a reload, and `Sampler`
  still gives the settings and transitions of the original run.
- **The model.** The priors, the formulas and the data are not saved. `responses` names each likelihood but does not hold
  it. See [Save and reload draws](../bayesian/Saved-draws.md) for what works without them.
- **The responses.** LOO and WAIC work after a reload only if the caller added `logLikelihoods`. Otherwise they fail with
  `TrainingDataRequired`. A comparison of two models checks that they have the same responses, so it always fails that
  way for a reloaded score.

**Training data.** A file says `derived` if it holds the value of a latent curve at each training point or
`logLikelihoods`, and `none` otherwise. It also says `derived` if it holds an imported variable, because the original
file does not say what the variable is. A reader who knows the model can often work out a response from its log
likelihoods. The coefficients of an approximate curve do not count, because they do not give the training points. Its
interval can still show roughly where they are, if the caller chose it from the data. The library cannot tell what an
application's own calculation holds. If a calculation has one value for each training row, leave it out with `Keep`
before saving. Draws from the prior have no `Keep`, so leave the calculation out of the model that makes them.

### The likelihood of each response

`responses` lets the library refuse draws that came from another kind of likelihood. A logistic and a Poisson regression
can have the same parameters, so nothing else in the file tells them apart. The list has one item for each response that
the original fit observed, in the order of the model:

| Field | Content |
| --- | --- |
| `name` | The name of the response. Each item has a different one. |
| `distribution` | The name of its distribution, such as `Binomial`, or the name that the caller gave to a custom one. Absent if the model supplied the log likelihoods itself, with `ObserveLogLikelihoods`. |
| `link` | Only for a regression: `identity`, `logit` or `log`. A likelihood that the caller writes by hand has none. |
| `offset` | Only for a regression with an offset: `fixed`, or `logExposure` for the logarithm of an exposure |

```json
"responses": [
  { "name": "visits", "distribution": "Poisson", "link": "log", "offset": "logExposure" },
  { "name": "returns", "distribution": "Binomial" },
  { "name": "first" }
]
```

`link` needs `distribution`, and `offset` needs `link`. The list always describes the original fit. `Keep`, `Resample`,
moves and updates do not change it, and it leaves out the responses that an update adds. A file of version 1 or 2 has no
list, and saving its draws again does not add one.

When a model is declared again, the library compares each response that the model and the file both have. The
distributions must be the same. So must the link and the kind of offset, if both have a link.

**What it cannot catch.** The list does not hold the formula, the priors, the data or the values of an offset. A response
with another name counts as another response. Two custom distributions with the same name count as the same one, and one
with a new name counts as another. The library does not compare a response that the model declares only for new rows, with
`Outcome`.

### The settings of a curve

An approximate curve is a sum of sine waves on an interval, each times a coefficient. The same coefficients on another
interval give another curve. The dimension of the coefficients therefore has a `curve` with these fields, all required:

| Field | Content |
| --- | --- |
| `center`, `halfWidth` | The interval, which reaches from `center` − `halfWidth` to `center` + `halfWidth`. Both ends must be finite and differ from the center. |
| `kernel` | `squaredExponential`, the only kernel in this version |
| `holdsCoefficients` | `true` if the values are the coefficients. `false` for the standard normal values that the model multiplies by a weight for each function, and for any other values that share their functions. |

The length of the dimension is the number of functions. Element j, counted from 1, belongs to the function
φⱼ(x) = sin(πj (x − `center` + `halfWidth`) / (2 `halfWidth`)) / √`halfWidth`, so the slowest wave comes first. The curve
at x is the sum of the coefficients times φⱼ(x). It needs neither the length scale nor the variance.

A parameter cannot have a dimension with `holdsCoefficients` set to `true`, because a model calculates the coefficients
and never samples them. Such a file fails with `InvalidValue`.

A model that is declared again must have the same interval and number of functions. It also calculates the coefficients
again and compares them with the file, because a changed formula for the length scale or the variance gives other
coefficients. The largest difference in a draw can be one millionth of its largest coefficient.

## The fields of an item bank

ItemResponse owns `axiotypic.item-bank`. It lists test items with their values, and gives the curve of ability that a
score starts from. A program needs nothing else to score people. This bank has three items:

```json
{
  "format": "axiotypic.item-bank",
  "version": 1,
  "model": "twoParameterLogistic",
  "items": ["ball", "dog", "milk"],
  "discrimination": { "array": "discrimination" },
  "difficulty": { "array": "difficulty" },
  "prior": { "kind": "normal", "mean": 0.5, "standardDeviation": 1.25 }
}
```

| Field | Content |
| --- | --- |
| `model` | How the values give the chance of a yes. Version 1 has one word, `twoParameterLogistic`: the log odds of a yes are discrimination × (ability − difficulty). The bank of a Rasch fit has this word too, and all its items have the same discrimination. |
| `items` | The names of the items, in order |
| `discrimination`, `difficulty` | A `float64` value for each item |
| `prior` | The curve of ability that a score starts from |

The `kind` of the prior is one of these:

| Kind | Other fields |
| --- | --- |
| `normal` | `mean` and `standardDeviation` |
| `mixture` | `curves`, a list of at least two normal curves. Each has a `weight`, a `logWeight`, a `mean` and a `standardDeviation`. |
| `bentNormal` | `tilt`, `split`, `center` and `scale`. Only a fit with an estimated shape makes this kind. |

**An estimated shape.** The logarithm of the density at z is −z² / 2 + `tilt` · tanh(z) + `split` · log(cosh(z)), plus a
constant that makes the area 1. The ability at z is `center` + `scale` · z.

**Some numbers follow from others.** `logWeight` is the natural logarithm of `weight`. `center` and `scale` are the
numbers that give ability a mean of 0 and a standard deviation of 1. The file holds them because a score reads them. If
the reader worked them out again, another processor or version of .NET could round them in another way. The file also
needs `logWeight` for a very small weight, which a `float64` rounds to 0.

**Checks.** There is at least one item, and no name is empty or repeated. Each discrimination is from 0.001 to 100, and
each difficulty from −1,000 to 1,000. The mean of each normal curve is from −1,000 to 1,000, and its standard deviation
from 0.01 to 10. `tilt` is from −10 to 10, and `split` from −10 to 6. Three more checks allow for rounding:

- The weights add up to 1, within 10⁻⁹.
- `center` and `scale` are what `tilt` and `split` give, within 10⁻⁹.
- The exponential of each `logWeight` is its `weight`, within 10⁻⁹ of the weight. A score uses only `logWeight`, so a
  small weight needs a small difference. Below about 2 × 10⁻³⁰⁸ a `float64` has fewer digits, and there a difference of
  four of its smallest steps is also allowed. If `weight` is 0, the reader can only check that `logWeight` is below about
  −743.

**Training data.** The file says `none`. It has no answers and no names of people. The names of the items can still say
something about the people who were asked.

**What is left out.** The file does not say how certain the values are or where they came from.
[The file of a fit](#the-fields-of-an-item-response-fit) does.

## The fields of an item response fit

ItemResponse also owns `axiotypic.item-response-fit`, which holds everything that a fit reports. It embeds an item bank,
with a format and a version of its own. This is a Rasch fit to 50 people, which could not place one of the items:

```json
{
  "format": "axiotypic.item-response-fit",
  "version": 1,
  "model": "rasch",
  "shape": "normal",
  "people": 50,
  "nodes": 61,
  "linkedSets": 1,
  "logLikelihood": -88.25,
  "bank": {
    "format": "axiotypic.item-bank",
    "version": 1,
    "model": "twoParameterLogistic",
    "items": ["ball", "dog", "milk"],
    "discrimination": { "array": "bank.discrimination" },
    "difficulty": { "array": "bank.difficulty" },
    "prior": { "kind": "normal", "mean": 0, "standardDeviation": 1 }
  },
  "discriminationErrors": { "array": "discriminationErrors" },
  "difficultyErrors": { "array": "difficultyErrors" },
  "answers": { "array": "answers" },
  "yesAnswers": { "array": "yesAnswers" },
  "unresolved": [{ "name": "rare", "reason": "tooFewAnswers", "answers": 40, "yesAnswers": 2 }]
}
```

| Field | Content |
| --- | --- |
| `model` | What the fit assumed about the items: `rasch` or `twoParameter` |
| `shape` | `normal`, or `estimated` if the fit estimated the shape of ability |
| `people` | The number of people who answered at least one item of the bank |
| `nodes` | The number of abilities that the fit added over |
| `linkedSets` | The number of sets of items that no person links |
| `logLikelihood` | The natural logarithm of the likelihood |
| `bank` | [The items, their values and the prior](#the-fields-of-an-item-bank) |
| `discriminationErrors`, `difficultyErrors` | The standard errors, only if the fit gives them. A `float64` value for each item of the bank. |
| `answers`, `yesAnswers` | How many people answered each item of the bank, and how many said yes, as `int32` values |
| `groups` | Only for a fit with groups. The `name`, `people`, `mean` and `standardDeviation` of each. |
| `unresolved` | Only if the fit set items aside. The `name`, `reason`, `answers` and `yesAnswers` of each. |

The reason is `tooFewAnswers`, `unlimitedDiscrimination`, `flatLikelihood` or `noPositiveDiscrimination`.

**Checks.** The bank has at least two items for `rasch` and three for `twoParameter`. In a Rasch fit, all its items have
the same discrimination. No item is in both the bank and `unresolved`. The people of the groups add up to `people`. The
prior is the one that the shape and the groups give: a `bentNormal` for an estimated shape, a mixture of the groups if
there are several, and otherwise a normal curve with a mean of 0 and a standard deviation of 1. If there are several
groups, ability has a mean of 0 and a standard deviation of 1 over everyone, within 10⁻⁹. A fit with an estimated shape
has no groups. Each item of the bank has at least one answer and at most one from each person, and no item has more yes
answers than answers.

A fit with one normal curve has both kinds of errors, which are finite and not negative. A fit with an estimated shape or
with several groups has neither. In a Rasch fit, the errors of the discriminations are all the same.

**Training data.** The file says `none`. It has no answers and no names of people. That does not make it anonymous. The
mean of a small group says something about the few people in it. If only one person answered an item, the item is in
`unresolved` and its `yesAnswers` gives that answer.

**What is left out.** The file does not say who was in which group. A loaded fit cannot be fitted again without the
answers.

**Loading.** `ItemFit.Load` reads this file, and `ItemBank.Load` fails with `UnknownFormat`. For a program that only
scores people, save the `Bank` of the fit to a file of its own.

## The fields of an analysis plan

`axiotypic.analysis-plan` holds a question that several studies answer. People write a plan, review it and compare its
versions, and it has no arrays. The file is therefore one JSON object in UTF-8, with no container and no checksum.
Modeling owns the format. `Save` indents the text by two spaces and ends each line with a line feed.

```json
{
  "format": "axiotypic.analysis-plan",
  "version": 2,
  "id": "task-success-v1",
  "response": {
    "family": "binomial",
    "link": "logit",
    "successes": { "name": "successes", "type": "int32" },
    "trials": { "name": "trials", "type": "int32" }
  },
  "intercept": true,
  "inputs": [
    { "name": "age", "kind": "continuous", "type": "float64", "center": 10, "divisor": 1 },
    { "name": "group", "kind": "categorical", "type": "string", "comparer": "ordinal",
      "keys": ["A", "B", "C"], "coding": "treatment", "reference": 0 }
  ],
  "terms": [["age"], ["group"], ["age", "group"]],
  "units": [{ "column": "age", "unit": "year" }],
  "sample": { "key": "cell", "grid": { "group": "group", "value": "age", "trials": "trials" } },
  "estimands": [
    {
      "id": "B-A-at-12",
      "kind": "logOddsRatio",
      "first": { "age": 12, "group": "B" },
      "second": { "age": 12, "group": "A" },
      "allowExtrapolation": false
    }
  ],
  "methods": [
    {
      "id": "wald",
      "kind": "wald-logit",
      "version": 1,
      "estimands": ["B-A-at-12"],
      "settings": { "level": 0.95, "maxIterations": 50, "tolerance": 1e-9 }
    },
    {
      "id": "nuts",
      "kind": "nuts-logit",
      "version": 1,
      "estimands": ["B-A-at-12"],
      "settings": { "chains": 4, "draws": 2000, "warmup": 1000 },
      "streams": { "scheme": "philox4x64-10-v1", "operation": "bayesianFit", "count": 4 }
    }
  ]
}
```

| Field | Content |
| --- | --- |
| `id` | The name of the plan |
| `response` | The family, the link, and the name and type of the two columns of counts. The only choice so far is `binomial` with `logit`. |
| `intercept`, `inputs` | As in a design schema, with one addition. `center` can be `"mean"` and `divisor` can be `"sampleStandardDeviation"`, which each study then learns from its own rows. Keys use default or ordinal equality. |
| `terms` | The terms in the order of the columns. Each has the name of one input, or of two for an interaction. Every input has a term of its own, and those terms are in the order of `inputs`. |
| `units` | The unit of each numeric input that has one, in ordinal order of the columns when saved |
| `sample` | Optional. `key` is the column that identifies a row. `grid` is optional and names the columns of a planned grid. |
| `estimands` | The `kind` is `logOddsRatio`, which is the log odds of `first` minus those of `second`. Each profile gives a value to every input. |
| `methods` | From version 2. `kind` and its `version` say which method it is. `estimands` names the quantities that it reports. `settings` gives each setting a number, text, `true` or `false`. |
| `code` | Version 4 only, and only for a method with code of its own. It has the `source`, the `revision` and the `entryPoint` of the code. |
| `population` | From version 3. A reference grid with its own `id`, `source`, trial `unit`, `prediction`, `allowExtrapolation` and ordered `cells`. |
| `streams` | Only for a method that draws random numbers. The seed of a request then gives it the jobs from 0 to `count` minus 1, in run 0 of the `operation`. It is the text `"unknown"` if the plan cannot say which numbers the method draws. |

- **The reader accepts all four versions.** If any method has `code`, the writer uses version 4. Otherwise it uses
  version 3 for a plan with a `population` and version 2 for a plan without one. Version 1 has no methods, and the
  writer no longer uses it. Version 3 must have a `population`. In version 4 at least one method must have `code`, and
  the `population` is optional.
- **A plan names code and does not hold it.** The reader checks that all three texts of `code` are there, and it opens
  nothing. It refuses a `source` that is a web address with a user name or a password.
- **The population fixes the quantity across studies.** Each cell has a `profile` in the plan's input units, a
  nonnegative integer number of `trials` and a `group` of `fitted`, `newGroup` or `averageOverGroups`. Counts must sum
  to a positive number. The `prediction` is `probabilityPerTrial` or `expectedSuccesses`. See the
  [worked example](statistical-replication.md#predict-for-one-reference-population).
- **A plan can be incomplete.** Binding requires a `sample`, units for every numeric input and at least one estimand or
  a population. A study can be bound to a plan with no methods, but it cannot start a run.
- **Modeling does not know the methods.** It loads a method of any `kind`, with any settings. The library that runs the
  method must check them, and refuse a kind, a version or a setting that it does not know. The method in this example is
  shortened, and `BayesianLogit` would refuse it. The [guide to analysis plans](../bayesian/Analysis-plans.md#settings-in-the-plan)
  lists the settings that it needs.
- **Terms use names.** The other formats use positions. A person can read a name, and a plan has few terms.
- **A number in a profile must fit its input exactly.** A 64-bit integer that a `float64` cannot hold is an error, because
  the design holds the number as a `float64`. A decimal fits if the shortest text of its `float64` gives the same decimal,
  so `0.1` fits and `0.1000000000000000000001` does not. A plan writes the shortest text of the `float64`, which is
  `1.152921504606847E+18` for 2⁶⁰. The reader also takes the exact whole number, and refuses any other.
- **Compare plans by their content.** The reader accepts other spaces and another order of the fields, and Git can change
  the line ends. Two files can therefore differ and hold the same plan. Load a plan and save it again to get its one form.
- **Limits.** The limits on the manifest, the whole file, nesting and columns apply. The reader calculates the number of
  columns before it builds a term. Both `Check` and `Bind` can need much more memory than the load. They build a dense
  design for the study and one for any reference population, and keep a contrast for each estimand. For plans from other
  people, lower `MaxColumns` and check the numbers of cells and estimands before binding.
- **A plan has nothing from a study.** The file has no study rows, seeds, expected study grids or results. Category
  keys and reference profiles can still contain names.

## The fields of a run record

`axiotypic.run-record` says what a program asked of one study and what each method of the plan answered. Modeling owns
the format. It uses the [layout](#the-file) with a checksum. The array `plan` holds the text of
[the plan's own file](#the-fields-of-an-analysis-plan) as `uint8` values. A second array can hold the plan of
an earlier run, which [the study replicates](#a-run-that-replicates-another) or [the run analyzes
again](#a-run-that-analyzes-a-study-again). Only the last kind of run needs version 2. Every other record has version 1.
The rest is in the manifest:

```json
{
  "format": "axiotypic.run-record",
  "version": 1,
  "plan": { "array": "plan" },
  "study": {
    "id": "original",
    "revision": "v1",
    "rows": 9,
    "rowFingerprint": "rows-v1:883fb4c2f286dd7d67b5434f1fc83e5189baa75fec5c4f0202a0fa8875bdc4d2",
    "observedCellFingerprint": "observed-cells-v1:a6988d2a0f8a0c15dba7e06fc35cc064841bf2444714779368ed55daa051df0b"
  },
  "request": { "seed": "4101", "grid": { "groups": ["A", "B", "C"], "values": [8, 10, 12], "trialsPerCell": 10 } },
  "environment": {
    "library": "0.25.0",
    "runtime": ".NET 11.0.1",
    "operatingSystem": "Ubuntu 24.04.5 LTS",
    "architecture": "x64",
    "vectorBits": 256
  },
  "notes": [],
  "outcomes": [
    {
      "method": "wald",
      "status": "succeeded",
      "effects": [
        {
          "estimand": "B-A-at-12",
          "kind": "maximumLikelihood",
          "estimate": 1.239,
          "level": 0.95,
          "lower": -0.452,
          "upper": 2.93,
          "details": [{ "name": "standardError", "value": 0.863 }]
        }
      ],
      "details": []
    },
    { "method": "nuts", "status": "failed", "reason": "No start had a finite density.", "effects": [], "details": [] }
  ]
}
```

| Field | Content |
| --- | --- |
| `study` | The name of the study and of its version of the data, the number of rows, and the fingerprints. `observedCellFingerprint` is present only if the plan has a grid. |
| `request` | The seed as text, because many programs read a JSON number as a `float64` and would change a large seed. `grid` is present only if the plan has a grid. |
| `parent` | Part of `request`, and present only if the study replicates an earlier one. [Its fields](#a-run-that-replicates-another) are below. |
| `reanalysis` | Part of `request`, and present only if the run analyzes the study of an earlier run again. [Its fields](#a-run-that-analyzes-a-study-again) are below. |
| `replay` | Part of `request`. It is `true` if the run repeats an earlier one on the same rows, and absent if not. |
| `environment` | The version of Axiotypic.Statistics.Modeling, with the commit after a plus sign if the build knew it, the version of .NET, the operating system, the kind of processor and the widest vector in bits that .NET reports as hardware accelerated, or 0 for none. |
| `notes` | The issues that did not block the study. Each has a `code` and a `message`, and can have a `column`, an `estimand` or a `method`. The `code` is `transformLearned`, `outsideObservedRange`, `planChanged`, `suspectedReuse`, `reuseNotChecked`, `streamOverlap` or `streamIdentityUnknown`, because any other issue blocks the study or comes from a comparison of two records. |
| `outcomes` | One for each method, in the order of the plan. `status` is `notAttempted`, `succeeded`, `failed`, `blocked` or `canceled`. |
| `reason` | Why the method failed or was blocked. It is present only then. |
| `effects` | One for each estimand of a method that succeeded, in the order of the plan. `kind` is `maximumLikelihood` with a confidence interval, or `posteriorMean` with a credible interval. |
| `details` | Other values from the method, in ordinal order of their names. Only a method that succeeded or failed has any. |

A **fingerprint** is a SHA-256 hash after the name of the rule that made it. Each rule covers only the fields
listed below. A changed rule gets a new name. Every count below is a little-endian integer of 4 bytes. Text
is its number of UTF-16 code units, then those units in 2 bytes each. A floating-point number is the 8 bytes of a
`float64`, with one form for zero.

A `float64` can round a 64-bit integer or a `decimal`. `rows-v1` therefore has the digits of an integer or a `decimal`
input as text, with no zeros at the end of a fraction. `observed-cells-v1` has a `float64` for every type, because that
is what the check compares with a grid.

| Rule | What it hashes |
| --- | --- |
| `rows-v1` | The number of rows and of inputs. The names of the key column, the inputs, the successes and the trials. Then for each row, in the order of the study, its key, its inputs, its successes and its trials. |
| `observed-cells-v1` | The number of rows. Then the group, the number, the trials and the successes of each row, sorted by group in ordinal order and then by number. |

- **A copy with new keys or another order has the same observed cells.** Its rows have another fingerprint. Two
  independent studies can also have the same counts by chance, so an equal hash is a reason to look and not a proof.
- **Keep a record as private as the data.** It has no rows, and its `trainingData` is `derived`. Someone who knows the
  design of a small study can still try each possible count until a fingerprint matches. The notes and reasons can also
  quote numbers from the study.
- **A list holds the details.** The layout gives an object with a field named `array` a meaning of its own, and a method
  can choose that name.
- **The reader checks each part against the plan.** The plan must have a sample rule, a method and a unit for each number.
  The number of rows must be the number of cells in any grid. The groups must be levels in the plan and include every
  group that an estimand needs. The numeric column must hold the grid values and tell them apart. The trials column must
  hold the count per cell exactly. Each method must have one outcome. Each note must be one that a study can have under
  the plan. An `outsideObservedRange` note names an estimand or population that allows extrapolation. Both use the
  `estimand` field.
- **The random streams are not in the record.** The plan and the seed give them.
- **The environment explains a difference and proves nothing.** The same calculation can give other last digits in another
  environment. The reader accepts any text that is not blank and any number of bits from 0, because a later system can
  have a new name. It keeps the recorded environment. The writer does not request computer names, user names or paths.
  Check text from other sources before sharing it.
- **A replay does not name the run that it repeats.** That run had the same plan, study, version, rows, seed and grid, so
  the file has what a new check needs. Binding a replay checks the row count and both applicable fingerprints against
  the supplied study. A replay of a replication keeps its `parent`, and one of a reanalysis keeps its `reanalysis`.

### A run that replicates another

A study that replicates an earlier one has a `parent` in its `request`:

```json
"parent": {
  "study": "original",
  "revision": "v1",
  "seed": "4101",
  "rowFingerprint": "rows-v1:883fb4c2f286dd7d67b5434f1fc83e5189baa75fec5c4f0202a0fa8875bdc4d2",
  "observedCellFingerprint": "observed-cells-v1:a6988d2a0f8a0c15dba7e06fc35cc064841bf2444714779368ed55daa051df0b",
  "startedMethods": ["wald", "nuts"],
  "evidence": "Other schools and other pupils"
}
```

| Field | Content |
| --- | --- |
| `study`, `revision`, `seed` | The name of the earlier study, the version of its data, and its seed |
| `rowFingerprint`, `observedCellFingerprint` | The fingerprints in the earlier record |
| `startedMethods` | The methods that started in the earlier run, in the order of the earlier plan. That plan says which of them draw random numbers. |
| `evidence` | Why the two studies are independent, in the words of a person. Nothing checks it. |
| `planChange` | Why the two runs have different plans. It is present only if they do. |

A changed plan adds this to `parent`:

```json
"planChange": {
  "plan": { "array": "earlierPlan" },
  "kind": "plannedAmendment",
  "reason": "A wider prior"
}
```

| Field | Content |
| --- | --- |
| `plan` | The array with the text of the earlier plan, as `uint8` values |
| `kind` | `plannedAmendment` if the change was decided before anyone saw an outcome of the new study, or else `exploratoryAnalysis` |
| `reason` | Why the plan was changed, in the words of a person |

- **The file holds a plan that both runs share only once.** Without `planChange`, `plan` is the plan of both. The reader
  refuses a `planChange` with the same plan. The earlier plan and the earlier seed give the earlier streams.
- **The file does not list the differences.** The two plans give them.
- **The reader makes the comparison again.** Two different plans need the note `planChanged`. Two equal fingerprints need
  `suspectedReuse`. Otherwise `reuseNotChecked` is needed if the plan has no grid, or if a copy would not have the same
  observed cells under both plans. That is so if the plans differ in a column of counts, in a column of the grid or its
  type, in the levels of the group, or in the unit of the number. The two studies need different names.
- **The reader compares the streams again.** A method that would share streams with the earlier run needs `streamOverlap`.
  Any other method needs `streamIdentityUnknown` in three cases: its streams are unknown and a method that draws random
  numbers started in the earlier run, or it draws random numbers and one that started had unknown streams, or a method with
  its name and kind started and only one of the two plans says that it draws random numbers. A method with either note has
  the status `blocked` or `notAttempted`.
- **The file has no estimate from the earlier run.** A comparison checks the earlier study, revision, plan, seed,
  fingerprints and methods that started. These can match more than one run.

### A run that analyzes a study again

A record of version 2 has a `reanalysis` in its `request`. It names the earlier record of the same study, and says why
there is another analysis:

```json
"reanalysis": {
  "runFingerprint": "run-v1:b2d7159081bbc6cdac7fec7640c0268487d401d1458c2d562964e00a629eab42",
  "seed": "4101",
  "rowFingerprint": "rows-v1:883fb4c2f286dd7d67b5434f1fc83e5189baa75fec5c4f0202a0fa8875bdc4d2",
  "plan": { "array": "earlierPlan" },
  "kind": "exploratory",
  "reason": "The sampler did not run"
}
```

| Field | Content |
| --- | --- |
| `runFingerprint` | `run-v1:`, and then the SHA-256 hash of the whole file that `Save` writes for the earlier record |
| `seed` | The seed of the earlier run |
| `rowFingerprint` | The fingerprint of the rows in the earlier record, which covers the columns of the earlier plan |
| `plan` | The array with the text of the earlier plan, as `uint8` values. It is present only if the two plans differ. |
| `kind` | `planned` if someone chose the analysis before anyone saw an outcome of the study, or else `exploratory`. Nothing checks it. |
| `reason` | Why there is another analysis, in the words of a person |
| `olderRows` | The rows of the runs before the earlier one, from the last to the first. It is present only if one of them used other columns than each run after it, up to the earlier run. Each item has a `plan`, as above, in an array named `olderPlan1`, `olderPlan2` and so on, and the `rowFingerprint` of the study under that plan. |

- **The study is the same, so the file does not name it twice.** `study` has the name and the version of both runs.
- **A change to the earlier record shows.** Its hash then differs from `runFingerprint`. The hash does not say what
  changed or who made the record. The program `sha256sum` gives the same digits for the file that `Save` wrote.
- **The hash is that of the usual layout.** Another program can write the same content with more spaces, for example, and
  the reader accepts that file. `sha256sum` then gives other digits than `runFingerprint`. Load the record and save it to
  get the file that has this hash.
- **A later library must write the same bytes.** If a record is loaded from a file that `Save` wrote and saved again, it
  keeps its version, its bytes and its hash. If it did not, a link to it would break.
- **A column that one plan left out is still checked.** The earlier plan can leave out a column that a run before it used.
  `rowFingerprint` does not cover that column, and `olderRows` does.
- **The reader checks what one file can show.** Without `plan`, the two seeds must differ. A `plan` must differ from
  that of the record. If the plan of the record and another plan use the same columns, the two row fingerprints must be
  equal. No two of the earlier plan and those in `olderRows` can use the same columns. A record cannot have both a
  `parent` and a `reanalysis`.
- **The file has no estimate or status from the earlier run.** Keep that record too.

## The fields of a public report

`axiotypic.public-report` has the parts of a [run record](#the-fields-of-a-run-record) that the authors of a study share.
People read it before they publish it, so it is one JSON object in UTF-8 with no container and no checksum, as
[an analysis plan](#the-fields-of-an-analysis-plan) is. Modeling owns the format. This is the report of the record above,
without most of its plan:

```json
{
  "format": "axiotypic.public-report",
  "version": 1,
  "kind": "planned",
  "code": "https://example.org/task-success, commit 4f2a9c1",
  "dataAccess": "Write to data@example.org. A committee decides within a month.",
  "remarks": ["No pupil had used the material before."],
  "study": { "id": "original", "revision": "v1", "rows": 9 },
  "seed": "4101",
  "environment": {
    "library": "0.25.0",
    "runtime": ".NET 11.0.1",
    "operatingSystem": "Ubuntu 24.04.5 LTS",
    "architecture": "x64",
    "vectorBits": 256
  },
  "notes": [],
  "significantDigits": 3,
  "outcomes": [
    {
      "method": "wald",
      "status": "succeeded",
      "effects": [
        {
          "estimand": "B-A-at-12",
          "kind": "maximumLikelihood",
          "estimate": 1.24,
          "level": 0.95,
          "lower": -0.452,
          "upper": 2.93,
          "details": [{ "name": "standardError", "value": 0.863 }]
        }
      ],
      "details": [],
      "withheldDetails": 0
    },
    { "method": "nuts", "status": "failed", "effects": [], "details": [], "withheldDetails": 0 }
  ],
  "plan": { "format": "axiotypic.analysis-plan", "version": 2, "id": "task-success-v1" }
}
```

| Field | Content |
| --- | --- |
| `kind` | `planned` if the authors say that the plan was fixed before anyone saw an outcome, or else `exploratory` |
| `registration` | Optional. Where the plan was registered. |
| `code`, `dataAccess`, `remarks` | What the authors say about the code, about how to get the rows, and about anything else |
| `study`, `seed`, `environment` | As in the record, without the fingerprints |
| `grid` | Optional, because the authors have to release it |
| `parent` | Present only if the study replicates an earlier one. It has the `study`, `revision`, `seed` and `startedMethods` of the record. `evidence` is optional, because the authors have to release it. |
| `planChange` | Part of `parent`, and present only if the two plans differ. It has the `kind` of the change, the whole earlier `plan`, and a `reason` if the authors release it. |
| `replay` | `true` if the run repeats an earlier one on the same rows, and absent if not |
| `attempt`, `attempts` | Only in version 2. The number of the attempt that the report is about, from 1, and [every attempt](#the-attempts-in-a-public-report) at the study. |
| `notes` | The notes of the record with their `code`, `column`, `estimand` and `method`. They have no `message`, because that can quote the study. |
| `significantDigits` | How many digits each number from a method has, from 1 to 17. The `level` of an interval has all of its digits. |
| `outcomes` | As in the record, with rounded numbers. A method that failed or was blocked has a `reason` only if the authors release it. |
| `withheldDetails` | How many other values the record has from the method. Their names are not in the file, because a name can describe the study too. |
| `plan` | The object that [the plan's own file](#the-fields-of-an-analysis-plan) has |

- **The file does not list what the report leaves out.** The library makes that list from the fields that are there, so
  the two cannot disagree. Only `withheldDetails` is saved, because nothing else shows it.
- **The reader checks each part against the plan, as it does for a record.** It also refuses a number with more digits than
  `significantDigits`, and a planned analysis whose plan was changed after someone saw an outcome.
- **The reader compares the two runs again where it can.** Both seeds and the methods that started give the notes on random
  streams. Without the fingerprints, the reader cannot tell whether `suspectedReuse` is absent by mistake.
- **A report cannot start a replication or a replay.** Both need the fingerprints in the record.
- **A report is not anonymous.** The estimates come from the rows, and in a small study they can reveal the counts. The
  [guide to reports](../site/guides/modeling/share-a-report.qmd#protect-a-small-study) gives an example.

### The attempts in a public report

A report made from the history of a study has version 2, because an earlier library cannot read the list. A report made
from one record still has version 1 and the same bytes as before. These are the two fields for a second attempt with the
plan of the first:

```json
{
  "attempt": 2,
  "attempts": [
    { "seed": "4101", "status": "succeeded" },
    { "follows": 1, "kind": "exploratory", "reason": "Another seed", "seed": "4102", "status": "partial" }
  ]
}
```

| Field of an attempt | Content |
| --- | --- |
| `follows` | The number of the attempt that this one follows. It is absent only for the first run. |
| `kind` | `planned` or `exploratory`, as the record says. For the attempt that the report is about, it is the `kind` of the report. It is absent for the first run, because a record does not say it. |
| `reason` | Optional, because the authors have to release it. Why there was another attempt. |
| `replicates` | The name of the independent study that the first run replicates. It is absent if there is none, and for each later attempt. |
| `reuse` | Only with `replicates`. It is `suspectedReuse` or `reuseNotChecked` if the notes of the first run have that issue. |
| `seed` | As in the record |
| `status` | `succeeded`, `partial` or `unsuccessful`, for all, some or none of the methods |
| `plan` | The whole plan of the attempt, and present only if it differs from that of the report |

- **The list has no estimate and no fingerprint.** It cannot show that the attempts belong together. Only someone with
  the records can check that.
- **The reader compares the list with the rest of the report.** The attempt of the report must have its plan, seed,
  status, kind, earlier study and any `reuse` issue. An attempt with one method cannot be `partial`. One with the plan
  of the one that it follows must have another seed. A replay is not an attempt, so a file cannot have both `replay` and
  `attempts`.

## The fields of simulated studies

Statistics owns `axiotypic.study-simulation`. It has what happened to each study of one or more simulations, so that
another program can ask how many studies met a goal. This file has one report with three studies. The first has a
result, the second failed and the third never started.

```json
{
  "format": "axiotypic.study-simulation",
  "version": 1,
  "randomStreams": "philox4x64-10-v1",
  "settings": [{ "name": "claim", "value": "p <= 0.05" }],
  "values": ["p", "gain"],
  "statuses": ["notStarted", "completed", "failed", "canceled"],
  "failures": [{ "type": "InvalidOperationException" }],
  "reports": [
    {
      "size": 40,
      "seed": "11",
      "studies": 3,
      "status": { "array": "report0.status" },
      "truthKnown": { "array": "report0.truthKnown" },
      "truth": { "array": "report0.truth" },
      "results": { "array": "report0.results" },
      "failure": { "array": "report0.failure" }
    }
  ]
}
```

| Field | Content |
| --- | --- |
| `randomStreams` | The [scheme](../bayesian/Sampling.md#random-streams) that turns a seed into random numbers |
| `settings` | What the author wrote down about the simulation. Each item has a `name`, which appears once, and a `value`, which is text and can be empty. Nothing checks that it is true. |
| `values` | The names of the numbers that each result has, in the order of the columns of `results`. There is at least one. |
| `statuses` | The word for each code in a `status` array |
| `failures` | Each way in which a study ended without a result. `type` is the name of the type of the exception. `message` is present only if the author asked for it. |
| `reports` | At least one report, each for one size and one seed |

A report has these fields:

| Field | Content |
| --- | --- |
| `size` | The size of each study |
| `seed` | The seed of the simulation, as text. Some tools round a large JSON number. |
| `studies` | The number of studies that the simulation was asked for |
| `status` | A `uint8` code for each study |
| `truthKnown` | A `bool` for each study: whether its data were made, so that it has a true effect |
| `truth` | A `float64` for each study. It is NaN if `truthKnown` is false. |
| `results` | A `float64` array with a row for each study and a column for each of `values`. The row of a study without a result has only NaN. |
| `failure` | An `int32` for each study: its place in `failures`, or −1. Present only if a study failed or was canceled. |

- **The place of a study is its number.** With the seed and the size, it gives the random numbers of the study, and so
  the seed of its analysis. The reader works these out again.
- **Two reports cannot have the same size and seed.** They would have the same random numbers. Someone who adds them up
  would count each study twice.
- **A study without a result stays in the file.** The reader then gives the same bounds for a rate as before the save.
  It refuses a number for a study that has no result, and a study that failed without a listed reason.
- **A result can be NaN or infinite**, and so can a true effect. The status says whether a study has a result.

**Training data.** The file says `none`. It has no simulated data. The message of an exception can quote them, so the
file leaves it out by default. If the simulation draws its true effects from an earlier fit, `truth` has values from
that posterior.

**What is left out.** The file has no code. It cannot show that `settings` describes the program that ran.

## The rules in each format

| Rule | Design schema | Regression predictor | Regression fit | Posterior draws | MachineLearning | Item response | Simulated studies |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Format | `axiotypic.design-schema` | `axiotypic.regression-predictor` | `axiotypic.regression-fit` | `axiotypic.posterior` | `axiotypic.pipeline`, `axiotypic.frame-ridge`, `axiotypic.frame-logistic`, `axiotypic.frame-multinomial-logistic`, `axiotypic.sparse-pipeline`, `axiotypic.text-pipeline`, `axiotypic.binary-classifier`, `axiotypic.text-classifier`, `axiotypic.multiclass-classifier`, `axiotypic.text-multiclass-classifier`, `axiotypic.clusters` and `axiotypic.boosted-trees` | `axiotypic.item-bank` and `axiotypic.item-response-fit` | `axiotypic.study-simulation` |
| Older versions | Reads all | Reads all, with any older schema inside | Reads all, with any older schema inside | Reads all, with any older schema inside | Reads all | Reads all | Reads all |
| In the manifest | Everything | Source, family, link, offset, names and types of columns, residual scale, label | Family, link, degrees of freedom, single values | Variables, dimensions, labels, seed, random stream scheme, counts, settings, the three kinds of diagnostics, settings of curves, the likelihood of each response | Steps in order, feature count, element type, single values, words, labels and threshold of a classifier, classes and tie rule of one for several classes, number of components and clusters. For trees, their number, the starting value and the categories. | Names of items and groups, the model, the shape, the prior, counts, the log likelihood, items set aside | Settings, names of values, sizes, seeds, counts, types of exceptions |
| In arrays | None | Coefficients, solver weights, a covariance factor, group effects | Coefficients, covariance and its factor, solver weights, group effects | Draws and their coordinates by chain, raw and normalized weights, the source of each draw, statistics for each transition | Means, scales, axes, weights, slopes, centers, exact ridge numbers, nodes of trees | Discrimination, difficulty, their standard errors, answers and yes answers | Status, true effect, results and failure of each study |
| Element types | None | `float64`, `int32` for exponents, `float32` for a posterior | `float64`, `int32` for exponents | `float64`, `int32`, `uint8` for stop reasons and imported divergences | `float64`. For a dense pipeline also `int32`, `int64` and `uint8` for exact numbers. For trees also `int32` and `bool`. | `float64`, `int32` for counts | `float64`, `int32`, `uint8`, `bool` |
| Limits that matter most | Columns, manifest | Columns, file | Columns, file | File, arrays | File, range of exponents, order of tree nodes | Manifest, file | File, arrays |
| Sizes that must match | Keys, coding, terms and column names | Coefficients, factor and schema. Group effects and keys. | Coefficients, covariance and schema. Group effects and keys. | Chains, draws, variable lengths, labels, weights and sources | Features in every step and in the model. Classes in each array that has one value per class. Words and features. Components, and the columns of the centers. Nodes in each array of the trees, and keys in each split on categories. | Names, values, errors and counts. The groups and the curves of the prior. | Studies in each array of a report, and the columns of its results |
| Keys and comparers | Saved here | From the schema | From the schema | From the schema, including groups used alone | From the schema for frames. Words of a text pipeline use UTF-16 code units. Categories of trees are `int32`. Other features are positions. | Names of items and of groups use UTF-16 code units. | Names of settings and of values use UTF-16 code units. |
| NaN and infinity | Not allowed | Not allowed, except infinity in the residual scale and in R-hat | Allowed where a fit has no value, or one that a `float64` cannot hold. [Its fields](#the-fields-of-a-regression-fit) are listed above. | NaN for draws with a raw log weight of minus infinity, and for `paretoK` when `tiedMaximum` is true. Infinity in weight checks and in `maximumEnergyIncrease` after a failed step. Minus infinity for raw log weights. | Not allowed, except infinity in the gains of trees | Not allowed. A fit without standard errors leaves them out. | Allowed in a true effect and in a result. NaN where there is none. |
| Training data | `none` | `none` | `none`. `derived` for Gaussian mixed fits, which keep matrices for small-sample tests. | `none`. `derived` with a curve's value at each training point, with log likelihoods, or with imported variables. | `none`. `derived` for dense ridge, which keeps cross products or exact results made from them, unless it needs only the mean, and for boosted trees, which keep cuts between training values. | `none` | `none` |
| Registered names | Input kinds, codings, key types | Families, links, sources, kinds of offset, numeric types | Families, links, methods | Transforms, links, kinds of offset, sampler, reasons to stop, stream scheme, format of an import | Mean and median filling, trimmed treatment coding, standardizer, range scaler, interquartile range scaler, ridge, ordinary least squares, mean, sparse scaler, sparse ridge, word counter, word and pair counter, logistic, positive share, multinomial logistic, class shares, first declared class, principal components, k-means | Models, shapes, kinds of prior, reasons to set an item aside | Statuses, stream scheme |
| Schema | Owns it | Embeds one | Embeds one | Embeds a list, one for each design or set of groups | The frame predictor embeds one. | None | None |

Every format can follow every rule. Three need care:

- **Ridge.** A fitted ridge model can keep sums made from the training rows, so that it can solve again with exact
  arithmetic when rounding would spoil a prediction. The file saves them, or the exact results if the model has already
  solved. Dropping them would change some predictions. [The fields of a pipeline](#the-fields-of-a-pipeline) gives the
  details.
- **Posteriors.** A posterior is tied in memory to the model that produced it. A file cannot save that tie. Summaries,
  updates and predictions from fitted values need no model. For other predictions the caller declares the model again,
  and Bayesian checks names, lengths, transforms, dimensions, the element names of parameters, schemas, group keys, the
  distribution of each response, the link and kind of offset of a regression, the values of latent curves, and the
  settings and coefficients of approximate ones. A Gaussian process also predicts from its training data, so Bayesian
  compares the total log density of the model with the saved `logDensity` of every original draw. Other predictions
  cannot show that the priors, data or formulas are the same.
- **Gaussian processes in MachineLearning.** They keep training rows. They are not in the first version of the pipeline
  format. When they are added, their files say `rows`.

# Axiotypic.Measurements

Define the values a variable can take before collecting observations. Use the same definition
to validate a questionnaire, a single response or an existing data column. The package depends
on Axiotypic.Values and has no recording, statistics or F# runtime dependency.

Install it from the Axiotypic feed on feedz.io. It targets .NET 11 and uses `Axiotypic.Values` at the
same version, as every Axiotypic package shares one version. Version 1 JSON catalogs remain readable.
Keep each definition's key and revision when its meaning and representation are unchanged.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** The package is not tested without it. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Author a survey

```csharp
using Axiotypic.Measurements;

var frequency = Variable.Categorical(
    new DefinitionId("survey.frequency", 1),
    MeasurementScale.Ordinal,
    new Category<byte>("never", 40, "Never"),
    new Category<byte>("sometimes", 10, "Sometimes"),
    new Category<byte>("often", 70, "Often"));

var catalog = VariableCatalog.Create(frequency);
var item = catalog.Resolve<byte>(frequency.Id);
item.Validate(10);
var choices = (CategoryDomain<byte>)item.Domain;
choices.TryGetRank(10, out var rank); // 1
```

Codes identify stored answers. Category keys identify their meanings. Labels are for display and can repeat. Ordinal
rank follows declaration order, starting at zero. Nominal categories have no ranks. `Variable.Categorical` copies the
category array and keeps every category, even one nobody selects. Keep missing responses separate from answers.

Use `TryValidate` when importing columns. A failed check returns a `ValidationIssue` with a
code, path and definition ID. Messages omit submitted values. For untyped inspection, call
`DescribeDomain()` on an entry in `catalog.Definitions`.

## Choose a scale and domain

| Factory | Scale | Stored representation |
| --- | --- | --- |
| `Variable.Categorical` | Nominal or ordinal | Unique codes and keys in a nonempty codebook |
| `Variable.Numeric` | Any declared scale | Inclusive, finite bounds in the original numeric type |
| `Variable.Quantity` | Interval, ratio or absolute with a compatible unit | Decimal bounds in the storage unit |
| `Variable.Custom` | Any declared scale | Immutable application domain implementing `IValueDomain<T>` with kind `Custom` |

The protocol determines the strongest justified interpretation. Use `ScaleRules.CanAnalyzeAs` to check a weaker
interpretation. Order, differences, ratios and a fixed reference become available at ordinal, interval, ratio and
absolute scales respectively. Combining results across cases also needs an aggregation rule.

Celsius readings require an interval scale. Absolute quantities use `KnownUnits.One` for counts or `KnownUnits.Fraction`
for fractions. Specify the permitted range explicitly. A score between zero and one has no implied scale or unit.
A definition keeps references to its custom domain and category codes. Keep them immutable. Codes must have stable
equality and hash codes. If a custom domain's `Contains` method throws, both `Validate` and `TryValidate` pass the
exception to the caller.

## Use quantities from F#

The ordinary .NET API accepts F# arrays and returns tuples for Try methods. Convert an incoming
quantity to the declared storage unit before checking the bounds.

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Measurements
open Axiotypic.Values.Units

let practice =
    Variable.Quantity(
        DefinitionId("training.practice", 1), MeasurementScale.Ratio,
        KnownUnits.Minute, NumericDomain<decimal>(0M, 240M))

let toMinutes (elapsed: decimal<s>) =
    let input = DecimalQuantity(decimal elapsed, KnownUnits.Second)
    let stored = UnitConverter.ConvertExact(input, nonNull practice.StorageUnit)
    practice.Validate stored.Amount
    stored.Amount

let minutes = toMinutes 90M<s> // 1.5M
```

With the optional `Axiotypic.Values.FSharp` package at the same version, use
`UnitBindings.ofDecimal UnitBindings.seconds elapsed` to construct the input with a checked
binding. Handle inexact conversions explicitly with the Values conversion API.

## Manage revisions

A definition ID pairs a case-sensitive key with a positive revision. Resolution requires both and the exact stored
type. `TryResolve<T>` reports `UnknownDefinition` or `ValueTypeMismatch`. For a default ID, `TryResolve<T>` throws
`ArgumentException` and `TryGetDefinition` returns false.

`WithDefinitions` returns a new snapshot. It keeps the first definition's display metadata when a registration repeats.
A conflict rejects the whole addition. The exception's `Index` and the category positions in its report refer to the
rejected input.

`DefinitionCompatibility.Compare` separates identity from representation. It compares type, scale, quantity kind,
storage unit, bounds, category meanings and codes, ordinal order, property and population. Translation and nominal
display order may vary. Map different identifiers explicitly before combining their values. Distinct custom definitions
require application knowledge and report `UnsupportedDomain`.

## Exchange a catalog

This example continues the C# survey above.

```csharp
using var stream = new System.IO.MemoryStream();
CatalogJson.Write(stream, catalog);
stream.Position = 0;
var limits = new CatalogJsonLimits(
    maxBytes: 1_048_576, maxDepth: 12, maxDefinitions: 100, maxCategories: 2_000);
var restored = CatalogJson.Read(stream, limits);
```

The UTF-8 document contains `format` (currently 1) and `definitions` in registration order. Every definition contains
`key`, `revision`, `scale`, `valueType` and `domain`. Quantities include both `quantityKind` and the case-sensitive
`unit` code. Optional `metadata` contains `propertyKey`, `populationKey`, `label` and `description` when supplied.

| Domain kind | Fields | Portable value types |
| --- | --- | --- |
| `numeric` | `minimum`, `maximum` | `byte`, `int32`, `uint64`, `decimal` |
| `categorical` | `categories` array of `key`, `code` and `label` | Numeric types above plus `boolean` and `string` |

Format 1 has a closed set of scalar types. In particular, `long` and `double` domains can
be used in memory but have no format 1 tag. Decimal tokens preserve the numeric value and
omit redundant fractional zeros. Keep display precision separately if it matters.

The reader accepts one optional leading UTF-8 BOM, counted in the byte limit. Exports omit
the BOM, use the default JSON escaping and reject unpaired UTF-16 surrogates before writing.

The reader buffers the document. The byte limit covers the encoded input. Allow additional memory for parsing and the
resulting catalog. The definition limit counts entries before deduplication. The category limit covers all codebooks.

The reader rejects unknown or duplicate fields, nulls, trailing data, unsupported formats,
unresolved units, decimals that need rounding and observation batches. The writer checks every
definition before writing. Both operations leave the stream open.

When embedding the version 1 definitions array in another document, call `CatalogJson.CheckPortable(catalog)` before
starting the document. Write the property name and call `CatalogJson.WriteDefinitions(writer, catalog)` to write its
array value. The caller controls when to flush that writer.

Parse the enclosing document with its own byte and depth limits. Pass the array element to
`CatalogJson.ReadDefinitions(element, maxDefinitions, maxCategories)`. The path of an error starts with `$.definitions`,
whatever your document calls the array. Use `catalog.TryGetDefinition(id, out var definition)` to inspect the stored
type before choosing a typed reader.

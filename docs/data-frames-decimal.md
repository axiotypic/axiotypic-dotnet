# Missing decimal values in a series

[Data frame design](data-frames.md) · [Implementation plan](data-frames-plan.md)

Use `Series<NaValue<decimal>>` or `ReadOnlySeries<NaValue<decimal>>` when a decimal can be missing.
Use `Series<decimal>` for complete data. [DataFrames](../numerics/src/Axiotypic.DataFrames/README.md#series-storage)
supports both in frames and JSON. Choose how to handle missing observations before arithmetic.

## What works today

[Core](../core/src/Axiotypic.Core/NaValue.T.cs) can wrap a decimal without reserving a number for NA. A default
element is missing. Reading its `Value` throws `NaValueException`. Any decimal, including zero and both limits, is
a valid present value. Both `Series<NaValue<decimal>>.IsSupported` and its read-only counterpart return `true`.

The following examples run with the current libraries. They use the [five fees](data-frames.md) and explicitly
keep the source positions of present values.

```csharp
using System.Linq;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

var fees = Series.Create<NaValue<decimal>>([0.00m, 12.50m, NaValue<decimal>.Na, 7.50m, 0.00m]);
var positions = Enumerable.Range(0, fees.Length).Where(i => fees[i].HasValue).ToArray();
decimal[] amounts = positions.Select(i => fees[i].Value).ToArray();
decimal mean = Series.Create(amounts).Mean(); // 5.00
```

```fsharp
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.Statistics

let present (value: decimal) = NaValue<decimal>.op_Implicit(value)
let fees = Series.Create([| present 0.00M; present 12.50M; NaValue<decimal>.Na; present 7.50M; present 0.00M |])
let positions = [| for i in 0 .. fees.Length - 1 do if fees[i].HasValue then yield i |]
let amounts = positions |> Array.map (fun i -> fees[i].Value)
let mean = Series.Create(amounts).Mean<decimal>() // 5.00M
```

The positions are 0, 1, 3 and 4. This example has four present fees. If none are present, report a missing mean
before calling `Mean` on an empty series. For a calculation with several inputs, take one selection across all
required columns. Removing NA from each column separately can pair a fee with the wrong participant.

## Round-trip a frame

Here is a single column with six entries. The example omits the name, categories and labels to show the values.

```json
{
  "vec": {
    "d": "na_decimal",
    "l": 6,
    "v": [0, null, 12.50, 1.0000000000000001, -79228162514264337593543950335, 79228162514264337593543950335]
  }
}
```

The following examples write a mutable frame and read it back as a read-only frame. The second row has a missing
fee. The third row keeps the two decimal places in `12.50`. The default comparer also lets you retrieve its label
with `12.5`. The [C#][tests] and [F#][fsharp] tests exercise both `DataFrameJsonSharedOptions.Reflected` and
`DataFrameJsonSharedOptions.SourceGenerated`.

```csharp
using System.Text.Json;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Serialization;

NaValue<decimal>[] data = [0m, NaValue<decimal>.Na, 12.50m, 1.0000000000000001m,
    decimal.MinValue, decimal.MaxValue];
var column = Series.Create(data, name: "fee");
column.ValueLabels.Add(12.50m, "standard");
DataFrame frame = [column];
var options = DataFrameJsonSharedOptions.SourceGenerated;
var json = JsonSerializer.Serialize(frame, options);
var copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options)!;
var missing = copy.Rows[1][0].ToNaDecimal().IsNa;      // true
var scale = copy.Rows[2][0].ToNaDecimal().Value.Scale; // 2
```

```fsharp
open System
open System.Text.Json
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Serialization

let amount (value: decimal) = NaValue<decimal>.op_Implicit(value)
let data =
    [| amount 0M; NaValue<decimal>.Na; amount 12.50M; amount 1.0000000000000001M
       amount Decimal.MinValue; amount Decimal.MaxValue |]

let column = Series.Create(data, name = "fee")
column.ValueLabels.Add(amount 12.50M, "standard")
let frame = DataFrame.Create(column)
let options = DataFrameJsonSharedOptions.SourceGenerated
let json = JsonSerializer.Serialize(frame, options)
let copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options) |> nonNull
let missing = (copy.Rows[1][0]).ToNaDecimal().IsNa // true
let scale = (copy.Rows[2][0]).ToNaDecimal().Value.Scale // 2
```

## Choose the representation

| Choice | Benefit | Cost or risk |
| --- | --- | --- |
| `NaValue<decimal>` | Reuses Core's presence flag, equality, parsing and NA test. A typed span carries the flag with each value. | Larger elements. Generic arithmetic requires an explicit step to get present decimals. |
| A decimal array and one validity bit per row | Smaller for long columns. Suits providers that supply validity separately. | Every slice, row, reduction, export and consumer must honor the mask. A plain decimal span could expose a placeholder as a real zero. |
| `decimal?` | Familiar source type in .NET records. | Does not satisfy the series constraint `IEquatable<T>`. It would require different generic contracts. |
| A reserved number or conversion to `double` | Fits an existing numeric series. | Loses a valid value or precision. Even 1 and 1.0000000000000001 can become the same double. |
| A new arithmetic type | Could implement numeric operators and propagate NA. | Would require rules for overflow, conversions, generic math and every reduction before solving import. |

On .NET 11 Arm64, `Unsafe.SizeOf<T>()` gave 16 bytes for `decimal`, 24 for both `NaValue<decimal>` and `decimal?`, and
24 for `SeriesValue`. A million wrapped values therefore need about 24 MB of element storage. Decimal values plus
a packed mask need about 16.125 MB, before headers and padding. These figures exclude metadata and temporary arrays.
A typed array stores values inline. A present decimal read through `SeriesValue` also needs a boxed decimal.

Use the wrapper first. Reconsider a shared mask if measured workloads justify the extra paths or if other types need
it. Preserve a separate reason for missing observations in [Measurements][measured] when one is available.
A presence bit alone cannot express that distinction.

## Read exact values

The [scalar converter][scalar] delegates a present value to the configured decimal reader. With the default
serializer on .NET 11, `JsonSerializer.Deserialize<NaValue<decimal>>("1e-29")` produced a *present zero*.
`NaValue<decimal>.TryParsePresent` with invariant culture likewise accepted `0.00000000000000000000000000001`
as zero. Testing `HasValue` afterwards cannot detect that loss.

Use the stricter [series reader][number] for data exchange. A JSON null in a `na_decimal` vector means missing.
Every other token must be an exact decimal number. This rule covers values, categories, labels and individual
tagged cells. For a bare array, `SeriesValuesJsonReader.ReadNaDecimalValues` applies the same rule. A plain
`decimal` vector rejects null. Both readers reject quoted numbers and `"NA"`.

The CSV reader checks the configured missing tokens first. [TextDecimal][text] reads the sign and decimal separator
for the chosen culture. It shares the exact digit check in [Utf8JsonNumberReader][digits] with the JSON reader.
Both readers accept `10e-29` as `1e-28` and reject `1e-29`. They remove trailing zeros only when needed to fit.
Both writers drop the minus sign on decimal zero.

The [Arrow adapter](../numerics/src/Axiotypic.DataFrames.Arrow/README.md) writes one scale for the whole
`decimal128` column. All values must fit 38 digits at that scale. The number of trailing zeros can change.
The reader requires an exact .NET decimal.

Import checks `IsDBNull` before asking a database provider for a value. It cannot recover digits the provider
already rounded. For a source with wider precision, use a provider-specific conversion or return exact text.

## Changes in DataFrames

| Area | Behavior |
| --- | --- |
| [Tags](../numerics/src/Axiotypic.DataFrames/SeriesDataType.cs) and [labels](../numerics/src/Axiotypic.DataFrames/SeriesDataTypeLabel.cs) | `NaDecimal` has tag 39 and label `"na_decimal"`. `Decimal` keeps tag 38. Older readers reject the new tag. |
| [Element types](../numerics/src/Axiotypic.DataFrames/Series.Helpers.cs) | Both forms of series report `NaValue<decimal>` as numeric and nullable. |
| [Cells](../numerics/src/Axiotypic.DataFrames/SeriesValue.cs) | `FromNaDecimal` stores a shared NA marker or boxes the present decimal. `ToNaDecimal` reads either back. `ToDecimal` rejects the tag even for present values. |
| [Category checks](../numerics/src/Axiotypic.Numerics/MissingValue.cs) and [equality](../numerics/src/Axiotypic.Numerics/SeededEqualityComparer.cs) | Under default equality, `1m` and `1.00m` match the same key. Two missing wrappers compare equal by `Equals` and unequal by C# `==`. |
| [Custom category comparisons](../numerics/src/Axiotypic.Numerics/ExactEqualityComparer.cs) | A set can distinguish values by scale or the sign of zero. When a set hides its comparer, the lookup checks those details before reusing a category position. |
| [Codec](../numerics/src/Axiotypic.DataFrames/Serialization/SeriesJsonCodec.cs) | The decimal reader checks exactness and the same length limits as other series. The generic `NaNumber` reader requires `INaNumber`, which the wrapper does not implement. |
| [Generated JSON](../numerics/src/Axiotypic.DataFrames/Serialization/DataFrameJsonSerializationContext.cs) | The context includes the wrapper, mutable series and read-only series. |

### Numeric operations and downstream consumers

`IsNumeric` describes what the column holds. It cannot guarantee that `T` implements `INumber<T>`. The wrapper
does not, and it also lacks the `INumberBase<T>` required by [continuous predictors][builder]. Never dispatch
an operation on the flag alone. Use the existing decimal reductions after checking or removing missing entries.

The [grouped mean](../numerics/src/Axiotypic.DataFrames/README.md#clean-and-group-rows) returns a
`NaValue<decimal>` column for both `decimal` and `NaValue<decimal>` inputs. `fee.Mean()` returns NA if any
fee in the group is missing. `fee.Mean(MissingValueHandling.Omit)` uses the recorded fees and returns NA when there are
none. Both use the checked arithmetic and rounding of the existing decimal mean. For example, adding
`[decimal.MaxValue, 1m]` throws `OverflowException`. An empty frame gives zero groups.

A model can use a complete decimal column after explicit omission or filling. Let the user decide whether the
conversion to double is acceptable. Plot needs a [number reader][plot] that checks presence before reading
`Value`. Supporting frame JSON does not register a new key type in [saved designs][keys]. Reject an unsupported
save before writing anything.

## Acceptance checks

- Check [element types][types], [tags][tags], [cells][cells] and [JSON cases][json] together. Of the 42 series tags,
  38 support JSON. The four 128-bit integer types do not. Keep a negative case such as `NaValue<Guid>`.
- Test default NA, positive and negative zero, both limits, 28 decimal places, mixed scales, shared arrays, copied
  slices, frame rows, invalid casts, equality and hash codes. Reject missing ordered category keys. Check duplicate
  category and label values across scales.
- Repeat the valid and malformed JSON checks for both option sets, typed and untyped readers, and input split
  across buffers. Round-trip the same files in C# and F#. Test generated serialization in a Native AOT consumer.
- Compare typed iteration, frame row access, memory and read/write rates for complete decimals and wrapped decimals
  at several missing fractions. Measure allocations separately from the size of the retained buffers.

[measured]: ../site/guides/measurements/select-observations.qmd
[scalar]: ../core/src/Axiotypic.Core/Text/Json/Serialization/NaValueJsonConverter.cs
[number]: ../numerics/src/Axiotypic.DataFrames/Serialization/SeriesJsonScalar.cs
[text]: ../numerics/src/Axiotypic.DataFrames.Import/TextDecimal.cs
[digits]: ../core/src/Axiotypic.Core/Text/Json/Utf8JsonNumberReader.cs
[builder]: ../numerics/src/Axiotypic.Statistics.Modeling/DesignMatrixBuilder.cs
[plot]: ../plot/src/Axiotypic.Plot/NumberReader.cs
[keys]: ../numerics/src/Axiotypic.Statistics.Modeling/SavedKeyType.cs
[types]: ../numerics/test/Axiotypic.DataFrames.Tests/Coverage.Series.ElementTypeTests.cs
[tests]: ../numerics/test/Axiotypic.DataFrames.Tests/NaDecimalSeriesTests.cs
[fsharp]: ../numerics/test/Axiotypic.DataFrames.FSharp.Tests/NaDecimalSeriesTests.fs
[tags]: ../numerics/test/Axiotypic.DataFrames.Tests/Coverage.Series.TypeTagTests.cs
[cells]: ../numerics/test/Axiotypic.DataFrames.Tests/Coverage.Data.SeriesValueTests.cs
[json]: ../numerics/test/Axiotypic.DataFrames.Tests/Serialization/Coverage.Json.Support.cs

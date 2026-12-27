# Missing decimal values in a series

[Data frame design](data-frames.md) · [Implementation plan](data-frames-plan.md)

**Recommendation.** Add `Series<NaValue<decimal>>` and its read-only form for import, storage, selection, grouping
and exchange. Keep `Series<decimal>` for complete data. Require an explicit choice about missing observations before
arithmetic. [Issue #742](https://github.com/axiotypic/axiotypic-dotnet/issues/742) covers storage and serialization.
It can stand alone, before a general frame reader or a fitted transform.

## What works today

[Core](../core/src/Axiotypic.Core/NaValue.T.cs) can wrap a decimal without reserving a number for NA. A default
element is missing. Reading its `Value` throws `NaValueException`. Any decimal, including zero and both limits, is
a valid present value. [Numerics](../numerics/test/Axiotypic.Numerics.Tests/DecimalSeriesTests.cs) currently tests
that the wrapped type is unsupported in series. A type meeting the generic constraint can still lack a series tag.

The following examples run with the current libraries. They use the [five fees](data-frames.md) and explicitly
keep the source positions of present values.

```csharp
using System.Linq;
using Axiotypic;
using Axiotypic.Numerics;

NaValue<decimal>[] fees = [0.00m, 12.50m, NaValue<decimal>.Na, 7.50m, 0.00m];
var positions = Enumerable.Range(0, fees.Length).Where(i => fees[i].HasValue).ToArray();
decimal[] amounts = positions.Select(i => fees[i].Value).ToArray();
decimal mean = Series.Create(amounts).Mean(); // 5.00
bool supported = Series<NaValue<decimal>>.IsSupported; // false
```

```fsharp
open Axiotypic
open Axiotypic.Numerics

let present (value: decimal) = NaValue<decimal>.op_Implicit(value)
let fees = [| present 0.00M; present 12.50M; NaValue<decimal>.Na; present 7.50M; present 0.00M |]
let positions = [| for i in 0 .. fees.Length - 1 do if fees[i].HasValue then yield i |]
let amounts = positions |> Array.map (fun i -> fees[i].Value)
let mean = Series.Create(amounts).Mean<decimal>() // 5.00M
let supported = Series<NaValue<decimal>>.IsSupported // false
```

The positions are 0, 1, 3 and 4. This example has four present fees. If none are present, report a missing mean
before calling `Mean` on an empty series. For a calculation with several inputs, take one selection across all
required columns. Removing NA from each column separately can pair a fee with the wrong participant.

## What a prototype established

An isolated build added the tag, cell methods, codec and generated JSON types described below. A Release trial on
.NET 11, Arm64, used a single column with six entries. The following is the proposed series JSON, with the name,
categories and labels left out.

```json
{
  "vec": {
    "d": "na_decimal",
    "l": 6,
    "v": [0, null, 12.50, 1.0000000000000001, -79228162514264337593543950335, 79228162514264337593543950335]
  }
}
```

Both `NumericsJsonSharedOptions.Reflected` and `SourceGenerated` preserved values and decimal scales in the trial.
The test read mutable and read-only frames, typed series and individual `SeriesValue` cells. It recovered a label
attached to 12.50 by looking up 12.5, and kept the five present values as categories. Both readers rejected quoted
numbers, `"NA"`, `1e-29`, a nonzero digit beyond the available precision and a value above `decimal.MaxValue`.

The trial tested storage and exchange on one runtime. It did not establish throughput, Native AOT compatibility,
direct numeric reductions, model support or behavior for every decimal bit pattern. The proposed changes are
absent from the library. To repeat the round trip with the prototype or an implementation, use the two option sets
above with these examples. They also show the intended cell API.

```csharp
using System.Text.Json;
using Axiotypic;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

NaValue<decimal>[] data = [0m, NaValue<decimal>.Na, 12.50m, 1.0000000000000001m,
    decimal.MinValue, decimal.MaxValue];
var column = Series.Create(data, name: "fee");
column.ValueLabels.Add(12.50m, "standard");
DataFrame frame = [column];
var options = NumericsJsonSharedOptions.SourceGenerated;
var json = JsonSerializer.Serialize(frame, options);
var copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options)!;
var missing = copy.Rows[1][0].ToNaDecimal().IsNa;      // true
var scale = copy.Rows[2][0].ToNaDecimal().Value.Scale; // 2
```

```fsharp
open System
open System.Text.Json
open Axiotypic
open Axiotypic.Numerics
open Axiotypic.Numerics.Serialization

let amount (value: decimal) = NaValue<decimal>.op_Implicit(value)
let data =
    [| amount 0M; NaValue<decimal>.Na; amount 12.50M; amount 1.0000000000000001M
       amount Decimal.MinValue; amount Decimal.MaxValue |]

let column = Series.Create(data, name = "fee")
column.ValueLabels.Add(amount 12.50M, "standard")
let frame = DataFrame.Create(column)
let options = NumericsJsonSharedOptions.SourceGenerated
let json = JsonSerializer.Serialize(frame, options)
let copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options)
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

`Unsafe.SizeOf<T>()` in the trial gave 16 bytes for `decimal`, 24 for both `NaValue<decimal>` and `decimal?`, and
24 for `SeriesValue`. A million wrapped values therefore need about 24 MB of element storage. Decimal values plus
a packed mask need about 16.125 MB, before headers and padding. These figures exclude metadata and temporary arrays.
A typed array stores values inline. A present decimal read through `SeriesValue` also needs a boxed decimal.

Use the wrapper first. Reconsider a shared mask if measured workloads justify the extra paths or if other types need
it. Preserve a separate reason for missing observations in [Measurements][measured] when one is available.
A presence bit alone cannot express that distinction.

## Read exact values

The [scalar converter][scalar] delegates a present value to the configured decimal reader. With the default
serializer in the trial, `JsonSerializer.Deserialize<NaValue<decimal>>("1e-29")` produced a *present zero*.
`NaValue<decimal>.TryParsePresent` with invariant culture likewise accepted `0.00000000000000000000000000001`
as zero. Testing `HasValue` afterwards cannot detect that loss.

Keep the scalar contract. Use the stricter [series reader][number] for data exchange. A JSON null in a
`na_decimal` vector means missing. For every other token, call `SeriesJsonScalar.ReadNumber<decimal>`, which
requires an exact decimal. Use this rule for values, categories, labels and individual tagged cells. Write
`null` or a JSON number with `WriteNullableNumberValue<NaValue<decimal>, decimal>`. A plain `decimal` vector
still rejects null. Never write a quoted decimal or overload the text `"NA"`.

For CSV, check the configured missing tokens before parsing. Validate the field against the chosen culture and
number syntax, then check its digits and scale for exact representation. Share the exact digit check in
[Utf8JsonNumberReader][digits] where possible. Do not pass arbitrary localized text to a JSON parser. Accept
`10e-29` as `1e-28` when exponents are enabled. Reject `1e-29`. Removing redundant trailing zeros is safe when
needed to fit. Preserve scale where possible. For a database reader, check `IsDBNull` before `GetDecimal`.
An adapter cannot recover digits that a database provider already rounded. Require a provider-specific conversion
or an exact text projection for a source with wider precision.

## Changes in Numerics

| Area | Proposed change |
| --- | --- |
| [Tags](../numerics/src/Axiotypic.Numerics/SeriesDataType.cs) and [labels](../numerics/src/Axiotypic.Numerics/SeriesDataTypeLabel.cs) | Append `NaDecimal` at 39 with `"na_decimal"` if that slot is still free. Keep `Decimal` at 38. Existing numeric tags and bytes must stay stable. |
| [Element types](../numerics/src/Axiotypic.Numerics/Series.Helpers.cs) | Register `NaValue<decimal>` as numeric and explicitly nullable. The current range of NA tags does not cover the appended value. Both `IsSupported` properties must agree. |
| [Cells](../numerics/src/Axiotypic.Numerics/SeriesValue.cs) | Add `FromNaDecimal`, `ToNaDecimal`, generic factory dispatch and the implicit input conversion. Use the existing shared NA marker or a boxed present decimal. Keep the bits field zero. Use invariant formatting. `ToDecimal` must reject the new tag even when the cell is present. |
| [Category checks](../numerics/src/Axiotypic.Numerics/MissingValue.cs) and [equality](../numerics/src/Axiotypic.Numerics/SeededEqualityComparer.cs) | Reuse `INaValue` detection and decimal hashing. Keep `1m` and `1.00m` equal as keys under default equality. Respect declared category comparers. Two missing wrappers compare equal by `Equals` and unequal by C# `==`. |
| [Codec](../numerics/src/Axiotypic.Numerics/Serialization/SeriesJsonCodec.cs) | Register the closed typed codec explicitly. `NaNumber` requires `INaNumber`, which the wrapper does not implement. Keep the same length limits as the other series. |
| [Generated JSON](../numerics/src/Axiotypic.Numerics/Serialization/NumericsJsonSerializationContext.cs) | Register the wrapper, mutable series and read-only series. Include the three generated type information properties in `PublicAPI.Unshipped.txt` along with the tag, label and cell members. |

Old readers must reject the unknown tag. Never write a plain decimal vector with a hidden placeholder to make
an old reader accept the file. Reading and writing existing decimal files must remain unchanged.

### Numeric operations and downstream consumers

`IsNumeric` describes what the column holds. It cannot guarantee that `T` implements `INumber<T>`. The wrapper
does not, and it also lacks the `INumberBase<T>` required by [continuous predictors][builder]. Never dispatch
an operation on the flag alone. The first release should expose typed storage and selection. Keep numeric reductions
on the existing decimal implementation after checking or removing missing entries.

For a future grouped decimal mean, return NA if any value is missing by default. An explicit omission rule counts
only present values. Return NA for zero present entries. Never turn overflow into NA. Keep the checked arithmetic
and rounding of the existing decimal mean. Test `[decimal.MaxValue, 1m]` separately from empty and all-missing
inputs. Define the same cases for each additional reduction before exposing it.

A model can use a complete decimal column after explicit omission or filling. Let the user decide whether the
conversion to double is acceptable. Plot needs a [number reader][plot] that checks presence before reading
`Value`. Supporting frame JSON does not register a new key type in [saved designs][keys]. Reject an unsupported
save before writing anything.

## Acceptance checks

- Replace the two negative support assertions in [element types][types] and [decimal series][tests]. Keep a negative
  case such as `NaValue<Guid>`. Extend [tag coverage][tags], [cell cases][cells] and [JSON cases][json]. Account for
  40 series tags and 36 JSON types if this is the next tag. Four 128-bit integer types still lack JSON.
- Test default NA, positive and negative zero, both limits, 28 decimal places, mixed scales, shared arrays, copied
  slices, frame rows, invalid casts, equality and hash codes. Reject missing ordered category keys. Check duplicate
  category and label values across scales.
- Repeat the valid and malformed JSON checks for both option sets, typed and untyped readers, and input split
  across buffers. Round-trip the same files in C# and F#. Test generated serialization in a Native AOT consumer.
- Compare typed iteration, frame row access, memory and read/write rates for complete decimals and wrapped decimals
  at several missing fractions. Measure allocations separately from the size of the retained buffers.

[measured]: ../measurements/src/Axiotypic.Measurements.Numerics/README.md#select-observations
[scalar]: ../core/src/Axiotypic.Core/Text/Json/Serialization/NaValueJsonConverter.cs
[number]: ../numerics/src/Axiotypic.Numerics/Serialization/SeriesJsonScalar.cs
[digits]: ../core/src/Axiotypic.Core/Text/Json/Utf8JsonNumberReader.cs
[builder]: ../numerics/src/Axiotypic.Modeling/DesignMatrixBuilder.cs
[plot]: ../plot/src/Axiotypic.Plot/NumberReader.cs
[keys]: ../numerics/src/Axiotypic.Modeling/SavedKeyType.cs
[types]: ../numerics/test/Axiotypic.Numerics.Tests/Coverage.Series.ElementTypeTests.cs
[tests]: ../numerics/test/Axiotypic.Numerics.Tests/DecimalSeriesTests.cs
[tags]: ../numerics/test/Axiotypic.Numerics.Tests/Coverage.Series.TypeTagTests.cs
[cells]: ../numerics/test/Axiotypic.Numerics.Tests/Coverage.Data.SeriesValueTests.cs
[json]: ../numerics/test/Axiotypic.Numerics.Tests/Serialization/Coverage.Json.Support.cs

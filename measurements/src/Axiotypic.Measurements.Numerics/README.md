# Axiotypic.Measurements.Numerics

Project stored values into series and data frames while retaining the variable definition, output precision,
validity and source row indices. The package references Measurements, DataFrames, Numerics and Statistics. Add
`Axiotypic.Observations` only when consuming recorded batches. C# callers need no F# runtime.

Install it from the Axiotypic feed on feedz.io. It targets .NET 11 and requires `Axiotypic.Measurements`,
`Axiotypic.DataFrames`, `Axiotypic.Numerics` and `Axiotypic.Statistics` at the same version, as every Axiotypic package
shares one version. Update any central pins of them with it. For recorded batches, use `Axiotypic.Observations` at that
version too.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Bind an existing survey column

```csharp
using Axiotypic.Measurements;
using Axiotypic.Measurements.Numerics;
using Axiotypic.DataFrames;

var frequency = Variable.Categorical(
    new DefinitionId("survey.frequency", 1), MeasurementScale.Ordinal,
    new Category<byte>("never", 40, "Never"),
    new Category<byte>("sometimes", 10, "Sometimes"),
    new Category<byte>("often", 70, "Often"));

byte[] codes = [40, 70];
var column = MeasuredColumn.Bind(frequency, codes, name: "frequency");
int[] counts = column.Series.CategoryCounts(); // [1, 0, 1]
byte median = column.Series.CategoryMedian();  // 40, the lower middle category
```

`Bind` copies an array or span and validates every code. Nominal categories are unordered. Ordinal categories retain
their declared ranks. Unused levels remain in the codebook. If display labels repeat, the complete set of labels stays
in the definition and the series has no reversible value-label lookup. Use the stable category keys for matching.

## Select observations

```csharp
using Axiotypic.Measurements;
using Axiotypic.Measurements.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Observations;
using Axiotypic.Values.Units;

var duration = Variable.Quantity(new DefinitionId("practice", 1), MeasurementScale.Ratio,
    KnownUnits.Minute, new NumericDomain<decimal>(0m, 240m));
var first = Observation.RecordQuantity(duration, new ObservationContext("case-1"),
    new DecimalQuantity(90m, KnownUnits.Second));
var second = Observation.Missing(duration, new ObservationContext("case-2"), MissingReason.Declined);
var batch = ObservationBatch.Create(duration, first, second);
var result = MeasuredColumn.Project(batch, "duration", MissingPolicy.Omit);
decimal minuteMean = result.Values.Mean(); // 1.5
var context = batch[result.SourceIndices[0]].Context;
var reason = batch[result.Exclusions[0].SourceIndex].Reason; // Declined
```

A batch exposes its stored values through `IMeasuredValues<T>`. Keep the batch to recover the original context and
missing reasons. Every attempt retains its own source index. A gap in a case list creates no new observation. Establish
the expected population and resolve case, target and attempt identity in the application.

For existing arrays call `MeasuredColumn.Project(definition, values, present, name, policy)`. Both arrays must have
equal length. A false validity bit means the slot is ignored. When you pass a batch or another `IMeasuredValues<T>`
source to `Project`, you can also supply one `selection` bit per source row. The method skips unselected rows before
applying the missing policy. The exclusion report distinguishes unselected rows from omitted missing results.

| Policy | Result for a selected missing row |
| --- | --- |
| `Reject` | Throws `ProjectionException` with the original `SourceIndex`. |
| `Omit` | Reports the exclusion and retains the order of all remaining rows. |
| `Preserve` | Sets the separate `Present` bit to false. Fails if the default placeholder is outside the domain. |

For a string column, the default placeholder is null, so `Preserve` fails at the first selected missing row. Use `Omit`
to keep only the answers.

## Summarize one column

With `Preserve`, a missing answer and a genuine zero can both appear as zero in `Values`. For a summary, use
`PresentValues()`. It checks the `Present` bits, just as pandas `mean(skipna=True)` and R `mean(x, na.rm = TRUE)`
skip missing entries. The mean of 10 and a missing answer is 10. The mean of 10 and a recorded zero is 5.

`PresentValues()` reuses the series when every output row is present. Otherwise it copies just the present values in
source order. Empty and all-missing columns give an empty series. Check its length before calling `Mean()`, which
throws `EmptySequenceException` on empty input. If you already use `Omit`, you can keep calling `Values.Mean()`.

```csharp
var score = Variable.Numeric(new DefinitionId("score", 1), MeasurementScale.Interval,
    new NumericDomain<double>(0, 10));
var column = MeasuredColumn.Project(score, [10.0, 0.0], [true, false], "score", MissingPolicy.Preserve);
double mean = column.PresentValues().Mean(); // 10

var pair = MeasuredColumn.Bind(score, [1.0, 2.0], "score");
bool found = pair.TryObservedQuantile(0.5, out var observed); // true, 1
double interpolated = pair.Values.Quantile(0.5, QuantileMethod.Linear); // 1.5
```

```fsharp
open Axiotypic.Measurements
open Axiotypic.Measurements.Numerics
open Axiotypic.DataFrames
open Axiotypic.Statistics

let score = Variable.Numeric(DefinitionId("score", 1), MeasurementScale.Interval, NumericDomain(0.0, 10.0))
let column = MeasuredColumn.Project(score, [| 10.0; 0.0 |], [| true; false |], "score", MissingPolicy.Preserve)
let mean = column.PresentValues().Mean<float>() // 10

let pair = MeasuredColumn.Bind(score, [| 1.0; 2.0 |], "score")
let found, observed = pair.TryObservedQuantile(0.5) // true, 1
let interpolated = pair.Values.Quantile<float>(0.5, QuantileMethod.Linear) // 1.5
```

`TryObservedQuantile` and the original `TryQuantile` select an observed value. On complete numeric data they use the
rank rule of `QuantileMethod.InvertedCdf` and return the projected type. With `ProjectDouble`, they rank the rounded
values. Use `QuantileMethod.Linear` on a numeric series when you want interpolation.

For ordered categories the declared order determines the rank, even when the codes run backwards. Both Try methods
reject unordered definitions. They return false for an empty ordered column or **any retained missing row**. Project
with `Omit` to get an observed quantile of just the answers.

Call `CategoryCounts()` on the projection to skip missing rows. It returns counts in declaration order, including zeros
for unused categories. Calling it on `Values` alone also counts placeholders. The adapter rejects element types with a
built-in NA value and category codes that are NaN.

## Combine variables

Check identity before projection. In this example, both batches use the same case keys and share a unique record key
for each attempt within a case. If your protocol distinguishes targets, include the target key too. If the keys are
missing or ambiguous, resolve them first. If the order differs, stop or reorder by verified keys and keep a map back
to each original batch. Equal positions alone cannot establish identity.

```csharp
// predictor and response are ObservationBatch<int> with shared attempt keys.
static (string, string) Key(Observation<int> row) =>
    (row.Context.CaseKey, row.Context.RecordKey ?? throw new InvalidOperationException("Missing attempt key."));

if (!predictor.Select(Key).SequenceEqual(response.Select(Key)))
    throw new InvalidOperationException("Case or attempt order differs.");

var x = MeasuredColumn.Project(predictor, "x", MissingPolicy.Omit);
var y = MeasuredColumn.Project(response, "y", MissingPolicy.Omit);
var frame = MeasuredFrame.CreateCompleteCases(x, y);
var indices = frame.Columns[0].SourceIndices;
```

```fsharp
open Axiotypic.Observations

let key (row: Observation<int>) = row.Context.CaseKey, nonNull row.Context.RecordKey
let keys (batch: ObservationBatch<int>) = batch |> Seq.map key |> Seq.toArray
if keys predictor <> keys response then invalidArg "response" "Case or attempt order differs."

let x = MeasuredColumn.Project(predictor, "x", MissingPolicy.Omit)
let y = MeasuredColumn.Project(response, "y", MissingPolicy.Omit)
let frame = MeasuredFrame.CreateCompleteCases(x, y)
let indices = frame.Columns[0].SourceIndices
```

Use the columns in the resulting frame for the model. `CreateCompleteCases` applies one selection across all inputs.
If `x` lacks row 1 and `y` lacks row 2 of four rows, both outputs keep source indices 0 and 3. A row previously
excluded or marked missing in any input becomes `NotSelected` in every output. The frame uses `Reject` and has no
validity columns. Keep the inputs for the original missing reasons.

Use `MeasuredFrame.Create(x, y)` when the projections already have identical source indices and you want to keep any
validity masks. Both factories require equal source lengths and unique output names. Keep successes and trials in
separate count columns.

`Data` contains each value series followed by its optional `<name>.present` series. Keep
`Columns` alongside it for the definition, category keys, storage unit, precision, policy and
index mapping. A plain data frame export does not carry that companion schema.

Decimal values stay exact by default. `ProjectDouble` accepts only numeric decimal domains. It leaves the storage
unit unchanged and always marks the output `Approximate`. Keep the original decimals for exact calculations. Convert
quantities to the intended reference unit before fitting or applying a transformation.

## Use measured results in F#

The same adapter accepts F# arrays and observation batches. This example adds `Axiotypic.Values.FSharp` and
`Axiotypic.Statistics.FSharp` at the same version to check the runtime unit and recover measured seconds before computing
a mean. The result is `None` when no recorded durations remain after omitting missing responses.

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Measurements.Numerics
open Axiotypic.Observations
open Axiotypic.Statistics.FSharp
open Axiotypic.Values.FSharp
open Axiotypic.Values.Units

let meanSeconds (batch: ObservationBatch<decimal>) : decimal<s> option =
    let result = MeasuredColumn.Project(batch, "duration", MissingPolicy.Omit)
    let unit = nonNull result.SourceDefinition.StorageUnit
    let seconds =
        result.Values
        |> Seq.map (fun x -> UnitBindings.inExact UnitBindings.seconds (DecimalQuantity(x, unit)))
        |> Seq.toArray
    if seconds.Length = 0 then None else Some (Measured.meanDecimal seconds)
```

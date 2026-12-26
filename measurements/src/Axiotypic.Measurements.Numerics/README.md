# Axiotypic.Measurements.Numerics

Project stored values into Numerics while retaining the variable definition, output precision,
validity and source row indices. The package references Measurements and Numerics. Add
`Axiotypic.Observations` only when consuming recorded batches. C# callers need no F# runtime.

Install it from the Axiotypic feed on feedz.io. It targets .NET 11 and requires `Axiotypic.Measurements`
and `Axiotypic.Numerics` at the same version, as every Axiotypic package shares one version. Update any
central Numerics pin with it. For recorded batches, use `Axiotypic.Observations` at that version too.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Bind an existing survey column

```csharp
using Axiotypic.Measurements;
using Axiotypic.Measurements.Numerics;
using Axiotypic.Numerics;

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
using Axiotypic.Numerics;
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

A valid zero can have the same stored representation as a placeholder. Apply the validity mask before using the value
series on its own. For a string column, the default placeholder is null, so `Preserve` fails at the first selected
missing row. Use `Omit` to keep only the answers.

Call `CategoryCounts()` on the projection to skip missing rows. It returns counts in declaration order, including zeros
for unused categories. Calling it on `Values` alone also counts placeholders. The adapter rejects element types with a
built-in NA value and category codes that are NaN.

`TryQuantile` requires an ordered numeric or categorical definition. It returns false for an empty column or any
retained missing row. It selects an observed value without interpolation. For example, the median of four values is the
second in order. With `ProjectDouble`, it ranks the rounded values.

## Combine variables

Align source rows by identity, compute one common selection across predictors and responses,
then use that same selection for each projection. `MeasuredFrame.Create(x, y)` checks original
lengths, source indices and unique output names. Equal positions alone cannot prove that two
samples contain the same cases. Keep successes and trials in separate count columns.

`Data` contains each value series followed by its optional `<name>.present` series. Keep
`Columns` alongside it for the definition, category keys, storage unit, precision, policy and
index mapping. A plain Numerics frame export does not carry that companion schema.

Decimal values stay exact by default. `ProjectDouble` accepts only numeric decimal domains. It leaves the storage
unit unchanged and always marks the output `Approximate`. Keep the original decimals for exact calculations. Convert
quantities to the intended reference unit before fitting or applying a transformation.

## Use measured results in F#

The same adapter accepts F# arrays and observation batches. This example adds `Axiotypic.Values.FSharp` and
`Axiotypic.Numerics.FSharp` at the same version to check the runtime unit and recover measured seconds before computing
a mean. The result is `None` when no recorded durations remain after omitting missing responses.

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Measurements.Numerics
open Axiotypic.Observations
open Axiotypic.Numerics.FSharp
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

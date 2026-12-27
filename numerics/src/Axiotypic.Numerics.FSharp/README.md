# Axiotypic.Numerics.FSharp

Use `Frame` to find typed columns and `Measured` with F# arrays whose elements carry units of measure.

## Bind columns

Use `Frame.schema` for a list of fields with different types. The functions take the frame last so that
you can use a pipeline. F# `float` corresponds to C# `double`.

```fsharp
open Axiotypic.Numerics
open Axiotypic.Numerics.FSharp

let site = Col.Named<string>("site")
let hours = Col.Named<float>("hours")
let schema = Frame.schema [ site; hours ]
let visits =
    DataFrame.Create(
        Series.Create([| 0.; 2. |], "hours"),
        Series.Create([| "A"; "B" |], "site")
    )

let report = visits |> Frame.checkExact schema
let columns = visits |> Frame.bind schema
let secondSite = columns.Column(site)[1] // "B"
let mean = visits |> Frame.column hours |> fun times -> times.Mean<float>() // 1
```

`Frame.bind` accepts extra columns. `Frame.bindExact` rejects them. Both require unique, case-sensitive
matches and share the selected series. Use `Frame.columnAt<float> 0` for a repeated or unnamed column.
Bind again after replacing a column. For all mismatches, inspect `report.Issues` before binding.

## Select rows and columns

Use the visits above to keep positive durations and the corresponding weights.

```fsharp
let kept = visits |> Frame.selectRows (hours.Matches(fun h -> h > 0.))
let weights = kept.Apply([| 1.; 3. |]) // [| 3. |]
let durations =
    visits
    |> Frame.selectColumns [ site; hours ]
    |> Frame.takeRows kept
    |> Frame.withColumn (hours.Map("minutes", fun h -> 60. * h))
    |> Frame.dropColumns [ hours ]
    |> Frame.renameColumn site "clinic"
    |> Frame.withSeries (Series.Create(weights, "weight"))
// One row with clinic "B", 120 minutes and weight 3.
```

`Frame.withSeries` accepts a named series. `Frame.withColumn` computes a column from the current input.
Both replace a matching name in place or append a new name. Use `Frame.selectMask` with a Boolean array
or `Frame.takeIndices [| 1; 0; 1 |]` to repeat and reorder rows. `Frame.filterRows` and `Frame.filterMask`
copy the matching rows in input order.

A projection or `Frame.sliceRows` can share values with the original series. Use `Frame.snapshot` to copy
the values, categories and labels before changing the source.

## Arrays with units of measure

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Numerics.FSharp

let times = [| 1.0<s>; 2.0<s>; 3.0<s> |]
let average: float<s> = Measured.mean times
let middle: float<s> = Measured.median times
let spread: float<s> = Measured.standardDeviation times
let variance: float<s^2> = Measured.variance times
let distances = [| 3.0<m>; 6.0<m>; 9.0<m> |]
let correlation: float = Measured.correlation times distances
let speed: float<m/s> = Measured.rate distances[0] times[0]
let precise: decimal<s> = Measured.meanDecimal [| 1M<s>; 1.0000000000000001M<s> |]
```

Each statistical function passes its input arrays to the corresponding `Axiotypic.Numerics` span kernel without copying
them. The same rules apply for empty inputs, sample sizes, NaN and overflow. Variance and standard deviation use the
sample convention. Correlation is Pearson's. Rate uses F# division and rejects zero exposure.

F# units are checked at compile time. A series stores the underlying numeric type and its
JSON carries no unit. Keep the runtime unit definition alongside data when exchanging it.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

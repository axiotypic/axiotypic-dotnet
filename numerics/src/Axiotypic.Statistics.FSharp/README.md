# Axiotypic.Statistics.FSharp

Use `Measured` with F# arrays whose elements carry units of measure. The compiler then checks the unit of each result.

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Statistics.FSharp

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

Each statistical function passes its input arrays to the corresponding `Axiotypic.Statistics` span kernel without copying
them. The same rules apply for empty inputs, sample sizes, NaN and overflow. Variance and standard deviation use the
sample convention. Correlation is Pearson's. Rate uses F# division and rejects zero exposure.

F# units are checked at compile time. A series stores the underlying numeric type and its
JSON carries no unit. Keep the runtime unit definition alongside data when exchanging it.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

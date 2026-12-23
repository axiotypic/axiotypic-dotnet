# Axiotypic.Plot

This library will compose statistical figures from [Numerics](../../../numerics/src/Axiotypic.Numerics/README.md)
data and write them as SVG.
The project is in development and has packaging disabled. It cannot draw a figure yet. The
[implementation plan](../../../docs/plotting-implementation-plan.md) lists the changes that add one, in order.

See the [plotting plan](../../../docs/plotting-plan.md) for the scope and the
[API design](../../../docs/plotting-api.md) for the proposed C# and F# calls.

The `Plot` type will share its name with its namespace. C# code inside another `Axiotypic` namespace, such as
`Axiotypic.Learning`, should put `using Axiotypic.Plot;` after its namespace declaration. Otherwise `Plot` means the
namespace there.

## Hold the data in columns

A column is a figure's own copy of a list of values. Changing the source afterwards does not change the column. The two
columns of a plot can have different types, such as dates and decimals.

```csharp
using System.Collections.Immutable;
using Axiotypic.Numerics;
using Axiotypic.Plot;

DateOnly[] days = [new(2026, 12, 21), new(2026, 12, 22), new(2026, 12, 23)];
var prices = new Series<decimal>([1.5m, 2.5m, 3.5m]);
ImmutableArray<double> readings = [20.5, double.NaN, 21.0];

var x = Column.Copy(days);
var lastTwo = Column.Copy(days.AsSpan(1, 2));
var y = Column.FromSeries(prices);
var shared = Column.Share(readings); // no copy
```

```fsharp
open System
open System.Collections.Immutable
open Axiotypic.Numerics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let days = [| DateOnly(2026, 12, 21); DateOnly(2026, 12, 22); DateOnly(2026, 12, 23) |]
let prices = Series<decimal>([| 1.5m; 2.5m; 3.5m |])
let readings = ImmutableArray.Create(20.5, nan, 21.0)

let x = Column.ofArray days
let lastTwo = Column.ofArray days[1..2]
let y = Column.FromSeries prices
let shared = Column.ofImmutableArray readings // no copy
```

`Share` is the only method that keeps the caller's storage. It takes an `ImmutableArray<T>`, which has no members that
change it. To avoid copying a large array, wrap it with `ImmutableCollectionsMarshal.AsImmutableArray` and never write
to it again.

If the values are objects, such as inner arrays, the column holds the same objects as the source. Do not change them
while the column is in use. This is true of `Copy` too.

A null, a floating-point NaN and the NA of a type such as `NaInt<int>` are missing values. A column keeps them in place,
so every value stays at its original row.

A series can have categories in a set that hides its comparer, such as a wrapper around a set that ignores case.
`FromSeries` rejects the series if a copy would merge two categories or lose the category of a row. Pass the comparer to
`ReadOnlyCategorySet.Create` with the set to avoid this.

## Related libraries

Plot will draw with [Drawing](../../../drawing/src/Axiotypic.Drawing/README.md) and measure labels with
[Typography](../../../typography/src/Axiotypic.Typography/README.md). F# callers will be able to add
[Axiotypic.Plot.FSharp](../Axiotypic.Plot.FSharp/README.md). C# callers need no F# runtime.

# Axiotypic.Plot

This library composes statistical figures from [Numerics](../../../numerics/src/Axiotypic.Numerics/README.md) data. It
will write them as SVG.
The project is in development and has packaging disabled. It can describe a figure but not draw one yet. The
[implementation plan](../../../docs/plotting-implementation-plan.md) lists the changes that add drawing, in order.

See the [plotting plan](../../../docs/plotting-plan.md) for the scope and the
[API design](../../../docs/plotting-api.md) for the proposed C# and F# calls.

## Compose a figure

`Plot` makes a panel with one layer. Add more layers, set the axes, then put the panel in a figure.

```csharp
using Axiotypic;
using Axiotypic.Numerics;
using Axiotypic.Plot;

int[] x = [0, 1, 10];
double[] y = [10, -7, 22];
var domain = new Range<int>(0, 10);
var line = Mark.FittedLine(LinearRegression.Fit(x, y), domain).WithTitle("Least squares").WithKey("fit");

var panel = Plot.Points(x, y)
    .Add(line)
    .WithX(Axis.Linear(domain).WithTitle("Dose"))
    .WithY(Axis.Linear().WithTitle("Response"));
var figure = Figure.Single(panel).WithTitle("Response by dose");

// The same layers, without the short call.
var points = Mark.Points(Column.Copy(x), Column.Copy(y));
var same = Panel.Create(points, line).Equals(Plot.Points(x, y).Add(line)); // true
```

```fsharp
open System
open Axiotypic
open Axiotypic.Numerics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let x = [| 0; 1; 10 |]
let y = [| 10.; -7.; 22. |]
let domain = Range<int>(0, 10)
let fit = LinearRegression.Fit(ReadOnlySpan<int>(x), ReadOnlySpan<float>(y))
let line = Mark.fittedLine fit domain |> Mark.withTitle "Least squares" |> Mark.withKey "fit"

let figure =
    Plot.points x y
    |> Panel.add line
    |> Panel.withX (Axis.linearBetween domain |> Axis.withTitle "Dose")
    |> Panel.withY (Axis.linear |> Axis.withTitle "Response")
    |> Figure.single
    |> Figure.withTitle "Response by dose"

// The same layers, without the short call.
let points = Mark.pointsColumns (Column.ofArray x) (Column.ofArray y)
let same = Panel.create [ points; line ] = (Plot.points x y |> Panel.add line) // true
```

Both languages use the same types, so either can change a figure that the other made. Two figures are equal when they
have the same titles, axes, layers and keys, and equal data.

Layers paint in order, so the last one is on top. A factory rejects columns of different lengths with an
`ArgumentException`.

### Where to put `using`

`Plot` names both a class and its namespace. C# code inside another `Axiotypic` namespace, such as `Axiotypic.Learning`,
should put `using Axiotypic.Plot;` after its namespace declaration. Otherwise `Plot` means the namespace there. Code
outside the `Axiotypic` namespaces can put it at the top of the file as usual.

## Replace a layer by its key

A figure never changes. Every method returns a new one that shares the data it keeps.

```csharp
using Axiotypic.Plot;

var line = Mark.Line(Column.Copy([0, 10]), Column.Copy([1.0, 21.0])).WithKey("fit");
var first = Figure.Single(Plot.Points([0, 1, 10], [10.0, -7.0, 22.0]).Add(line));

// The first figure keeps its line.
var second = first.ReplaceLayer("fit", Mark.Line(Column.Copy([0, 10]), Column.Copy([0.0, 20.0])));
var keys = second.Panels[0].Layers.Select(layer => layer.Key); // layer-1, fit
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let line = Mark.lineColumns (Column.ofArray [| 0; 10 |]) (Column.ofArray [| 1.; 21. |]) |> Mark.withKey "fit"
let first = Plot.points [| 0; 1; 10 |] [| 10.; -7.; 22. |] |> Panel.add line |> Figure.single

// The first figure keeps its line.
let byEye = Mark.lineColumns (Column.ofArray [| 0; 10 |]) (Column.ofArray [| 0.; 20. |])
let second = first |> Figure.replaceLayer "fit" byEye
let keys = [ for layer in second.Panels[0].Layers -> layer.Key ] // layer-1, fit
```

Each layer of a panel has its own key. `Panel.Create`, `Add` and `ReplaceLayer` throw an `ArgumentException` that names
a key used twice. A layer with no key gets one from its place in the panel, such as `layer-1` for the first. Give a key
of your own to a layer that you want to find again after you change the figure.

The new layer takes over the key, unless `WithKey` gave it one of its own.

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
[Typography](../../../typography/src/Axiotypic.Typography/README.md). F# callers can add
[Axiotypic.Plot.FSharp](../Axiotypic.Plot.FSharp/README.md). C# callers need no F# runtime.

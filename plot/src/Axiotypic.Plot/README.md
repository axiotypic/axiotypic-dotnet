# Axiotypic.Plot

This library composes statistical figures from [Numerics](../../../numerics/src/Axiotypic.Numerics/README.md) data and
draws them for SVG.
The project is in development and has packaging disabled. It can draw points, lines and axes, but no text yet. The
[implementation plan](../../../docs/plotting-implementation-plan.md) lists the changes that add the rest, in order.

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

## Check a figure before drawing it

`Prepare` checks the data, finds the limits of each axis and works out the values behind a fitted line. It throws a
`PlotException` that lists every problem in the figure. `TryPrepare` returns the same list without an exception.

```csharp
using Axiotypic.Plot;

var dose = Mark.Points(Column.Copy([0, 1, 10]), Column.Copy(["low", "mid", "high"])).WithKey("dose");
var response = Mark.Line(Column.Copy([0, 10]), Column.Copy([1.0, double.PositiveInfinity])).WithKey("response");
var figure = Figure.Single(Panel.Create(dose, response).WithY(Axis.Linear()));

if (!figure.TryPrepare(out var prepared, out var diagnostics))
{
    // AxisTypeMismatch dose y
    // InvalidData response y 1
    foreach (var diagnostic in diagnostics)
    {
        Console.WriteLine($"{diagnostic.Code} {diagnostic.Layer} {diagnostic.Channel} {diagnostic.Row}");
    }
}
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let dose =
    Mark.pointsColumns (Column.ofArray [| 0; 1; 10 |]) (Column.ofArray [| "low"; "mid"; "high" |])
    |> Mark.withKey "dose"

let response =
    Mark.lineColumns (Column.ofArray [| 0; 10 |]) (Column.ofArray [| 1.; infinity |]) |> Mark.withKey "response"

let figure = Panel.create [ dose; response ] |> Panel.withY Axis.linear |> Figure.single

match Figure.tryPrepare figure with
| Ok _ -> printfn "Ready to draw"
| Error diagnostics ->
    // AxisTypeMismatch dose y
    // InvalidData response y 1
    for diagnostic in diagnostics do
        printfn $"{diagnostic.Code} {diagnostic.Layer} {diagnostic.Channel} {diagnostic.Row}"
```

Test the code of a diagnostic and never its message. Rows count from zero.

| In the data | What `Prepare` does |
| --- | --- |
| A missing value | Leaves out the whole row, so its other value does not change the limits. A line has a gap there. |
| An infinite value | Reports `InvalidData` for each one. If the other value of the row is missing, the row is left out instead. |
| Text, dates, `char`, `bool` or categories | Reports `AxisTypeMismatch`. An axis that is not set is linear, because there is no other kind yet. |
| No rows, no layers or only missing values | Succeeds. An axis with no limits of its own then has none. |
| One distinct value | Sets the limits one step to each side. The step is 1 for zero and for integer types. For other types it is a tenth of the value. |
| Several number types on one axis | Compares them exactly, so `0.1m` and `0.1` are different values. |
| A fixed axis that starts and ends at one value | Reports `InvalidData`. |

A linear axis takes the integer types, `BigInteger`, `Half`, `BFloat16`, `float`, `double`, `NFloat`, `decimal`,
`NaInt<T>` and `NaFloat<T>`. It takes no other type, even one that implements `INumber<T>`, because a conversion might
round it without saying so.

`Prepare` never rounds a value or a limit. A column stays in its own type, and a limit such as 2⁵³ + 1 stays exact. Only
the height of a fitted line is rounded, once, to the nearest `double`. A fit is already in that type. If the domain of the
line has a limit that a `double` cannot hold, the height is calculated at the exact limit. `Predict` would round the limit
first.

`PreparedFigure.Table` finds the table of a fitted line by the key of its layer. The table holds the intercept and the
slope, but has no public members to read them with yet.

## Draw a figure

`Layout` chooses the ticks and the margins for a page of one size. The result has a picture, which
[Drawing](../../../drawing/src/Axiotypic.Drawing/README.md) writes as SVG, and says where each value is on the page.

```csharp
using Axiotypic;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

var panel = Plot.Points([0, 1, 10], [10.0, -7.0, 22.0]).WithX(Axis.Linear(new Range<int>(0, 10)).WithTitle("Dose"));
var prepared = Figure.Single(panel).Prepare();
var style = new TextStyle(DejaVuSans.Regular, 12);

if (prepared.TryLayout(new SizeD(640, 480), style, out var layout, out var diagnostics))
{
    using var file = File.Create("dose.svg");
    SvgWriter.Write(layout.Picture, file);

    // A dose of 1 is a tenth of the way across the plot area.
    var place = layout.Panels[0];
    var share = (place.X!.ToPosition(1) - place.PlotArea.X) / place.PlotArea.Width;
}
else
{
    foreach (var diagnostic in diagnostics)
    {
        Console.WriteLine(diagnostic.Message);
    }
}
```

```fsharp
open System.IO
open Axiotypic
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Typography
open Axiotypic.Typography.Fonts

let prepared =
    Plot.points [| 0; 1; 10 |] [| 10.; -7.; 22. |]
    |> Panel.withX (Axis.linearBetween (Range<int>(0, 10)) |> Axis.withTitle "Dose")
    |> Figure.single
    |> Figure.prepare

let style = TextStyle(DejaVuSans.Regular, 12.)

match prepared |> Figure.tryLayout (SizeD(640., 480.)) style with
| Ok layout ->
    use file = File.Create "dose.svg"
    SvgWriter.Write(layout.Picture, file)

    // A dose of 1 is a tenth of the way across the plot area.
    let place = layout.Panels[0]

    match place.X with
    | Null -> ()
    | NonNull x -> printfn $"{(x.ToPosition 1 - place.PlotArea.X) / place.PlotArea.Width}"
| Error diagnostics ->
    for diagnostic in diagnostics do
        printfn $"{diagnostic.Message}"
```

`Layout` returns the same result, or throws a `PlotException` that lists every problem.

- **Text.** The picture has room for the titles and the tick labels but does not show them yet. The room is an estimate
  from the size of the style, so the font makes no difference yet.
- **Ticks.** They are 1, 2, 2.5 or 5 times a power of ten apart. An axis has 2 to 11 of them. Each one is calculated
  without rounding, so every platform gets the same ticks.
- **Small pages.** If the labels of an axis would touch, the layout tries fewer ticks, up to twice. A page is refused only
  when no step for one axis fits together with any step for the other, or when a title is too long. The layout then
  reports `NotEnoughSpace` for each title and axis that does not fit. A larger page is never refused when a smaller one
  is not.
- **Limits.** A point on a limit is drawn whole, and a point outside the limits is left out. A line is cut where it leaves
  the plot area.
- **Gaps.** A line has a gap at a missing value. A row with a gap on each side is drawn as a dot.
- **Positions.** `ToPosition` takes any number type of a linear axis. It calculates how far along the axis a value is
  without rounding, and then rounds to a `double`.
- **No data.** An axis with no limits has no ticks, and its scale is null.

## Turn an axis round, or a position into a value

`Reversed` runs an axis from its largest value to its smallest, as for a depth below the ground. `ToValue` says which value
is at a position, for example under a pointer. Ask for the type of the data, because a `long` or a `decimal` can hold a
value that a `double` cannot.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

const long Limit = 9007199254740993; // no double has this value
var panel = Plot.Points([1.5, 2.5], [Limit - 1, Limit]).WithY(Axis.Linear().Reversed().WithTitle("Depth"));
var layout = Figure.Single(panel).Prepare().Layout(new SizeD(640, 480), new TextStyle(DejaVuSans.Regular, 12));

var place = layout.Panels[0];
var bottom = place.Y!.ToValue<long>(place.PlotArea.Bottom); // 9007199254740993, at the bottom because the axis is reversed

foreach (var diagnostic in layout.Diagnostics)
{
    Console.WriteLine($"{diagnostic.Code} {diagnostic.Layer} {diagnostic.Channel} {diagnostic.Row}");
}
```

```fsharp
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Typography
open Axiotypic.Typography.Fonts

let limit = 9007199254740993L // no double has this value

let prepared =
    Plot.points [| 1.5; 2.5 |] [| limit - 1L; limit |]
    |> Panel.withY (Axis.linear |> Axis.reversed |> Axis.withTitle "Depth")
    |> Figure.single
    |> Figure.prepare

match prepared |> Figure.tryLayout (SizeD(640., 480.)) (TextStyle(DejaVuSans.Regular, 12.)) with
| Ok layout ->
    let place = layout.Panels[0]

    match place.Y with
    | Null -> ()
    | NonNull y -> printfn $"{y.ToValue<int64> place.PlotArea.Bottom}" // 9007199254740993, at the bottom because it is reversed

    for diagnostic in layout.Diagnostics do
        printfn $"{diagnostic.Code} {diagnostic.Layer} {diagnostic.Channel} {diagnostic.Row}"
| Error diagnostics ->
    for diagnostic in diagnostics do
        printfn $"{diagnostic.Message}"
```

- **Accuracy.** The value is calculated without rounding and then rounded to the nearest one of the type. On a page of up
  to 100,000 units, its own position is within 0.000000001 units of the one that you gave, or as close as the type
  allows.
- **Values that share a position.** A position is a `double`. If two values of a layer differ by far less than the axis
  is long, such as 0 and 1e-30 on an axis from 0 to 1, they can get one position. The figure is still drawn, and
  `PlotLayout.Diagnostics` has one `PrecisionLoss` for each channel of a layer. It names the first two such rows and
  their values. **Rounding noise in ordinary data can cause it**, such as residuals of 0 and 5.6e-17, or a running sum
  of 0.1 beside 0.3. It does not mean that the figure is wrong. To find real problems, test the code of each diagnostic
  and not whether the list is empty.
- **Values that share a point in the file.** SVG has three decimals, so many more values look the same there. Nothing
  reports that.
- **Outside the plot area.** A position there gives a value outside the limits.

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

Plot draws with [Drawing](../../../drawing/src/Axiotypic.Drawing/README.md) and will measure labels with
[Typography](../../../typography/src/Axiotypic.Typography/README.md). F# callers can add
[Axiotypic.Plot.FSharp](../Axiotypic.Plot.FSharp/README.md). C# callers need no F# runtime.

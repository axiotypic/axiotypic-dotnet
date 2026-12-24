# Axiotypic.Plot

This library composes statistical figures from [Numerics](../../../numerics/src/Axiotypic.Numerics/README.md) data and
draws them for SVG.
The project is in development and has packaging disabled. It can draw points, lines, bars, histograms, rules and axes,
but no text yet. The [implementation plan](../../../docs/plotting-implementation-plan.md) lists the changes that add the
rest, in order.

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
| A missing value | Leaves out the whole row, so its other value does not change the limits. A line has a gap there. A missing value that is a [declared category](#compare-categories) is drawn. |
| An infinite value | Reports `InvalidData` for each one. If the other value of the row is missing, the row is left out instead. |
| Text, dates, `char`, `bool` or categories on a linear axis | Reports `AxisTypeMismatch`. An axis that is not set is linear, unless the panel has [bars or counts](#compare-categories). |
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

`PreparedFigure.Table` finds the table of a fitted line, of counts or of a histogram by the key of its layer.
`table.Values<double>("slope")` returns a column in its own type. A wrong name or type throws an `ArgumentException` that
lists the columns or gives the type.

## Compare categories

`Plot.Counts` counts the rows of each category. The bars keep the declared order, and a category with no rows keeps its
place.

```csharp
using Axiotypic.Numerics;
using Axiotypic.Plot;

var stages = Series.Create([70, 40, 70], "stage", CategorySet.CreateOrdered(40, 10, 70))
    .WithValueLabels([new(40, "Started"), new(10, "Practicing"), new(70, "Complete")]);
var counted = Figure.Single(Plot.Counts(stages).WithX(Axis.Category().WithTitle("Stage"))).Prepare();

var table = counted.Table("layer-1");
var keys = table.Values<int>("key"); // 40, 10, 70
var texts = table.Values<string>("text"); // Started, Practicing, Complete
var counts = table.Values<int>("count"); // 1, 0, 2

// Heights that you already have, with a line at the target.
var heights = Plot.Bars(["North", "South"], [2.5m, -1m]).Add(Mark.RuleY(2));
```

```fsharp
open System
open Axiotypic.Numerics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let stages =
    Series.Create([| 70; 40; 70 |], "stage", CategorySet.CreateOrdered(ReadOnlySpan<int>([| 40; 10; 70 |])))

let counted =
    Plot.counts stages
    |> Panel.withX (Axis.category |> Axis.withTitle "Stage")
    |> Figure.single
    |> Figure.prepare

let table = counted.Table "layer-1"
let keys = table.Values<int> "key" // 40, 10, 70
let counts = table.Values<int> "count" // 1, 0, 2

// Heights that you already have, with a line at the target.
let heights = Plot.bars [| "North"; "South" |] [| 2.5m; -1m |] |> Panel.add (Mark.ruleY 2)
```

- **Order.** Declared categories keep their order. Other values are in the order in which they first appear.
- **Ordinal and nominal.** One axis serves both. They differ only in where the order comes from. The bands are evenly
  spaced, because a rank says nothing about distance.
- **One axis, one list.** The first layer on a category axis sets its categories. `Prepare` reports `InvalidData` for a
  category that a later layer adds, and `AxisTypeMismatch` for one of another type.
- **Other marks.** Points and lines can use categories too, on either axis. Give the panel an `Axis.Category()`.
- **Zero.** Bars stand on zero, so the limits include it. A negative bar hangs down from it. If every bar is zero, the
  axis goes from 0 to 1. Fixed limits that leave out zero cut the bars.
- **Missing values.** `Counts` leaves them out, as `CategoryCounts` in Numerics does. If the declared categories list a
  missing value, it is a category like the others, and bars, points and lines draw it too. A row of `Bars` with no height
  has no bar, but its category keeps its place.
- **Repeats.** `Prepare` reports a category that has two bars in one layer. There are no grouped or stacked bars.
- **Labels.** Every category shows its label. If the labels do not fit beside each other, `Layout` reports
  `NotEnoughSpace`. If two categories have the same text, the category itself or its place in the list is added.

## Draw a histogram

You choose the edges of the bins. A bin includes its left edge, and the last bin also includes its right edge.

```csharp
using Axiotypic.Plot;

double[] values = [-3, 0, 1, 1, 2, 4];
var bars = Mark.Histogram(values, Bins.Edges([0, 1, 4]), HistogramScale.Density).WithKey("heights");
var table = Figure.Single(Panel.Create(bars)).Prepare().Table("heights");

var counts = table.Values<int>("count"); // 1, 4
var densities = table.Values<double>("density"); // 1/5, 4/15
var below = table.CountBelow; // 1, for the value -3
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let bars =
    [| -3.; 0.; 1.; 1.; 2.; 4. |]
    |> Mark.histogram (Bins.edges [| 0; 1; 4 |]) HistogramScale.Density
    |> Mark.withKey "heights"

let table = (bars |> Panel.single |> Figure.single |> Figure.prepare).Table "heights"
let counts = table.Values<int> "count" // 1, 4
let densities = table.Values<float> "density" // 1/5, 4/15
let below = table.CountBelow // 1, for the value -3
```

- **Density.** It is the count, divided by the number of values in all bins and by the width of the bin. The areas add up
  to one. Values outside the edges are not part of the total. `CountBelow` and `CountAbove` say how many there are.
- **Exact edges.** Values and edges are compared without rounding, even when they have different types. The decimal `0.1m`
  is below an edge at the double `0.1`, because that double is a little more than a tenth.
- **Missing values.** `Prepare` reports `MissingValue` with the first row and the number of missing values. To leave them
  out of the counts and the densities, pass `MissingValues.Omit` as the last argument. In F#, give it to
  `Mark.histogramColumn`. An infinite value is always reported.
- **Nothing inside the edges.** Each count is 0 and each density is NaN. A density histogram then draws no bars.
- **Limits on an axis.** They change what is shown and never the counts.

`Mark.Rectangles` draws bars whose edges and heights you already have. The bars of one layer are one shape, so no line
shows where two of them meet.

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
- **Bars.** A bar takes 0.8 of the band of its category. The bar of a histogram is as wide as its bin.
- **Gaps.** A line has a gap at a missing value. A row with a gap on each side is drawn as a dot.
- **Positions.** `ToPosition` takes any number type of a linear axis. It calculates how far along the axis a value is without
  rounding, and then rounds to a `double`. Two values that are far closer together than the axis is long can still get one
  position, and nothing reports that yet. There is no way yet to turn a position back into a value.
  On a category axis, use `XCategories` or `YCategories` in place of `X` or `Y`.
- **No data.** An axis with no limits has no ticks, and its scale is null.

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

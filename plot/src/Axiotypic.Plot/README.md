# Axiotypic.Plot

This library composes statistical figures from [series and data frames][dataframes]. See the [paired
gallery][gallery] for working examples of figures, statistics and SVG export in both languages.

Use the bundled [default fonts](#draw-a-figure) or supply a text style. Load only trusted fonts. Titles, category names
on a horizontal axis and legend entries can wrap to three lines. Other labels use one line. Plot declines right-to-left
text, paragraph layout and color fonts. Plot writes SVG. Add [Axiotypic.Plot.Raster][plot.raster] for
[pixels and PNG](#export-a-png).

See the [plotting plan][plotting-plan] for the scope and the [API design][plotting-api] for the reasons behind the calls
and for the calls that are still proposals.

## Compose a figure

Use `Plots` to make a panel. Add layers, set the axes, then put the panel in a figure.

```csharp
using Axiotypic;
using Axiotypic.Statistics;
using Axiotypic.Plot;

int[] x = [0, 1, 10];
double[] y = [10, -7, 22];
var domain = new Range<int>(0, 10);
var line = Mark.FittedLine(LinearRegression.Fit(x, y), domain).WithTitle("Least squares").WithKey("fit");

var panel = Plots.Points(x, y)
    .Add(line)
    .WithX(Axis.Linear(domain).WithTitle("Dose"))
    .WithY(Axis.Linear().WithTitle("Response"));
var figure = Figure.Single(panel).WithTitle("Response by dose");

// The same layers, without the short call.
var points = Mark.Points(x, y);
var same = Panel.Create(points, line).Equals(Plots.Points(x, y).Add(line)); // true
```

```fsharp
open System
open Axiotypic
open Axiotypic.Statistics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let x = [| 0; 1; 10 |]
let y = [| 10.; -7.; 22. |]
let domain = Range<int>(0, 10)
let fit = LinearRegression.Fit(ReadOnlySpan<int>(x), ReadOnlySpan<float>(y))
let line = Mark.fittedLine fit domain |> Mark.withTitle "Least squares" |> Mark.withKey "fit"

let figure =
    Plots.points x y
    |> Panel.add line
    |> Panel.withX (Axis.linearBetween domain |> Axis.withTitle "Dose")
    |> Panel.withY (Axis.linear |> Axis.withTitle "Response")
    |> Figure.single
    |> Figure.withTitle "Response by dose"

// The same layers, without the short call.
let points = Mark.points x y
let same = Panel.create [ points; line ] = (Plots.points x y |> Panel.add line) // true
```

Both languages use the same types. Figure equality compares the title, description, theme, background, choice of legend,
legend placement, grid, sharing settings, axes and layers in paint order. For each layer it includes the data, style,
title, key and whether the caller chose the key. For Q–Q plots the comparison includes the distribution.

Layers paint in order, so the last one is on top. A factory rejects columns of different lengths with an
`ArgumentException`.

Import `Axiotypic.Plot` at the top of the file, including in another `Axiotypic` namespace. The factory is called
`Plots` in both languages.

## Plot residuals against fitted values

The responses 10, −7 and 22 at x = 0, 1 and 10 have fitted values 1, 3 and 21 on the least-squares line
1 + 2x. Each residual is the observed response minus the fitted value. The point at (3, −10) shows that
the second observation lies 10 units below the line.

```csharp
using Axiotypic.Plot;

var panel = Plots.Residuals([1, 3, 21], [9, -10, 1]);
var table = Figure.Single(panel).Prepare().GetTable("residuals");
var errors = table.Values<double>("residual");
```

```fsharp
open Axiotypic.Plot.FSharp

let panel = Plots.residuals [| 1.; 3.; 21. |] [| 9.; -10.; 1. |]
let prepared = panel |> Figure.single |> Figure.prepare
let errors = prepared.GetTable("residuals").Values<float>("residual")
```

With a Numerics `LeastSquaresResult`, call `Plots.Residuals(fit)` or `Plots.residualsOfFit fit`. This uses
the solver's residuals directly. Subtracting rounded predictions from the responses can lose small residuals.
For other models, supply the two aligned sequences yourself. Plot copies the values and leaves their order intact.

The panel draws a horizontal rule at zero behind the points if any pair is complete. For the points alone, use
`Mark.Residuals` in C# or `Mark.residuals` and `Mark.residualsOfFit` in F#. The table has two double columns,
`fitted` and `residual`. A NaN in either coordinate omits the pair. Complete pairs must be finite. `SourceRows`
gives the original index for each pair and `OmittedRows` lists skipped indices. Axis limits can hide a point
without changing the table.

## Replace a layer by its key

A figure never changes. Replacing a layer returns a new figure that shares the unchanged data.

```csharp
using Axiotypic.Plot;

var line = Mark.Line(Column.Copy([0, 10]), Column.Copy([1.0, 21.0])).WithKey("fit");
var first = Figure.Single(Plots.Points([0, 1, 10], [10.0, -7.0, 22.0]).Add(line));

// The first figure keeps its line.
var second = first.ReplaceLayer("fit", Mark.Line(Column.Copy([0, 10]), Column.Copy([0.0, 20.0])));
var keys = second.Panels[0].Layers.Select(layer => layer.Key); // layer-1, fit
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let line = Mark.lineColumns (Column.ofArray [| 0; 10 |]) (Column.ofArray [| 1.; 21. |]) |> Mark.withKey "fit"
let first = Plots.points [| 0; 1; 10 |] [| 10.; -7.; 22. |] |> Panel.add line |> Figure.single

// The first figure keeps its line.
let byEye = Mark.lineColumns (Column.ofArray [| 0; 10 |]) (Column.ofArray [| 0.; 20. |])
let second = first |> Figure.replaceLayer "fit" byEye
let keys = [ for layer in second.Panels[0].Layers -> layer.Key ] // layer-1, fit
```

Each layer has its own key. `Panel.Create`, `Add` and `ReplaceLayer` reject duplicate keys with an `ArgumentException`.
Automatic keys start at the layer's position, such as `layer-1` for the first, and skip numbers already in use. Give a
layer an explicit key to keep it when moving it to another panel.

The new layer takes over the key, unless `WithKey` gave it one of its own.

## Arrange panels in a grid

Give `Figure.Grid` a row count, a column count and panels from left to right, then top to bottom.
By default each panel keeps its own axes, units and legend. Here the bottom left cell is blank.

```csharp
using Axiotypic.Plot;

var height = Panel.Create(Mark.RangeY([1, 2], [10, 20], [15, 25], caps: false).WithKey("limits"))
    .WithY(Axis.Linear().WithTitle("Height (cm)"));
var mass = Panel.Create(Mark.RangeY([1, 2], [3, 4], [5, 6], caps: false).WithKey("limits"))
    .WithY(Axis.Linear().WithTitle("Mass (g)"));
var time = Plots.Line([1, 2], [7, 9]).WithY(Axis.Linear().WithTitle("Time (s)"));
var figure = Figure.Grid(2, 2, height, mass, null, time).WithTitle("Measurements");
var grams = figure.Prepare().GetTable("panel-2", "limits");
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let height =
    Mark.rangeY false [| 1; 2 |] [| 10; 20 |] [| 15; 25 |]
    |> Mark.withKey "limits"
    |> Panel.single
    |> Panel.withY (Axis.linear |> Axis.withTitle "Height (cm)")

let mass =
    Mark.rangeY false [| 1; 2 |] [| 3; 4 |] [| 5; 6 |]
    |> Mark.withKey "limits"
    |> Panel.single
    |> Panel.withY (Axis.linear |> Axis.withTitle "Mass (g)")

let time = Plots.line [| 1; 2 |] [| 7; 9 |] |> Panel.withY (Axis.linear |> Axis.withTitle "Time (s)")
let figure = Figure.grid 2 2 [ Some height; Some mass; None; Some time ] |> Figure.withTitle "Measurements"
let grams = figure.Prepare().GetTable("panel-2", "limits")
```

Both dimensions must be positive. Supply at least one panel. Leave a cell blank with `null` in C# or `None` in F#,
or omit trailing blanks. Cells are equal in size with eight logical units between them. A 1 × 1 grid gives the same
figure as `Figure.Single`. The figure title spans the page.

`Panels` and `PanelKeys` skip blanks. Keys count cells from one, so the keys here are `panel-1`, `panel-2` and
`panel-4`. The summary describes those panels in that order. After layout, `PanelLayout.Bounds` includes the
labels and any local legend. `PlotArea`, `X` and `Y` use positions on the full page.

Both ranges use the key `limits`. Calling `GetTable("limits")` or replacing that layer by key alone throws
`ArgumentException`. `TryGetTable` returns false for an ambiguous key. Pass the panel key first to select a table
or replace a layer with `figure.ReplaceLayer("panel-2", "limits", layer)` or `Figure.replaceLayerIn` in F#.

### Compare panels on common axes

`WithSharedX` and `WithSharedY` work independently. They have no effect on a 1 × 1 grid. In this example the readings
span days 0 through 4 and temperatures from 10 to 18. Both panels use the same limits, including the default margins.

```csharp
using Axiotypic.Plot;

var first = Mark.Line(Column.Copy([0, 2]), Column.Copy([12, 16])).WithKey("sensor").WithTitle("Temperature");
var second = Mark.Line(Column.Copy([1, 4]), Column.Copy([10, 18])).WithKey("sensor").WithTitle("Temperature");
var figure = Figure.Grid(1, 2, Panel.Create(first), Panel.Create(second))
    .WithSharedX().WithSharedY(AxisSharing.Row).WithSharedLegend();
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let sensor x y =
    Mark.lineColumns (Column.ofArray x) (Column.ofArray y)
    |> Mark.withKey "sensor"
    |> Mark.withTitle "Temperature"
    |> Panel.single

let first = sensor [| 0; 2 |] [| 12; 16 |]
let second = sensor [| 1; 4 |] [| 10; 18 |]

let figure =
    Figure.grid 1 2 [ Some first; Some second ]
    |> Figure.withSharedX AxisSharing.Grid
    |> Figure.withSharedY AxisSharing.Row
    |> Figure.withSharedLegend true
```

Choose `AxisSharing.Row`, `Column` or `Grid` to share limits, ticks and margins within each row, each column or the
whole grid. Use `Independent` to restore separate axes. A blank cell contributes nothing. A panel with no data or
axis of its own inherits the scale. Each panel keeps its axis titles.

Supply values in the same units. Number types may differ. Plot combines the observations before expanding a single value
into a range or adding [the margin](#change-the-margin-around-the-data). One panel can set the margin for the group. If
several set it, they must agree. A fixed range on any panel applies to the group and can clip marks in other panels. All
fixed ranges must agree exactly. Use the same scale kind and direction, including any reversal. For categories, use the
same key type, keys, order and labels. Declare the levels in advance if the panels observe different subsets.

`WithSharedLegend` puts one legend below the grid, or [to its right](#place-the-legend). Titled series match by explicit
key, or by title when neither has an explicit key. The first occurrence sets the order, color and noncolor cues. A
series can combine lines and points in one sample. The title, color override and opacity must agree. A line width, a
marker, its size, dashes and a pattern must agree between the layers that can use them. A choice that repeats the
default of the series agrees with it. A layer without a title has no entry and [takes no style](#style-a-layer). Text
layers never appear in a legend, even with a title. Pass `false` to restore local legends. Add `WithLegend(false)` to
match the series and [draw no legend](#fit-a-figure-into-an-app).

An untitled layer used to move the series after it on to the next style, and no longer does. A shared legend that worked
before can therefore fail with `InvalidData` if a series sets its dashes, marker or pattern in one panel only. Remove
that setting, or repeat it in every panel that draws the series.

To compare colors as well, [share the color scale](#share-a-color-bar-across-a-grid).

`TryPrepare` names both panels when sharing fails. A scale or category mismatch gives `AxisTypeMismatch`.
Conflicting directions, margins, fixed ranges, tick requests, series titles or styles give `InvalidData`.

## Choose numeric ticks

A tick marks a value on an axis. This residual plot puts ticks at −10, 0 and 10. The limits leave two units
beyond the outer ticks. The zero line belongs to the residual plot and stays in place if you change the ticks.

```csharp
using Axiotypic;
using Axiotypic.Plot;

var y = Axis.Linear(new Range<int>(-12, 12)).WithTitle("Residual").WithTicks([-10, 0, 10]);
var panel = Plots.Residuals([1, 3, 21], [9, -10, 1]).WithY(y);
var named = y.WithTicks([-10, 0, 10], ["−10", "0", "10"]);
var automatic = named.WithAutomaticTicks();
```

```fsharp
open Axiotypic
open Axiotypic.Plot.FSharp

let y = Axis.linearBetween (Range<int>(-12, 12)) |> Axis.withTitle "Residual" |> Axis.withTicks [| -10; 0; 10 |]
let panel = Plots.residuals [| 1.; 3.; 21. |] [| 9.; -10.; 1. |] |> Panel.withY y
let named = y |> Axis.withTickLabels [| -10; 0; 10 |] [| "−10"; "0"; "10" |]
let automatic = named |> Axis.withAutomaticTicks
```

Supply distinct, increasing, finite numbers in the original units. Reverse the axis to change the display order.
For example, 10 falls halfway between 1 and 100 on a logarithmic axis. Every value must be positive on that
axis and nonnegative on a square-root axis. UTC and category axes reject numeric ticks.

Plot copies both arrays. Generated numbers use the layout culture. Literal labels keep the supplied text, including
the minus sign in this example. Give one distinct, nonblank label per value. If the labels cannot fit, layout reports
`NotEnoughSpace`. Try a wider or taller page, shorter labels or fewer positions.

Ticks never change limits. Plot shows only the ticks within the final limits, including the ends. An axis without
limits shows none. Pass an empty array to hide ticks, for example `y.WithTicks<int>([])` or
`y |> Axis.withTicks ([||] : int array)`. On a shared axis, one request sets the ticks for
the group. If several panels supply them, the positions and labels must agree before clipping.

## Format tick labels

Show a share as a percentage, or give each number the same decimal places. Here the ticks at 0.25 and 0.5 read 25 % and
50 %. The table keeps 0.25 and 0.5.

```csharp
using Axiotypic.Plot;

var share = Axis.Linear().WithTicks([0.25, 0.5]).WithTickFormat(TickFormat.Percent(0));
var panel = Plots.Points([0.25, 0.5], [1, 2]).WithX(share);
var number = share.WithTickFormat(TickFormat.Fixed(2)); // 0.25 and 0.50
var automatic = share.WithTickFormat(TickFormat.Automatic);
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let share = Axis.linear |> Axis.withTicks [| 0.25; 0.5 |] |> Axis.withTickFormat (TickFormat.Percent 0)
let panel = Plots.points [| 0.25; 0.5 |] [| 1; 2 |] |> Panel.withX share
let number = share |> Axis.withTickFormat (TickFormat.Fixed 2) // 0.25 and 0.50
let automatic = share |> Axis.withTickFormat TickFormat.Automatic
```

- **Decimal places.** Give from 0 to 28. For a percentage, they are the places of the percentage itself.
- **Culture.** The layout culture sets the signs, the decimal separator and the place of the percent sign. The invariant
  culture, which is the default, writes 25 % with a space. US English writes 25%. Neither format separates thousands.
- **Automatic ticks.** They go only where the format does not have to round. With one decimal place, an axis from 0 to 1
  can have ticks at 0, 0.5 and 1, but not at 0.25. A logarithmic or square-root axis can use other steps in the original
  units. If there are no such places, layout reports `InvalidData`. Use more decimal places.
- **Chosen ticks.** Their labels are rounded, with halves away from zero. Layout never drops one. If two ticks in view
  would read alike, such as 0.121 and 0.124 as whole percentages, it reports `InvalidData`.
- **Other labels.** Preparation reports `InvalidData` for a format beside literal labels. It reports `AxisTypeMismatch`
  for a number format on a UTC axis and for any format on a category axis.
- **Shared axes.** One panel can set the format for the group. If several set it, they must agree.

### Format dates and times

A UTC axis chooses how much of each date to write. Three ticks on the first of a month read Jan 2024, Feb 2024 and
Mar 2024. Choose a format to show the day as well. The table keeps the original instants and offsets.

```csharp
using System;
using Axiotypic.Plot;

var start = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
DateTimeOffset[] dates = [start, start.AddMonths(1), start.AddMonths(2)];
// 1 Jan 2024, 1 Feb 2024 and 1 Mar 2024
var x = Axis.Utc().WithUtcTicks(dates).WithTickFormat(TickFormat.Date);
var panel = Plots.Points(dates, [1, 2, 3]).WithX(x);
```

```fsharp
open System
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let start = DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero)
let dates = [| start; start.AddMonths 1; start.AddMonths 2 |]
// 1 Jan 2024, 1 Feb 2024 and 1 Mar 2024
let x = Axis.utc |> Axis.withUtcTicks dates |> Axis.withTickFormat TickFormat.Date
let panel = Plots.points dates [| 1; 2; 3 |] |> Panel.withX x
```

| Format | Half past nine on the morning of February 1, 2024 |
| --- | --- |
| `TickFormat.Year` | 2024 |
| `TickFormat.MonthAndYear` | Feb 2024 |
| `TickFormat.Date` | 1 Feb 2024 |
| `TickFormat.Time` | 09:30 |
| `TickFormat.DateAndTime` | 1 Feb 2024 09:30 |

- **Time zone and culture.** Every label is in UTC. The layout culture names the months and sets the separator in a time.
  The order of the parts and the 24-hour clock stay the same. If the culture does not use the Gregorian calendar, the
  labels are invariant.
- **Seconds.** If a tick in view needs seconds or a fraction of one, every time on the axis shows them.
- **Automatic ticks.** Each one is at the start of the year, month or day that its label names. Ticks with times alone span
  less than a day, so no time appears twice. An axis from one midnight to the next has no such ticks, because both ends
  would read 00:00. Layout then reports `InvalidData`. Use `TickFormat.DateAndTime`, or choose ticks such as 06:00, 12:00
  and 18:00.
- **Chosen ticks.** Their labels are cut short, not rounded, so the last evening of 2024 still reads 2024. Layout never
  drops one. If two ticks in view would read alike, it reports `InvalidData`.
- **Other axes.** Preparation reports `AxisTypeMismatch` for one of these formats on any other kind of axis. The rules for
  literal labels and shared axes are the same as for numbers.

## Draw grid lines

A grid line continues a major tick across the plot area, so that a reader can compare observations with it. Here the
horizontal lines pass through the ticks at −10, 0 and 10.

```csharp
using Axiotypic;
using Axiotypic.Plot;

var y = Axis.Linear(new Range<int>(-12, 12)).WithTicks([-10, 0, 10]).WithGridLines();
var panel = Plots.Residuals([1, 3, 21], [9, -10, 1]).WithY(y);
var plain = y.WithGridLines(false);
```

```fsharp
open Axiotypic
open Axiotypic.Plot.FSharp

let y = Axis.linearBetween (Range<int>(-12, 12)) |> Axis.withTicks [| -10; 0; 10 |] |> Axis.withGridLines true
let panel = Plots.residuals [| 1.; 3.; 21. |] [| 9.; -10.; 1. |] |> Panel.withY y
let plain = y |> Axis.withGridLines false
```

An axis has no grid lines by default. A horizontal axis has vertical lines, and a vertical axis has horizontal ones.
They work with automatic and chosen ticks on every kind of axis. An axis without ticks has no lines.

The lines are one unit wide, in a faint tint of the axis color. They lie behind the axes and every layer, so the zero
rule stays on top. The lines stop at the edge of the plot area, so a line at a limit shows only half its width. They
change no limits, ticks, tables or legends. Panels that share an axis choose separately.

## Add minor ticks

A minor tick is a shorter mark without a label. It helps a reader estimate a value between two labels. This dose axis has
labels at 1, 10 and 100, and minor ticks at 2, 5, 20 and 50.

```csharp
using Axiotypic;
using Axiotypic.Plot;

var dose = Axis.Log10(new Range<int>(1, 100)).WithMinorTicks([2, 5, 20, 50]);
var panel = Plots.Points([2, 20, 50], [12, 31, 46]).WithX(dose);
var everyLine = dose.WithGridLines().WithMinorGridLines();
var minorLines = dose.WithMinorGridLines();
var none = dose.WithMinorTicks<int>([]);
```

```fsharp
open Axiotypic
open Axiotypic.Plot.FSharp

let dose = Axis.log10Between (Range<int>(1, 100)) |> Axis.withMinorTicks [| 2; 5; 20; 50 |]
let panel = Plots.points [| 2; 20; 50 |] [| 12; 31; 46 |] |> Panel.withX dose
let everyLine = dose |> Axis.withGridLines true |> Axis.withMinorGridLines true
let minorLines = dose |> Axis.withMinorGridLines true
let none = dose |> Axis.withMinorTicks ([||] : int array)
```

- **Positions.** The rules for [numeric ticks](#choose-numeric-ticks) apply: give distinct, increasing, finite numbers in
  the original units. The ticks follow the scale, so 2 and 20 are equally far from the label before them. UTC axes,
  category axes and the axes of a [surface](#draw-a-surface) reject minor ticks with `AxisTypeMismatch`.
- **Conflicts.** If you place both a major and a minor tick at one value, preparation reports `InvalidData`.
- **Automatic major ticks.** They can move when the page or the data change. Where one meets a minor tick, Plot draws only
  the major tick. Minor grid lines leave out that position too. A difference that is too small to see counts as the same
  place, so a minor tick at `3 * 0.1` or `0.3f` does not double the major tick at 0.3.
- **Everything else stays.** Minor ticks change no limits, labels, margins, tables or major ticks. `WithAutomaticTicks`
  keeps them. Only those within the final limits appear.
- **Grid lines.** `WithMinorGridLines` draws lines like those of [`WithGridLines`](#draw-grid-lines). Each method controls
  its own lines, so an axis can have either kind or both.
- **Shared axes.** One panel can set the minor ticks for the group. If several set them, the positions must agree. Panels
  choose their grid lines separately.

## Compare distances in any direction

By default, each axis fills the space on the page. One unit of x and one unit of y then have different lengths, so a
distance on the page depends on its direction. When both axes use the same unit, call `WithEqualUnits` to give them the
same length. Here a route has legs of 5 km and 10 km. On the page, the second leg is twice as long as the first.

```csharp
using Axiotypic.Plot;

var route = Plots.Line([0, 3, 11], [0, 4, -2])
    .WithX(Axis.Linear().WithTitle("East (km)"))
    .WithY(Axis.Linear().WithTitle("North (km)"))
    .WithEqualUnits();
```

```fsharp
open Axiotypic.Plot.FSharp

let route =
    Plots.line [| 0; 3; 11 |] [| 0; 4; -2 |]
    |> Panel.withX (Axis.linear |> Axis.withTitle "East (km)")
    |> Panel.withY (Axis.linear |> Axis.withTitle "North (km)")
    |> Panel.withEqualUnits true
```

The plot area becomes narrower or lower and moves to the middle of the space that it had. The titles of the axes move
with it. The limits stay the same, so the setting never hides a value. The summary says that the units are equal.
Pass `false` to restore the default.

- **Both axes must be linear.** `Prepare` reports `AxisTypeMismatch` for each category, logarithmic, square-root or UTC
  axis.
- **Very different ranges.** With limits of 0 to 1,000 and 0 to 1, one axis has no room for its labels. Layout then reports
  `NotEnoughSpace`. Set limits that are closer in size, or leave the setting out.
- **Shared axes.** Panels that share an axis keep the same length for it. So one length for a unit holds in all panels with
  the setting that share an axis, directly or through another panel. The panel with the least room sets it. A panel without
  the setting only follows the length of the axis that it shares.

In F#, `MeasuredPlot.withEqualUnits true` compiles only if both axes have the same unit of measure.

## Change the margin around the data

By default, Plot adds 5% of the data range at each end of a continuous axis. Here the doses run from 1 to 3 and the
responses from 2 to 5, so the axes run from 0.9 to 3.1 and from 1.85 to 5.15. The summary and the SVG description give
the limits of the axes. The table keeps the original values.

```csharp
using Axiotypic.Plot;

var panel = Plots.Points([1, 2, 3], [2, 5, 3]);
var usual = Figure.Single(panel);
var tight = Figure.Single(panel.WithX(Axis.Linear().WithMargin(0)).WithY(Axis.Linear().WithMargin(0)));
```

```fsharp
open Axiotypic.Plot.FSharp

let panel = Plots.points [| 1; 2; 3 |] [| 2; 5; 3 |]
let usual = panel |> Figure.single
let tightAxis = Axis.linear |> Axis.withMargin 0.
let tight = panel |> Panel.withX tightAxis |> Panel.withY tightAxis |> Figure.single
```

Pass a share from 0 to 1. With zero, the axis starts and ends at the outermost values.

- **Baselines.** Bars, counts, histograms and areas have no margin beyond their baseline when it is the outermost value.
  Bars of 3 and 5 give 0 to 5.25. Bars of −3 and 5 give −3.4 to 5.4.
- **Cumulative probabilities.** The zero and one of an empirical distribution are values that the line reaches. Both get
  a margin.
- **Nonlinear axes.** The share is of the drawn length: of the decades on a logarithmic axis and of the roots on a
  square-root axis. A square-root axis never goes below zero, and a UTC axis stays within years 1 through 9999.
- **Fixed limits and categories.** The setting has no effect on them.
- **One value.** Data with one distinct value follow [their own rule](#check-a-figure-before-drawing-it).
- **Shared axes.** Plot combines the data of all panels, then adds the margin once.

Limits on linear and UTC axes are exact. A margin on a logarithmic or square-root axis gives a limit that is rounded
to a decimal. It keeps at least six significant digits, both of the limit and of its distance from the data. For doses
from 1 to 1,000, the limits are 0.707946 and 1412.538. Plot then stores the nearest `double` if it keeps those digits,
and otherwise the decimal.

## Check a figure before drawing it

`Prepare` checks the data, finds the axis limits and calculates the layer tables. If it finds a problem, it throws a
`PlotException`. Its `Diagnostics` property lists the problems found. `TryPrepare` returns the same list without throwing.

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

Test the diagnostic code. The message can change. `Row` counts from zero in the input. It is null for a rule, a
calculated count, a contour or a sampled function. For a Q–Q plot it identifies the original observation at that rank.
For a [surface](#draw-a-surface) it is a row of the table, and the panel and the layer are null.

| In the data | What `Prepare` does |
| --- | --- |
| A missing value | Leaves out the whole row, so its other value does not change the limits. A line has a gap there. A mark that calculates a statistic, such as a histogram, a box plot or a violin plot, reports `InvalidData` unless you pass `MissingValues.Omit`. |
| An infinite value | Reports `InvalidData` on a complete row. A box plot and a violin plot also reject infinity on an incomplete row. A sampled function treats a nonfinite result as a gap. Contours and surfaces treat a nonfinite value as missing. |
| Text, dates, `char`, `bool` or categories on a numeric axis | Reports `AxisTypeMismatch`. An axis that you do not set is linear, so dates need `Axis.Utc()`. A series with declared categories gets a category axis by default. |
| No complete rows to draw | Keeps any declared categories and fixed limits. A numeric axis with no limits of its own then has none. |
| One distinct value on a linear axis | Sets the limits one step to each side, with no margin. The step is 1 for zero and for integer types. Otherwise it is a tenth of the absolute value. |
| Several number types on one axis | Compares them exactly, so `0.1m` and `0.1` are different values. |
| A fixed axis that starts and ends at one value | Reports `InvalidData`. |

A numeric axis takes the integer types, `BigInteger`, `Half`, `BFloat16`, `float`, `double`, `NFloat`, `decimal`,
`NaInt<T>` and `NaFloat<T>`. It takes no other type, even one that implements `INumber<T>`, because a conversion might
round it without saying so.

`Prepare` keeps input values and limits exact, including integers such as 2⁵³ + 1. It evaluates a fitted line at the
exact limits and rounds each height once to the nearest `double`. Calling `Predict` would round the limits first.

`PreparedFigure.GetTable` finds the table of a fitted line by the key of its layer. The table holds the intercept and the
slope. Read them with `table.Values<double>("intercept")` and `table.Values<double>("slope")`. For an unknown key
or a layer without a table, `GetTable` throws `ArgumentException`. Use `TryGetTable` to get false and a null table
instead. Both methods reject a null key.

### List the tables

`PreparedFigure.Tables` lists every table with its keys, so you need not know them. This figure has two layers with the
key `sample`. Each has a column called `density`, but of different types.

```csharp
using Axiotypic.Plot;

double[] values = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
var heights = Mark.Histogram(values, Bins.Edges([0d, 5, 10]), HistogramScale.Density).WithKey("sample");
var shape = Mark.Violin(values).WithKey("sample");
var prepared = Figure.Grid(1, 2, Panel.Create(heights), Panel.Create(shape)).Prepare();

foreach (var entry in prepared.Tables)
{
    var table = entry.Table;
    Console.WriteLine($"{entry.PanelKey}, {entry.Key}: {table.RowCount} rows");
    foreach (var name in table.Names)
    {
        Console.WriteLine($"  {name}: {table.GetColumnType(name).Name}");
    }

    // Only the histogram has numbers here. The violin plot has a DensityCurve.
    if (table.TryGetValues<double>("density", out var densities))
    {
        Console.WriteLine(string.Join(", ", densities)); // 0.08, 0.12
    }
}
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let values = [| 1. .. 10. |]

let heights =
    values
    |> Mark.histogram (Bins.edges [| 0.; 5.; 10. |]) HistogramScale.Density
    |> Mark.withKey "sample"

let shape = values |> Mark.violin |> Mark.withKey "sample"
let prepared = Figure.grid 1 2 [ Some(Panel.single heights); Some(Panel.single shape) ] |> Figure.prepare

for entry in prepared.Tables do
    let table = entry.Table
    printfn $"{entry.PanelKey}, {entry.Key}: {table.RowCount} rows"

    for name in table.Names do
        printfn $"  {name}: {table.GetColumnType(name).Name}"

    // Only the histogram has numbers here. The violin plot has a DensityCurve.
    match table.TryGetValues<float> "density" with
    | true, densities -> printfn "%A" (List.ofSeq densities) // [0.08; 0.12]
    | _ -> ()
```

- **Entries.** They follow the order of the panels, then of the layers. Blank cells and layers without a table have none.
  The table of a surface has the key `surface`, and its `PanelKey` is null.
- **Rows.** `RowCount` counts the rows of the table. `SourceRows` can have another length, and is empty for a fitted
  line. A histogram with no observation within its edges has no columns and no rows.
- **Types.** `GetColumnType` returns the type argument that `Values<T>` accepts. It is `double` for fractions, such as a
  density or a median. `HasExactValues` says whether `ExactValues` accepts the column.
- **Types that you do not handle.** A category can have a key of your own type. `GetColumnType` reports it, but
  `TryGetValues<T>` needs the type when you compile. Code that learns it only at run time needs reflection to read the
  values.
- **Missing columns.** `TryGetValues` returns false and an empty array for an unknown name or another type. A base type
  does not match. All these methods reject a null name.

### Cancel a long preparation

A statistic of a large sample, such as an empirical distribution of a million values, can take a while to prepare.
Pass a token to stop it. The default `Figure.Layout(token)`, `WritePng` and `ToBitmap` use their tokens for the
preparation too.

```csharp
using System.Globalization;
using Axiotypic.Plot;

using var source = new CancellationTokenSource(TimeSpan.FromSeconds(30));
var figure = Figure.Single(Plots.Ecdf([3.0, 1.0, 2.0]));

if (figure.TryPrepare(source.Token, out var prepared, out var diagnostics))
{
    var layout = prepared.Layout(new(640, 480), Figure.DefaultTextStyle(), CultureInfo.InvariantCulture, source.Token);
}
```

```fsharp
open System
open System.Threading
open Axiotypic.Plot.FSharp

let describe figure =
    use source = new CancellationTokenSource(TimeSpan.FromSeconds 30.)

    match figure |> Figure.tryPrepareWith source.Token with
    | Ok prepared -> printfn $"{prepared.Summary}"
    | Error diagnostics -> printfn $"{diagnostics.Length} problems"

Plots.ecdf [| 3.; 1.; 2. |] |> Figure.single |> describe
```

- **Result.** A cancellation throws `OperationCanceledException` with your token, from `TryPrepare` too. You get no
  part of the result, and you can prepare the same figure again.
- **Problems.** A cancellation comes before the problems of the figure, even those already found. To get every
  problem, prepare with `CancellationToken.None`.
- **Delay.** Preparation checks the token for each row that it scans, for each tick that you set and in each comparison
  of a sort. It does not check the token inside the density estimate of one category of a violin plot, one call to a
  quantile function or one pass that copies, builds or compares a column. With a large category, the density estimate
  is the longest of these.

## Plot instants on a UTC axis

These forecasts start on February 1, March 1 and April 1 in UTC. The first gap represents 29 days and the next
one 31. Choose a tick at each forecast and let Plot name the months. The table keeps the original offsets,
including the last observation dated March 31 at its source.

```csharp
using System;
using Axiotypic.Plot;

var dates = new[]
{
    new DateTimeOffset(2024, 2, 1, 2, 0, 0, TimeSpan.FromHours(2)),
    new DateTimeOffset(2024, 3, 1, 0, 0, 0, TimeSpan.Zero),
    new DateTimeOffset(2024, 3, 31, 20, 0, 0, TimeSpan.FromHours(-4)),
};
var layer = Mark.RangeY(dates, [1, 2, 3], [3, 4, 5], caps: false).WithKey("forecast");
var panel = Panel.Create(layer).WithX(Axis.Utc().WithTitle("Date").WithUtcTicks(dates));
var figure = Figure.Single(panel);
```

```fsharp
open System
open Axiotypic.Plot.FSharp

let dates =
    [| DateTimeOffset(2024, 2, 1, 2, 0, 0, TimeSpan.FromHours 2.0)
       DateTimeOffset(2024, 3, 1, 0, 0, 0, TimeSpan.Zero)
       DateTimeOffset(2024, 3, 31, 20, 0, 0, TimeSpan.FromHours -4.0) |]

let figure =
    Mark.rangeY false dates [| 1; 2; 3 |] [| 3; 4; 5 |]
    |> Mark.withKey "forecast"
    |> Panel.single
    |> Panel.withX (Axis.utc |> Axis.withTitle "Date" |> Axis.withUtcTicks dates)
    |> Figure.single
```

Use `DateTimeOffset`, a `DateTime` with `Kind` set to `Utc`, or `DateTime64` (Unix milliseconds).
Resolve local and unspecified times before plotting. On a complete row they give `InvalidData`.

Give ticks in increasing UTC order, even on a reversed axis. Two offsets for the same instant count as a duplicate.
Plot copies the arrays and shows only ticks within the final limits. Ticks never extend the limits.

If any visible tick falls between midnights, Plot shows times. It includes dates if the axis spans several UTC days.
To choose what the labels show, [give the axis a format](#format-dates-and-times).
For your own text, use `WithUtcTicks(dates, labels)` or `Axis.withUtcTickLabels dates labels`. Give one distinct,
nonblank label per instant. The last forecast above could read "1 Apr 2024".

Pass an empty array to hide ticks. Use `WithAutomaticTicks()` or `Axis.withAutomaticTicks` to clear the request.
As with [numeric ticks](#choose-numeric-ticks), a request on one shared axis applies to the group.

Lines follow row order and a missing instant breaks a line or band. A single instant gets one second
on either side, clipped to years 1 through 9999. [The margin](#change-the-margin-around-the-data) can put a limit
between two 100 ns ticks. The axis uses that exact limit, and the summary rounds it to the nearest tick.

Equal instants share a position. Column equality also checks the original offset or `DateTime.Kind`
because these can affect the table or determine whether a date is valid.

For fixed inclusive limits use `Axis.Utc(start, end)` or `Axis.utcBetween start finish` with increasing instants.
Use `Reverse()` or `Axis.reverse` to change direction. Call `ToPosition` with any supported instant type.
`FromPositionUtc` returns a `DateTimeOffset` at offset zero, rounded to the nearest 100 ns with ties to even.
Extrapolating beyond the supported dates throws `OverflowException`. The scale preserves 100 ns ticks until
projection to the page. If distinct visible instants round to one position, layout reports `PrecisionLoss`.

## Use a logarithmic or square-root axis

Use a base-10 logarithm for positive values across orders of magnitude. Use a square root for nonnegative
values such as counts. The doses 1, 10 and 100 are equally spaced, as are counts 0, 1, 4 and 9.
The tick labels, summary and range table keep the original units.

```csharp
using Axiotypic;
using Axiotypic.Plot;

var limits = Mark.RangeY([1, 10, 100], [0, 1, 4], [1, 4, 9], caps: false).WithKey("limits");
var panel = Panel.Create(limits)
    .WithX(Axis.Log10().WithTitle("Dose (mg)"))
    .WithY(Axis.SquareRoot(new Range<int>(0, 9)).WithTitle("Count"));
var figure = Figure.Single(panel);
```

```fsharp
open Axiotypic
open Axiotypic.Plot.FSharp

let figure =
    Mark.rangeY false [| 1; 10; 100 |] [| 0; 1; 4 |] [| 1; 4; 9 |]
    |> Mark.withKey "limits"
    |> Panel.single
    |> Panel.withX (Axis.log10 |> Axis.withTitle "Dose (mg)")
    |> Panel.withY (Axis.squareRootBetween (Range<int>(0, 9)) |> Axis.withTitle "Count")
    |> Figure.single
```

Pass a range to either C# factory to fix the limits. In F# use `Axis.log10Between` or `Axis.squareRootBetween`.
Without a range, a single positive value *v* gets limits *v*/10 to 10*v* on a log axis and 0 to 4*v* on a
square-root axis. A lone zero on a square-root axis gets 0 to 1. Missing rows still break lines and bands.

`Prepare` reports `InvalidData` for a limit or complete row outside the scale's mathematical domain, even if
fixed limits would clip the row. This includes zero on a log axis, so use a linear or square-root height axis
for bars, counts and histograms. A histogram's horizontal axis places the bin edges. The bins and densities
stay in data units. `Mark.FittedLine` requires linear axes and reports `AxisTypeMismatch` otherwise.
To draw a curve, sample the fit at enough values and use `Mark.Line`.

The limits map exactly to the ends of the plot. Square-root scales keep nearby values in order. If distinct
observations round to the same position on the page, layout reports `PrecisionLoss`.

`FromPosition<T>` rounds the inverse to the nearest value of the requested type, with ties to even.
Extrapolating below the zero of a square-root scale throws `ArgumentOutOfRangeException`. Extrapolating
more than 1,024 decades past a log limit throws `OverflowException`.

## Draw a figure

Call `figure.WriteSvg(stream)` to draw a 640 by 480 page with text at 12 logical units. The stream stays open.
For another size or font, use `figure.Layout(size, style).WriteSvg(stream)`. Pass a culture after the style to
localize numeric and UTC tick labels.

The default text is in DejaVu Sans. Noto Sans Math supplies mathematical symbols that DejaVu Sans lacks, such as the
letters in `𝑥 ∼ 𝒩(μ, σ²)`. `Figure.DefaultTextStyle(size)` gives the same fonts at another size. A style that you make
with `new TextStyle(face, size)` has only the font that you name, unless you set its `FallbackFaces`.

If you used `PlotSvg.Write`, remove the `Axiotypic.Plot.Svg` import and call `WriteSvg` on the figure or layout.
For a panel, use `Figure.Single(panel).WriteSvg(stream)`.

`figure.Layout()` prepares and draws the default page once. Reuse the layout to write several formats with the same
ticks and margins. To draw at several page sizes, call `figure.Prepare()` once and lay out the result at each size.
`Prepare`, `Layout` and their `Try` forms also have overloads that take a [cancellation token](#cancel-a-long-preparation).
The example uses `TryLayout` to inspect problems and locate a point on the page.

```csharp
using Axiotypic;
using Axiotypic.Drawing;
using Axiotypic.Plot;

var panel = Plots.Points([0, 1, 10], [10.0, -7.0, 22.0]).WithX(Axis.Linear(new Range<int>(0, 10)).WithTitle("Dose"));
var prepared = Figure.Single(panel).Prepare();
var style = Figure.DefaultTextStyle(12);

if (prepared.TryLayout(new SizeD(640, 480), style, out var layout, out var diagnostics))
{
    using var file = File.Create("dose.svg");
    layout.WriteSvg(file);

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

let prepared =
    Plots.points [| 0; 1; 10 |] [| 10.; -7.; 22. |]
    |> Panel.withX (Axis.linearBetween (Range<int>(0, 10)) |> Axis.withTitle "Dose")
    |> Figure.single
    |> Figure.prepare

let style = Figure.DefaultTextStyle 12.

match prepared |> Figure.tryLayout (SizeD(640., 480.)) style with
| Ok layout ->
    use file = File.Create "dose.svg"
    layout.WriteSvg(file)

    // A dose of 1 is a tenth of the way across the plot area.
    let place = layout.Panels[0]

    match place.X with
    | Null -> ()
    | NonNull x -> printfn $"{(x.ToPosition 1 - place.PlotArea.X) / place.PlotArea.Width}"
| Error diagnostics ->
    for diagnostic in diagnostics do
        printfn $"{diagnostic.Message}"
```

`Layout` returns the same result or throws a `PlotException` with the diagnostics.

- **Text.** Typography measures the outlines that Drawing paints. If it declines a label, `UnsupportedLabel` gives the
  text in `Label` and the reason and range in `Text`. With `UnsupportedText.Replace`, check `layout.Diagnostics` for
  replacements. Pass a culture after the style to localize tick labels. SVG coordinates always use a point.
- **Arabic and Persian numbers.** Persian and most Arabic cultures write decimals with U+066B, which Typography
  declines as Arabic script. Signs can also include unsupported characters. `Layout` then reports `UnsupportedLabel`
  for each such tick. Pass `CultureInfo.InvariantCulture`, or replace `NumberDecimalSeparator`, `NegativeSign` and
  `PositiveSign` in a copy of the culture.
- **Long titles.** The layout breaks a figure or axis title that is too long for one line at its spaces, into two or three
  lines of similar length. It uses the fewest lines that fit, and never breaks inside a word or at a no-break space.
  Summaries and tables keep the title as you wrote it.
- **Long category names.** On a horizontal axis, names that do not fit on one line break at spaces, into up to three
  lines. If that is not enough, all the names of the axis turn by 90 degrees and read upward. Names that differ only in
  their spaces turn and do not break, because a break would hide the difference. One-letter names can turn on a very low
  page, where that leaves more height for the plot. Summaries and tables keep the names as you wrote them.
- **Automatic ticks.** Linear ticks are 1, 2, 2.5 or 5 times a power of ten apart. A linear axis with limits has 2 to 11.
  An axis of counts has [whole numbers only](#read-counts-from-the-axis), and can have fewer than 2.
  A logarithmic axis favors powers of ten. A square-root axis favors equally spaced roots.
  Numeric ticks use invariant labels if the culture has a blank minus sign or would give two ticks the same label.
  UTC labels use Gregorian dates and a 24-hour clock. For cultures with another calendar they use invariant formatting.
- **Small pages.** If labels would touch, the layout tries fewer automatic ticks. It keeps every visible
  [numeric tick](#choose-numeric-ticks) or [UTC tick](#plot-instants-on-a-utc-axis) you chose. Layout reports
  `NotEnoughSpace` for each title, legend entry and axis that does not fit, and quotes the text that is too long. A page
  that fits still fits when enlarged, unless the figure [names positions with text](#name-positions-with-text). A
  category axis never drops a label, so many categories need a larger page.
- **Limits.** A point on a limit is drawn whole, and a point outside the limits is left out. A line is cut where it leaves
  the plot area. On every kind of axis the part that stays is where it would be without the limit.
- **Gaps.** A line has a gap at a missing value. A row with a gap on each side is drawn as a dot.
- **Positions.** `ToPosition` takes a supported number on a numeric axis, a zero-based category index on a category axis
  or an instant on a UTC axis. A linear scale calculates the fraction exactly, then rounds to a `double`. If distinct
  values round to the same position, layout reports `PrecisionLoss` once per affected axis. To read a page coordinate,
  use `FromPositionUtc` for instants and `FromPosition<T>` otherwise. Integer results round to the nearest whole number,
  with ties to even. `Axis.Reverse()` reverses the direction without changing the limits.
- **No data.** An axis with no limits has no ticks, and its scale is null.
- **Another renderer.** Pass a `PictureSink` to `layout.Picture.Replay` to
  [draw the figure another way](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing/README.md#draw-it-another-way).
  It receives the key of each panel and layer as a name. A point, bar or rectangle has its zero-based input row as its
  item number. For a counted category or histogram bin, the item number is the row in the layer's table.

### Place the legend

A panel with titled layers has a legend below its plot area. The entries go from left to right, then down, in as many
columns as fit. Put the legend to the right of the plot area to keep the full height of the page for the data.

```csharp
using Axiotypic.Plot;

int[] year = [1, 2, 3];
var north = Mark.Line(year, [10, 12, 14]).WithTitle("Schools in the north");
var south = Mark.Line(year, [11, 15, 14]).WithTitle("Schools in the south");
var figure = Figure.Single(Panel.Create(north, south)).WithLegendPlacement(LegendPlacement.Right);
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let year = [| 1; 2; 3 |]
let north = Mark.line year [| 10; 12; 14 |] |> Mark.withTitle "Schools in the north"
let south = Mark.line year [| 11; 15; 14 |] |> Mark.withTitle "Schools in the south"

let figure =
    Panel.create [ north; south ]
    |> Figure.single
    |> Figure.withLegendPlacement LegendPlacement.Right
```

A legend on the right has one column, or more if the page is too low for all the entries. An entry that does not fit on
one line breaks at spaces, into up to three lines. Entries also break if the legend would otherwise take more than half
of the height of the page, or half of the width on the right. Layout does not shrink or cut an entry. The placement
applies to every panel, and to a [shared legend](#compare-panels-on-common-axes). If there is a color bar too, it goes
between the plot area and the legend.

Before, every legend had one entry in each row. A figure with two or more entries can therefore look different now, with
a higher plot area. `LegendPlacement.Right` gives one entry in each row if the page is high enough.

## Put a figure in a page

Add [Axiotypic.Content][content] to write a figure, a panel or a layout with text and tables around it. Each writer takes
the same calls. HTML holds each figure in an `img` element of its own, so it needs no `idPrefix`. Markdown links to an SVG
file in the directory of `Images`. At a terminal, `ConsoleContentWriter` saves a page with the figure and shows its path.

```csharp
using Axiotypic.Content;
using Axiotypic.Plot;

var figure = Figure.Single(Plots.Points([0, 1, 10], [10.0, -7.0, 22.0])).WithTitle("Response by dose");

HtmlContentWriter.Save("report.html", new HtmlPage("Dose study"), page =>
{
    page.WriteHeading(1, "Dose study");
    page.Write(figure);
});
```

```fsharp
open Axiotypic.Content
open Axiotypic.Plot.FSharp

let figure =
    Plots.points [| 0; 1; 10 |] [| 10.; -7.; 22. |] |> Figure.single |> Figure.withTitle "Response by dose"

HtmlContentWriter.Save(
    "report.html",
    HtmlPage "Dose study",
    fun page ->
        page.WriteHeading(1, "Dose study")
        page.Write figure
)
```

- **Words.** The title goes with the image. A reader who cannot see the image gets the text from `WithDescription`, or
  else `PreparedFigure.Summary`. Plain text shows the title and those words alone.
- **Size and culture.** The image is the one from `figure.WriteSvg`, 640 by 480 with invariant tick labels. For another,
  write `figure.Layout(size, style, culture)`.
- **Problems.** `page.Write(figure)` prepares the figure first, so a figure with a problem throws a `PlotException` before
  the page gets any of it. Labels that do not fit throw too, but only from a writer that needs the image.
- **Tables.** The image's `Data` includes tables for fits, statistics, step lines, sampled functions, contours,
  surfaces, residuals, text labels, ranges, bands, filled areas and grouped or stacked bars. It skips a histogram with no
  observations inside its edges. Plain points, lines and overlay bars have no table. `MaxRows` limits each table,
  including the separate table of outliers.

`figure.ToString()` prepares the figure each time. It gives the title and description as text. If preparation reports
problems, the text lists the first ten.

Check the output before sharing a figure made from sensitive data. The summary can include category labels, column
names and layer keys. A custom description replaces the summary, but the SVG still contains the axis and legend labels.
Writing the figure to a page also supplies its data tables, which can include values and labels outside the visible
limits. Write the layout to omit the tables.

## Put several figures in one HTML page

Every SVG uses names such as `symbol1` for the shapes that it repeats, and each letter of a label is one of them. If you
put two figures inline in one page, a browser looks up each name in the whole page. The second figure then shows letters
from the first. Give each figure a different `idPrefix` to prevent this.

```csharp
using Axiotypic.Plot;

var dose = Figure.Single(Plots.Points([0, 1, 10], [10.0, -7.0, 22.0])).WithTitle("Dose");
var weight = Figure.Single(Plots.Line([1, 2, 3], [61.0, 64.0, 70.0])).WithTitle("Weight");

using var page = File.Create("report.html");
page.Write("<!DOCTYPE html><meta charset=utf-8><title>Report</title>"u8);
dose.WriteSvg(page, idPrefix: "dose-");
weight.Layout().WriteSvg(page, idPrefix: "weight-");
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let dose = Plots.points [| 0; 1; 10 |] [| 10.; -7.; 22. |] |> Figure.single |> Figure.withTitle "Dose"
let weight = Plots.line [| 1; 2; 3 |] [| 61.; 64.; 70. |] |> Figure.single |> Figure.withTitle "Weight"

let writeReport () =
    use page = System.IO.File.Create "report.html"
    page.Write("<!DOCTYPE html><meta charset=utf-8><title>Report</title>"B)
    dose.WriteSvg(page, idPrefix = "dose-")
    weight.Layout().WriteSvg(page, idPrefix = "weight-")

writeReport ()
```

Start a prefix with an ASCII letter, and use only ASCII letters, digits, hyphens and underscores. Files in separate `img`
elements need no prefix. Such an element hides the title and description in the file, so describe the figure in its
`alt` attribute.

## Fit a figure into an app

An app has a background of its own, and often a legend of its own too. `WithBackground` changes the color of the page, and
`WithLegend(false)` hides the legends but keeps the titles of the layers. SVG, PNG and bitmaps all follow both choices.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Plot;

var week = Column.Copy([1, 2, 3]);
var planned = Mark.Line(week, Column.Copy([10, 12, 14])).WithTitle("Planned")
    .WithColor(Colors.SteelBlue).WithDashes(LineDashes.Dashed);
var measured = Mark.Line(week, Column.Copy([11, 15, 14])).WithTitle("Measured")
    .WithColor(Colors.Maroon).WithDashes(LineDashes.Solid);
var figure = Figure.Single(Panel.Create(planned, measured))
    .WithBackground(Colors.Transparent)
    .WithLegend(false);
```

```fsharp
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let week = Column.ofArray [| 1; 2; 3 |]

let planned =
    Mark.lineColumns week (Column.ofArray [| 10; 12; 14 |])
    |> Mark.withTitle "Planned"
    |> Mark.withColor Colors.SteelBlue
    |> Mark.withDashes LineDashes.Dashed

let measured =
    Mark.lineColumns week (Column.ofArray [| 11; 15; 14 |])
    |> Mark.withTitle "Measured"
    |> Mark.withColor Colors.Maroon
    |> Mark.withDashes LineDashes.Solid

let figure =
    Panel.create [ planned; measured ]
    |> Figure.single
    |> Figure.withBackground Colors.Transparent
    |> Figure.withLegend false
```

- **Page.** `Colors.Transparent` leaves the page unpainted, so whatever is behind the figure shows through. A PNG or
  bitmap has clear pixels there. Any other color covers the whole page, including the space between the panels of a grid.
- **Ink.** The [theme](#style-a-layer) still chooses the color of the text, the axes and each series. On a dark
  background use `PlotTheme.Dark`.
- **Outlines.** The outline of a marker, the line between two bins and the light parts of a violin have the color of the
  page. Plot cannot see what is behind a transparent page, so it uses the background of the theme for them. If you know
  the color behind the figure, name that color instead of `Colors.Transparent`.
- **Titles.** Hiding the legend does not change which layers form a series. In a grid with a shared legend, two layers
  with the same title but different keys are [separate series](#compare-panels-on-common-axes). The summary and the
  tables still use the titles. The plot areas take the room of the legend, and a title that is too long for a legend no
  longer stops the layout.
- **Your legend.** Choose the color, dashes and marker of each layer, as here, so that your legend can show the same
  ones. The layout still reports `IndistinctSeries` for two series that look alike without color.

## Select points and bins, pan and zoom

A `ViewState` holds what one view of a prepared figure shows: the selected point or bin, and the visible range of each
axis. It never changes. Each action returns another view, so an app keeps one variable for each view that it shows.

This example zooms one of two views, and selects a bin in the other.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Plot;

var bars = Mark.Histogram<double>([0, 1, 1, 2, 4], Bins.Edges<double>([0, 1, 4]), HistogramScale.Density);
var prepared = Figure.Single(Panel.Create(bars)).Prepare();
var left = ViewState.Create(prepared);
var right = ViewState.Create(prepared);

// A turn of the wheel over the left view.
var layout = left.VisibleFigure.Layout(new SizeD(640, 480), Figure.DefaultTextStyle());
left = left.Zoom(layout, layout.Panels[0].PlotArea.Center, 2);

// A key in the right view.
right = right.Apply(ViewAction.SelectLast);
Console.WriteLine(right.Selection);
```

```fsharp
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let prepared =
    Mark.histogram (Bins.edges [| 0.; 1.; 4. |]) HistogramScale.Density [| 0.; 1.; 1.; 2.; 4. |]
    |> Panel.single
    |> Figure.single
    |> Figure.prepare

let start = View.create prepared

// A turn of the wheel over the left view.
let layout = start.VisibleFigure.Layout(SizeD(640., 480.), Figure.DefaultTextStyle())
let left = start |> View.zoom layout layout.Panels[0].PlotArea.Center 2.

// A key in the right view.
let right = start |> View.apply ViewAction.SelectLast
View.selection right |> Option.iter (printfn "%O")
```

Both print:

```text
panel-1, layer-1, bin 1 (counted from 0): x from 1 (included) to 4 (included), count = 4, density = 4/15, rows 1, 2, 3, 4 (counted from 0).
```

- **Draw a view.** Lay out `VisibleFigure` after each change of the range or the page size, and pass that layout to the
  next pointer action. Another range can need wider labels, or be too short for a fixed tick format such as
  `TickFormat.Year`. Use `TryLayout`, and keep the old view if it returns false. For a highlight, draw over the picture
  at `layout.GetBounds(item)`.
- **Pointer.** `SelectAt`, `Pan` and `Zoom` take positions in units of the page. `SelectAt` chooses the nearest point
  within 8 units, or else the bin under the position. If nothing is there, it clears the selection. `layout.FindItems`
  lists everything at a position, so an app can offer the marks that lie under others.
- **Keys.** `Apply` takes a [ViewAction][view-action], and the app decides which key means which. The actions cover
  selection, panning, zooming and `Reset`. They act on the current panel, which `NextPanel` and `PreviousPanel` change.
- **Selected item.** `Selection` is a `PlotItem` with the keys of the panel and the layer, and the exact values. A point
  has a `Row` in your data, which counts any omitted rows before it. A bin has no `Row`, because no single row stands
  for it. It has a `Bin` and every row that it counts, in `SourceRows`. `ToString` gives a sentence for a screen reader.
- **What can be selected.** Points, including those of residual and Q–Q plots, and the bins of histograms. Only marks
  that are drawn count. An empty bin, a point outside the limits and a layer with no opacity do not.
- **Ranges.** A range only changes what is drawn. The tables, counts, fits and prepared summary stay the same. To leave
  out data, make another figure. An axis of categories does not pan or zoom, and panels that share an axis move
  together.
- **Another figure.** `WithFigure` shows a figure with a changed layer. It keeps the selection only if the layer still
  has the same key and kind, with the same values in the same rows. Otherwise it clears the selection, even if the
  selected row itself did not change. An axis keeps its range only if its kind and its original limits are the same.

`VisibleFigure.Summary` gives the visible limits, and `Figure.Summary` the original ones. See the [sample with two
views][two-views] for a small host.

## Export a PNG

Add the `Axiotypic.Plot.Raster` package to the application. A scale of 2 makes a 1280 × 960 PNG from the 640 × 480 page,
keeping the same ticks, labels and margins. If you already have a [layout](#draw-a-figure), reuse it.

```csharp
using System.IO;
using Axiotypic.Plot;
using Axiotypic.Plot.Raster;

var layout = Figure.Single(Plots.Points([0, 1, 10], [10.0, -7.0, 22.0])).Layout();
using var png = File.Create("dose.png");
layout.WritePng(png, scale: 2);
```

```fsharp
open System.IO
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Raster

let writePng () =
    let figure = Plots.points [| 0; 1; 10 |] [| 10.; -7.; 22. |] |> Figure.single
    let layout = figure.Layout()
    use png = File.Create "dose.png"
    layout.WritePng(png, scale = 2.)

writePng ()
```

`WritePng` leaves the stream open. The page is opaque unless you [choose a transparent
background](#fit-a-figure-into-an-app). For pixels in memory, call `layout.ToBitmap()` and dispose the bitmap after
reading its rows. For one output at the default page size, call `figure.WritePng(stream)` or `figure.ToBitmap()`.
[Drawing.Raster][raster] also accepts a caller-owned buffer. For interactive figures in the browser, use SVG to
avoid rendering a dense bitmap on the UI thread.

### Keep dense points small in SVG

The same package can draw chosen layers as images inside an SVG file. Name the layers by
[key](#replace-a-layer-by-its-key). The labels, axes and other layers stay as shapes. Here the layer with the key
`observations` becomes an image with 300 pixels per inch.

```csharp
using Axiotypic.Plot;
using Axiotypic.Plot.Raster;

static void WriteMixed(PlotLayout layout)
{
    using var svg = File.Create("dose.svg");
    layout.WriteSvg(svg, ["observations"], scale: 300.0 / 96);
}
```

```fsharp
open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.Raster

let writeMixed (layout: PlotLayout) =
    use svg = File.Create "dose.svg"
    layout.WriteSvg(svg, [ "observations" ], scale = 300. / 96.)
```

An image does not always make the file smaller. The [Plot.Raster guide][plot.raster] says when it helps and how to choose
a layer in a single panel.

## Count observations and draw intervals

A histogram takes explicit edges. An observation on an edge belongs to the interval that starts there, except that
the last interval includes both ends. Here the bins have widths 1 and 3. Their densities are 1/5 and 4/15, so the
total area is one. Prepare once to read the counts and draw the bars.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Plot;

double[] values = [0, 1, 1, 2, 4];
double[] edges = [0, 1, 4];
var bars = Mark.Histogram(values, Bins.Edges(edges), HistogramScale.Density).WithKey("heights");
var figure = Figure.Single(Panel.Create(bars)).WithTitle("Heights");
var prepared = figure.Prepare();
var table = prepared.GetTable("heights");
var counts = table.Values<int>("count"); // 1, 4
var densities = table.Values<double>("density"); // 0.2, 0.26666666666666666
var fractions = table.ExactValues("density"); // "0.2", "4/15"
var layout = prepared.Layout(new SizeD(640, 480), Figure.DefaultTextStyle());
using var output = File.Create("heights.svg");
layout.WriteSvg(output);
```

```fsharp
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let bins = Bins.edges [| 0.; 1.; 4. |]
let figure =
    [| 0.; 1.; 1.; 2.; 4. |]
    |> Mark.histogram bins HistogramScale.Density
    |> Mark.withKey "heights"
    |> Panel.single
    |> Figure.single
    |> Figure.withTitle "Heights"

let prepared = Figure.prepare figure
let table = prepared.GetTable("heights")
let counts = table.Values<int>("count") // 1, 4
let densities = table.Values<float>("density") // 0.2, 0.26666666666666666
let fractions = table.ExactValues("density") // "0.2", "4/15"
let layout = prepared.Layout(SizeD(640., 480.), Figure.DefaultTextStyle())

let writeHistogram () =
    use output = System.IO.File.Create "heights.svg"
    layout.WriteSvg(output)

writeHistogram ()
```

Read the original edges with `Values<T>` on "lower" and "upper". Read "density" with `ExactValues` for decimal or
fraction text, or with `Values<double>` for an approximation. A violin plot has a column of the same name that holds
[curves instead of numbers](#read-the-curve-behind-each-violin). `SourceRows` lists the observations in each interval.
`UnderflowRows` and `OverflowRows` list the rows outside the edges. They do not contribute to density. If no observation
falls inside the edges, the table has no columns or source groups. The lists of outside and omitted rows remain available.

For a panel in one call, use `Plots.Histogram(values, bins, scale)` or `Plots.histogram bins scale values`.

`Plots.Counts` and `Mark.Counts` take an array, a column or a series. A series, or a column made from one, keeps its
declared order and includes zero counts. So does a column for which you [set the order](#set-the-order-of-categories).
With no declared categories, as in an array, the order is the first appearance of each value. Blank or repeated category
labels give `InvalidData`.

Counts and histograms reject missing values. To omit them, pass a column and `MissingValues.Omit` to `Counts` or
`Histogram`. The table then lists them in `OmittedRows`.

In F#, `countsArray` takes an array and `countsColumn` takes a column in both `Plots` and `Mark`. `Plots.counts` takes a
series, but `Mark.counts` takes a column, like `Mark.countsColumn`.

### Read counts from the axis

Plot places automatic ticks at whole numbers on a count axis. Counts of 2 and 1 give 0, 1 and 2. The rule
applies when every layer on the axis comes from `Counts`, or from `Histogram` with `HistogramScale.Count`. If you
[choose the ticks](#choose-numeric-ticks), Plot uses your positions instead.

- **Other layers.** One layer of another kind brings back the usual ticks, which can be decimals. That includes a
  `Mark.RuleY`, but not a `Mark.RuleX`, which has no height. Densities, cumulative shares and `Mark.Bars` always have the
  usual ticks, even if every value is an integer.
- **Shared axes.** Panels that share the axis follow the rule together, so every layer in all of them must show counts.
- **Limits.** The rule also holds for limits that you set. If they contain one whole number, the axis has one tick. If they
  contain none, as from 0.2 to 0.8, it has no ticks.
- **Square roots.** On a square-root axis the ticks favor the squares of whole numbers, such as 0, 1, 4 and 9.

### Tell neighboring bins apart

A line in the background color marks each edge between two bins of a histogram, up to the top of the taller one. It is one
unit wide and covers half a unit of each bin. The fill reaches both outer edges.

The line is left out when either of its bins is less than 5 units wide on the page, because the lines would then cover
more than a fifth of that bin. On a page 640 units wide, that happens at about 110 bins of equal width. A larger page brings
the lines back. The line has the opacity of its layer, so it is fainter in a translucent histogram. It never changes the
edges, the counts or the table.

### Draw bars, rectangles and rules

Use `Mark.Bars` for one numeric height per category. Unless stacked, bars start at zero on a linear or square-root
axis. If a nonzero height rounds to the same position as its baseline, the layout reports `PrecisionLoss`.
Use `Mark.Rectangles` for two opposite corners and `Mark.RuleX` or `Mark.RuleY` for a line across the panel.

## Set the order of categories

An array has no list of its possible categories, so an axis shows only those that appear, in order of first appearance.
Use `Column.Categorical` to give the whole list in order. In this example no order is at the "Processing" stage, and the
count keeps a place for it with a height of zero.

```csharp
using Axiotypic.Plot;

string[] order = ["Started", "Processing", "Completed"];
var stages = Column.Categorical(["Completed", "Started", "Completed"], order);
var figure = Figure.Single(Plots.Counts(stages));
var counts = figure.Prepare().GetTable("layer-1").Values<int>("count"); // 1, 0, 2
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let order = [| "Started"; "Processing"; "Completed" |]
let stages = [| "Completed"; "Started"; "Completed" |] |> Column.ofCategorical order
let figure = stages |> Plots.countsColumn MissingValues.Reject |> Figure.single
let counts = (Figure.prepare figure).GetTable("layer-1").Values<int>("count") // 1, 0, 2
```

Layers on one axis, and panels that share one, need the same categories in the same order. Pass the same list to each
column, even if a layer has only some of the categories. Here one layer has no "Processing" row and the other has no
"Started" row.

```csharp
using Axiotypic.Plot;

string[] order = ["Started", "Processing", "Completed"];
var planned = Mark.Points(Column.Categorical(["Completed", "Started"], order), Column.Copy([5, 2]));
var actual = Mark.Points(Column.Categorical(["Processing", "Completed"], order), Column.Copy([4, 6]));
var figure = Figure.Single(Panel.Create(planned, actual));
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let order = [| "Started"; "Processing"; "Completed" |]
let points stages days = Mark.pointsColumns (Column.ofCategorical order stages) (Column.ofArray days)
let planned = points [| "Completed"; "Started" |] [| 5; 2 |]
let actual = points [| "Processing"; "Completed" |] [| 4; 6 |]
let figure = Panel.create [ planned; actual ] |> Figure.single
```

- **Copies.** The column copies both arrays. A later change to either has no effect.
- **Missing keys.** A null, a NaN or the NA of a type such as `NaInt<int>` stays in its row as a
  [missing value](#leave-out-missing-values). It cannot be a category.
- **Text with nulls in F#.** `Column.ofCategorical` does not take a `(string | null) array`. Call
  `Column.Categorical(values, order)` instead.
- **Errors in the call.** `Categorical` throws `ArgumentException` if a category is repeated or missing, or if a value is
  not in the list. The message gives the row of that value. Text must match exactly, including its case.
- **Errors in the figure.** `Prepare` reports `AxisTypeMismatch` if layers on one axis have different categories, order
  or labels. It reports `InvalidData` if two categories have the same text or one is blank.

### Keep a name, labels or a comparer

`Categorical` is a shorter way to make a column from a series with an ordered set. These two columns are equal:

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Plot;

string[] values = ["Completed", "Started"];
string[] order = ["Started", "Processing", "Completed"];

var before = Column.FromSeries(new Series<string>(values).WithCategories(CategorySet.CreateOrdered<string>(order)));
var after = Column.Categorical(values, order);
var same = before.Equals(after); // true
```

```fsharp
open System
open Axiotypic.DataFrames
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let values = [| "Completed"; "Started" |]
let order = [| "Started"; "Processing"; "Completed" |]

let set = CategorySet.CreateOrdered(ReadOnlySpan<string> order)
let before = Column.FromSeries(Series<string>(values).WithCategories set)
let after = Column.ofCategorical order values
let same = before.Equals after // true
```

For several layers, the longer form passes one set to each `WithCategories`, and the shorter form passes one array to each
`Categorical`. The shorter form also accepts a null among text keys. A series of `string` with an ordered set does not.

Keep the series if it has a name for the axis or value labels, or if its set has a comparer, such as one that ignores
case. Keep it too if its set is unordered, made with `CategorySet.Create`. An ordered and an unordered column cannot
share an axis, even if they list the same categories.

## Group bars by category

Give each series its own layer and set `BarLayout.Grouped` on the panel. The morning shift comes
first in each pair. The evening shift took more orders on Tuesday.

```csharp
using Axiotypic.Plot;

string[] days = ["Mon", "Tue", "Wed"];
var morning = Mark.Bars(days, [4, 2, 6]).WithTitle("Morning");
var evening = Mark.Bars(days, [3, 5, 2]).WithTitle("Evening");
var panel = Panel.Create(morning, evening).WithBarLayout(BarLayout.Grouped);
var figure = Figure.Single(panel).WithTitle("Orders by shift");
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let days = [| "Mon"; "Tue"; "Wed" |]
let morning = Mark.bars days [| 4; 2; 6 |] |> Mark.withTitle "Morning"
let evening = Mark.bars days [| 3; 5; 2 |] |> Mark.withTitle "Evening"

let figure =
    Panel.create [ morning; evening ]
    |> Panel.withBarLayout BarLayout.Grouped
    |> Figure.single
    |> Figure.withTitle "Orders by shift"
```

The default, `BarLayout.Overlay`, centers every bar on its category. Grouping gives each bar or count
layer a place in every category. Other marks take no space in the group. To leave gaps, [set the same
order](#set-the-order-of-categories) for each series and pass the columns to `Mark.Bars` or `Mark.barsColumns`.
Without declared levels, the categories must appear in the same order among the complete pairs.

Read `category` and `height` from the prepared table for each grouped bar layer. The columns keep their
original types. `SourceRows` identifies the complete pairs and `OmittedRows` lists the gaps. For a count
layer, read `count` and the source rows that contributed to each category.

## Stack bars by category

Use `BarLayout.Stacked` to add contributions within each category. On Monday both warehouses
gained stock. On Wednesday the gain of four and the loss of one appear on opposite sides of zero.

```csharp
using Axiotypic.Plot;

string[] days = ["Mon", "Tue", "Wed"];
var north = Mark.Bars(days, [3, -2, 4]).WithTitle("North");
var south = Mark.Bars(days, [2, -4, -1]).WithTitle("South");
var panel = Panel.Create(north, south).WithBarLayout(BarLayout.Stacked);
var figure = Figure.Single(panel).WithTitle("Change in stock");
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let days = [| "Mon"; "Tue"; "Wed" |]
let north = Mark.bars days [| 3; -2; 4 |] |> Mark.withTitle "North"
let south = Mark.bars days [| 2; -4; -1 |] |> Mark.withTitle "South"

let figure =
    Panel.create [ north; south ]
    |> Panel.withBarLayout BarLayout.Stacked
    |> Figure.single
    |> Figure.withTitle "Change in stock"
```

Positive and negative values accumulate separately in layer order. A missing pair changes neither total.
Each table keeps the height or count. Read the segment bounds with `table.ExactValues("start")` and
`table.ExactValues("end")`. On Monday the south warehouse adds 2, starting at 3 and ending at 5.

## Draw a step line

Use `StepPosition.End` when each observation applies until the next change. Stock stays at eight
units until hour 2, drops to three, then jumps to twelve at hour 5. The line ends at hour 6.

```csharp
using Axiotypic.Plot;

var panel = Plots.Step([0, 2, 5, 6], [8, 3, 12, 7], StepPosition.End);
var figure = Figure.Single(panel);
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let panel = Plots.step StepPosition.End [| 0; 2; 5; 6 |] [| 8; 3; 12; 7 |]
let figure = Figure.single panel
```

Use `StepPosition.Start` when the later reading describes the interval just completed. The line changes
at the earlier x position. Reversing the axis leaves this choice in data order.

Use `Mark.Step` or `Mark.step` for a layer. For columns in F# use `Plots.stepColumns` or `Mark.stepColumns`.
Complete x positions must increase in numeric or UTC order, even across gaps. A missing x or y breaks the line.
An isolated pair draws a dot. The table keeps the original x and y values, their source indices and the indices
of omitted pairs. The corners of a step add no observations.

## Sample a function

Give a function, a finite increasing domain and a sample count of at least two. The count includes the endpoints.
This example evaluates a triangular density every half unit. The fifth value is the peak at 2.

```csharp
using Axiotypic;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Plot;

var model = new TriangularDistribution(0, 2, 4);
var curve = Mark.Function(model.Density, new Range<double>(0, 4), 9).WithKey("model");
var table = Figure.Single(Panel.Create(curve)).Prepare().GetTable("model");
var density = table.Values<double>("y");
```

```fsharp
open Axiotypic
open Axiotypic.Statistics.Distributions
open Axiotypic.Plot.FSharp

let model = TriangularDistribution(0., 2., 4.)
let curve = Mark.functionCurve (Range<float>(0., 4.)) 9 model.Density |> Mark.withKey "model"
let prepared = curve |> Panel.single |> Figure.single |> Figure.prepare
let density = prepared.GetTable("model").Values<float>("y")
```

Use `Plots.Function` or `Plots.functionCurve` for a panel in one call. To draw the chance of exceeding each value,
pass `model.UpperProbability` directly. A small upper tail can disappear when you subtract the cumulative
probability from one.

The layer checks that the grid positions are distinct doubles before calling the function once at each position
in increasing order. Exceptions propagate immediately. The layer stores the results, so layout and export do not
call the function again. A fixed grid cannot detect a discontinuity between samples.

The table gives the full grid in `x` and the results in `y`. A nonfinite result becomes NaN and breaks the line.
`OmittedRows` lists those zero-based grid indices. There are no input rows in `SourceRows`. The grid counts for the
horizontal limits even when an endpoint is missing. Only finite results contribute to the vertical limits.

## Draw lines of equal value

Use `Mark.Contours` to see how a value changes over two inputs, and where it is lowest or highest. Each line, or
contour, joins the positions where the value equals one level. This example takes the sum of x and y on a small grid. The
tensor has a row for each y and a column for each x.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Plot;

double[] x = [0, 1, 2];
double[] y = [0, 1, 2];
var sums = new ReadOnlyTensorSpan<double>([0, 1, 2, 1, 2, 3, 2, 3, 4], [3, 3]);
var layer = Mark.Contours(x, y, sums, [1.5, 9]).WithKey("sum");
var prepared = Figure.Single(Panel.Create(layer)).Prepare();
var table = prepared.GetTable("sum");
var across = table.Values<double>("x"); // 0, 0.5, 1, 1.5
var up = table.Values<double>("y"); // 1.5, 1, 0.5, 0
var unused = table.EmptyLevels; // 9
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Plot.FSharp

let sumTable () =
    let x = [| 0.; 1.; 2. |]
    let y = [| 0.; 1.; 2. |]
    let sums =
        ReadOnlyTensorSpan<float>([| 0.; 1.; 2.; 1.; 2.; 3.; 2.; 3.; 4. |], ReadOnlySpan [| 3n; 3n |])
    let layer = Mark.contoursAt [| 1.5; 9. |] x y &sums |> Mark.withKey "sum"
    let prepared = layer |> Panel.single |> Figure.single |> Figure.prepare
    prepared.GetTable("sum")
```

You can also give a function, a range for each input and the number of positions along each. The
[error sample](https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/samples/Contours/README.md) draws the error
of a line for each slope and intercept in this way.

```csharp
using Axiotypic.Plot;

var bowl = Mark.Contours((x, y) => (x * x) + (y * y), new(-2, 2), new(-1, 1), 81, 41);
```

```fsharp
open Axiotypic
open Axiotypic.Plot.FSharp

let bowl = Mark.functionContours (Range<float>(-2., 2.)) (Range<float>(-1., 1.)) 81 41 (fun x y -> x * x + y * y)
```

**Between grid positions a line is approximate.** Plot assumes that the value changes at a steady rate from one grid
position to the next. A finer grid brings the line closer to the true one. The grid can miss a narrow peak or dip
that falls between its positions.

- **Levels.** Give finite levels in increasing order. Without them, Plot chooses round levels between the lowest and
  the highest value. The summary lists up to ten levels. In F#, `Mark.contours` and `Mark.functionContours` choose the
  levels, and `Mark.contoursAt` and `Mark.functionContoursAt` take yours.
- **Labels.** Each line has a gap with its level, in the color of the axes. The label of an open line starts from the
  middle, and that of a closed line from the highest point. From there it moves along the line to the first place where
  it covers no other contour and no other label. It can cover other marks, such as points. All levels share one style.
- **Lines without a label.** A label hides at most a third of its line. If a line is too short, or others are too close,
  Plot draws it without a gap. The layout then has one `NotEnoughSpace` warning for the layer, which gives the levels of
  these lines. Use a larger page, smaller text or fewer levels.
- **Long levels.** A label of more than ten characters is rounded to four digits, or to more if two levels would look
  the same. A level of 1/3 reads 0.3333. The table and the summary keep the level itself.
- **Values at a level.** A value equal to a level counts as above it. A ridge at the level, with lower values on both
  sides, is one line.
- **Missing values.** NaN and infinite values are missing. A line stops at the edge of a cell that has a missing corner.
- **Axes.** The grid sets the automatic limits, even where it has no line. Another kind of axis moves the lines on the
  page and leaves the table as it is.
- **Table.** It has a row for each point, with the level, the number of the line, x and y. A line that returns to its
  start repeats its first point. Two crossings that are very close can round to the same x and y. `EmptyLevels` lists
  the levels without a line. `OmittedRows` lists the missing positions, counted along the first row of the grid, then
  the second and so on.
- **Summary.** It gives the lowest and the highest value on the grid and their positions. If several positions share the
  value, it gives the first. The true lowest or highest value can lie between two positions.

## Draw a surface

Use `Plots.Surface` to show the shape of a value over two inputs in one picture. The height of the surface is the value.
This example takes the sum of x and y on a small grid. The tensor has a row for each y and a column for each x.

**To read values, draw [lines of equal value](#draw-lines-of-equal-value) instead.** A surface hides part of itself,
and a reader cannot measure a height well from the page.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Plot;

double[] x = [0, 1, 2];
double[] y = [0, 1, 2];
var sums = new ReadOnlyTensorSpan<double>([0, 1, 2, 1, 2, 3, 2, 3, 4], [3, 3]);
var surface = Plots.Surface(x, y, sums)
    .WithZ(Axis.Linear().WithTitle("Sum"))
    .WithView(turn: 60, elevation: 40);
var prepared = Figure.Single(surface).Prepare();
var heights = prepared.GetTable("surface").Values<double>("z"); // 0, 1, 2, 1, 2, 3, 2, 3, 4
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Plot.FSharp

let heightTable () =
    let x = [| 0.; 1.; 2. |]
    let y = [| 0.; 1.; 2. |]
    let sums =
        ReadOnlyTensorSpan<float>([| 0.; 1.; 2.; 1.; 2.; 3.; 2.; 3.; 4. |], ReadOnlySpan [| 3n; 3n |])
    let surface =
        Plots.surface x y &sums
        |> SurfacePanel.withZ (Axis.linear |> Axis.withTitle "Sum")
        |> SurfacePanel.withView 60. 40.
    let prepared = surface |> Figure.ofSurface |> Figure.prepare
    prepared.GetTable("surface")
```

You can also give a function, a range for each input and the number of positions along each. The
[error sample](https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/samples/Surface/README.md) draws the error
of a line for each slope and intercept in this way. In F#, use `Plots.surfaceFunction`.

- **A panel of its own.** `Plots.Surface` returns a `SurfacePanel`, which holds one surface and three axes. It takes no
  other layers, and a grid of panels cannot hold it. `Figure.Single` makes a figure from it, or `Figure.ofSurface` in
  F#. `Figure.Surface` returns the surface, and `Figure.Panels` is empty.
- **View.** `WithView` takes two angles in degrees. At a turn of 0, x runs to the right and y runs away from you. A
  positive turn moves the box clockwise, seen from above. The elevation is the height of your eye above the floor, from
  0 up to but not including 90. Both are 30 by default. Try another view if the surface hides the part that matters.
- **Axes.** Use linear, logarithmic or square-root axes, in either direction. The grid sets the limits of x and y with
  no margin. The z axis has the usual margin of 5%. The box always has a faint line at each tick.
- **Fixed limits.** They cut the surface where it leaves the box. If fixed z limits leave out a value, the layout has
  one `OutsideLimits` warning. Its message names the value farthest outside and counts the others.
- **Labels.** Plot uses fewer ticks when labels would touch, but it keeps every tick from `Axis.WithTicks`. An axis that
  points toward you has no room for its labels, and layout then reports `NotEnoughSpace` with the channel `x`, `y` or
  `z`. Choose another view or a larger page.
- **Missing values.** NaN and infinite values are missing. A cell with a missing corner is a hole.
- **Table.** `GetTable("surface")` has a row for each grid position, with columns `x`, `y` and `z`. All x positions for
  the first y come first. `OmittedRows` lists the rows with a missing value.
- **Summary.** It gives both angles, and the lowest and highest values with their positions. It finds these even when
  the surface hides them. The true lowest or highest value can lie between two positions.
- **Color.** `WithColor` takes one opaque color. The lines on the surface are a darker shade of it.
- **Large grids.** The surface is exact only at the grid positions, and a finer grid brings it closer to the function. A
  grid of 201 by 201 positions draws as a PNG. From about 240 by 240, the PNG writer can throw
  `InvalidOperationException`. Write an SVG or use fewer positions.

## Read an empirical cumulative distribution

How many readings are at or below 2? In this sample, three out of six. The two readings of 2 make one jump from 1/6 to
1/2. The curve stays at 1/2 until it reaches 4. The margin beside the smallest and largest readings shows the start of
the tails at zero and one. Extend the horizontal limits to show more of them.

```csharp
using Axiotypic.Plot;

var curve = Mark.Ecdf([4, 1, 2, 2, 4, 4]).WithKey("readings");
var figure = Figure.Single(Panel.Create(curve));
var table = figure.Prepare().GetTable("readings");
var probabilities = table.ExactValues("probability");
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let curve = Mark.ecdf [| 4; 1; 2; 2; 4; 4 |] |> Mark.withKey "readings"
let figure = curve |> Panel.single |> Figure.single
let table = (Figure.prepare figure).GetTable("readings")
let probabilities = table.ExactValues("probability")
```

Use `Plots.Ecdf` or `Plots.ecdf` for a single layer. The table has a row for each distinct `value` in increasing
order. The `count` and `SourceRows` describe just that jump. Here `SourceRows[1]` holds rows 2 and 3.
The `probability` includes all the rows up to and including the jump. Read it as an exact fraction or decimal
with `ExactValues`, or as an approximation with `Values<double>`.

An empty sample has no jumps or limits. A constant sample jumps to one. A logarithmic probability axis cannot
show zero. Preparation rejects that axis and infinite readings.

To omit missing readings, pass a column and `MissingValues.Omit` to `Mark.Ecdf` or use
`Mark.ecdfColumn MissingValues.Omit`. The table lists their indices in `OmittedRows`.

## Draw box plots

Compare samples with one vertical box per observed category. Omit the category argument for a single box labeled
`Sample`. For a panel in one call use `Plots.BoxPlot` in C# or `Plots.boxPlot` and `Plots.boxPlotBy` in F#.

```csharp
using Axiotypic.Plot;

var waits = Mark.BoxPlot([2, 3, 4, 5, 14]).WithKey("wait");
var table = Figure.Single(Panel.Create(waits)).Prepare().GetTable("wait");
var median = table.ExactValues("median")[0]; // "4"
var row = table.OutlierRows[0][0]; // 4
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let waits = Mark.boxPlot [| 2; 3; 4; 5; 14 |] |> Mark.withKey "wait"
let prepared = waits |> Panel.single |> Figure.single |> Figure.prepare
let table = prepared.GetTable("wait")
let median = table.ExactValues("median")[0]
let row = table.OutlierRows[0][0]
```

For [grouped samples][box-plots], pass categories
first with `Mark.BoxPlot(categories, values)` or `Mark.boxPlotBy categories values`. The axis follows the declared
category order or the first appearance of each category. Unused declared levels keep their ticks. A missing category
or value fails preparation by default. Pass columns and `MissingValues.Omit` to `Mark.BoxPlot` or use
`Mark.boxPlotColumn` or `Mark.boxPlotByColumns` in F# to record incomplete rows in `OmittedRows` and leave them out.

Each table row gives the `category`, `count` and `method` (`QuantileMethod.Linear`). The five positions are
`lowerWhisker`, `lowerQuartile`, `median`, `upperQuartile` and `upperWhisker`. Read them with `ExactValues` for
exact text or `Values<double>` for rounded numbers. Quartiles interpolate at 25%, 50% and 75% of the way from the
first sorted observation to the last, counting ties. Interpolation and comparisons use exact fractions of the input
values, including binary floating-point values.

The table gives the outermost observations within 1.5 times the interquartile range of the box, including either
fence. A whisker appears only when that observation lies beyond the box edge. For example, with 0, 10, 11 and 12,
the lower quartile is 7.5 and 0 is an outlier. The table keeps 10 as the first observation inside the fences.
It lies inside the box, so there is no lower whisker to draw.

A single value or a constant sample gives one line at the median. With zero interquartile range, every different
value is an outlier. `SourceRows` lists all the original indices for each box.
`OutlierRows` lists just the outliers in input order. For observations of type `T`, read their values in that same
order with `Values<ImmutableArray<T>>("outliers")` from `System.Collections.Immutable`.

## Draw violin plots

A violin shows the shape of a sample as well as its middle. The outline is a smooth estimate of how densely the values
lie at each height, drawn on both sides of the center. It is the [density curve][density] from Statistics.

```csharp
using Axiotypic.Statistics;
using Axiotypic.Plot;

string[] routes = [.. Enumerable.Repeat("North", 10), .. Enumerable.Repeat("South", 10)];
double[] onTime = [0, 0, 0.05, 0.1, 0.1, 0.2, 0.3, 0.5, 0.9, 1, 0.4, 0.5, 0.5, 0.6, 0.6, 0.6, 0.7, 0.7, 0.8, 0.9];
var options = new ViolinOptions
{
    Scale = ViolinScale.EqualArea,
    Density = new KernelDensityOptions { Lower = 0, Upper = 1 },
};
var shares = Mark.Violin(routes, onTime, options).WithKey("shares");
var table = Figure.Single(Panel.Create(shares)).Prepare().GetTable("shares");
var bandwidth = table.Values<double>("bandwidth")[0]; // about 0.164
```

```fsharp
open Axiotypic.Statistics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let routes = Array.append (Array.replicate 10 "North") (Array.replicate 10 "South")
let onTime =
    [| 0.; 0.; 0.05; 0.1; 0.1; 0.2; 0.3; 0.5; 0.9; 1.; 0.4; 0.5; 0.5; 0.6; 0.6; 0.6; 0.7; 0.7; 0.8; 0.9 |]
let options =
    ViolinOptions(Scale = ViolinScale.EqualArea, Density = KernelDensityOptions(Lower = 0., Upper = 1.))
let shares = Mark.violinByWith options routes onTime |> Mark.withKey "shares"
let prepared = shares |> Panel.single |> Figure.single |> Figure.prepare
let bandwidth = prepared.GetTable("shares").Values<float>("bandwidth")[0]
```

Leave out the options for equal areas and no limits. Leave out the categories for a single sample. `Plots.Violin` in C#
and `Plots.violinBy` in F# make the panel in one call. Categories and missing values follow the rules for box plots.

- **Equal areas.** With `ViolinScale.EqualArea`, the default, the same width means the same density in every category.
  The highest density in the layer fills four fifths of its category. One narrow sample can make the others look thin.
- **Equal widths.** With `ViolinScale.EqualWidth`, every shape has the same greatest width. Compare the shapes, and not
  their widths. The page does not show which scale you chose, so say so in the title. The summary and the table do.
- **One layer.** The scale covers one layer. Do not compare widths between layers or panels.
- **Limits.** Without limits, a shape goes four bandwidths beyond the values and can show shares below 0 or above 1. Set
  the limits that the quantity has. No shape goes beyond them, and its area stays the same. A value outside them fails
  preparation.
- **Bandwidth.** This sets how smooth the outline is. By default a rule chooses one for each category. Set
  `Density.Bandwidth` to use one for all.
- **Median and quartiles.** The dot marks the median, and the bar covers the middle half of the values. They come from
  the values, as in a box plot, and not from the curve. The bar can be wider than a thin part of the shape.
- **Few values.** A category with fewer than ten values, or with equal values only, shows each value as a point. Equal
  values stand side by side, and a long row overlaps to stay in its category. The shape of so few values is mostly
  chance. Even with a hundred values, a small bump can be chance too.
- **Axes.** The vertical axis must be linear. On another scale, equal areas would not look equal.

### Read the curve behind each violin

The table has a row for each category. Its `density` column holds a `DensityCurve`, and not a number as in the
[table of a histogram](#count-observations-and-draw-intervals). Here North has ten values and South has three.

```csharp
using Axiotypic.Plot;
using Axiotypic.Statistics;

string[] routes = [.. Enumerable.Repeat("North", 10), .. Enumerable.Repeat("South", 3)];
double[] waits = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 4, 5, 7];
var table = Figure.Single(Plots.Violin(routes, waits)).Prepare().GetTable("layer-1");
var shapes = table.Values<string>("shape"); // "density", "points"
var bandwidths = table.Values<double>("bandwidth"); // about 1.72, then NaN
var widths = table.Values<double>("width"); // 0.8, NaN
var curves = table.Values<DensityCurve>("density");

for (var row = 0; row < table.RowCount; row++)
{
    if (shapes[row] == "density")
    {
        var peak = curves[row].Heights.ToArray().Max();
        Console.WriteLine($"The density near {curves[row].Mode:F1} is {peak:F3}."); // 5.5 and 0.100
    }
    else
    {
        Console.WriteLine(curves[row].Points.IsEmpty); // True
    }
}
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Statistics

let routes = Array.append (Array.replicate 10 "North") (Array.replicate 3 "South")
let waits = [| 1.; 2.; 3.; 4.; 5.; 6.; 7.; 8.; 9.; 10.; 4.; 5.; 7. |]
let prepared = Plots.violinBy routes waits |> Figure.single |> Figure.prepare
let table = prepared.GetTable("layer-1")
let shapes = table.Values<string>("shape") // "density", "points"
let bandwidths = table.Values<float>("bandwidth") // about 1.72, then NaN
let widths = table.Values<float>("width") // 0.8, NaN
let curves = table.Values<DensityCurve>("density")

for shape, curve in Seq.zip shapes curves do
    if shape = "density" then
        let peak = curve.Heights.ToArray() |> Array.max
        printfn $"The density near {curve.Mode:F1} is {peak:F3}." // 5.5 and 0.100
    else
        printfn $"{curve.Points.IsEmpty}" // True
```

- **Shape.** Read `shape` first. It is `density` for a category with an outline, and `points` for one that shows each
  value as a point.
- **Density.** `Values<DensityCurve>("density")` gives a curve for every row. `Points` has positions on the vertical
  axis, and `Heights` has the density at each one. `Values<double>` and `ExactValues` throw `ArgumentException` for this
  column. For `points`, the curve is empty. Its `Points` and `Heights` have no elements, and its `Bandwidth` and `Mode`
  are NaN.
- **Bandwidth.** This is the bandwidth of the curve, in the unit of the values. It is NaN for `points`, even if you set
  `Density.Bandwidth`.
- **Width.** This is the greatest width of the shape, as a fraction of the space for a category. It is not a density. Where
  the density is half its greatest height, the shape is half as wide. The width is that of the whole shape, before the
  limits of the vertical axis cut it. If they hide the widest part, what you see is narrower. It is NaN for `points`.
- **Other columns.** The `count`, `lowerQuartile`, `median` and `upperQuartile` come from the values, so they are there
  for both shapes. Read the quartiles and the median with `Values<double>` or `ExactValues`. The `scale` is a
  `ViolinScale`, and the `method` is a `QuantileMethod`. `SourceRows` lists the original indices for each category.

## Compare sample and theoretical quantiles

A Q–Q plot compares sorted observations with the quantiles of a continuous distribution. The horizontal coordinate
comes from the distribution. The vertical coordinate is the observation in its original numeric type. Give the
distribution and its parameters explicitly. Plot does not estimate them from the data.

```csharp
using Axiotypic.Statistics.Distributions;
using Axiotypic.Plot;

var scores = Mark.QqPlot([1, 0, -1, 0], NormalDistribution.Standard).WithKey("scores");
var table = Figure.Single(Panel.Create(scores)).Prepare().GetTable("scores");
var probabilities = table.ExactValues("probability");
var quantiles = table.Values<double>("theoretical");
var observations = table.Values<int>("observed");
```

```fsharp
open Axiotypic.Statistics.Distributions
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let scores = Mark.qqPlot NormalDistribution.Standard [| 1; 0; -1; 0 |] |> Mark.withKey "scores"
let prepared = scores |> Panel.single |> Figure.single |> Figure.prepare
let table = prepared.GetTable("scores")
let probabilities = table.ExactValues("probability")
let quantiles = table.Values<float>("theoretical")
let observations = table.Values<int>("observed")
```

For zero-based rank i among n included observations, the probability is (i + 0.5) / n. Here the probabilities are
1/8, 3/8, 5/8 and 7/8. The two zeros have different horizontal positions. Each `SourceRows` entry holds one
original index. In this example the indices are 2, 1, 3 and 0. The probabilities are exact fractions and
the distribution supplies quantiles as doubles.

Use `Plots.QqPlot` or `Plots.qqPlot` to make a panel in one call. Missing observations fail preparation by default.
To omit them, pass a column and `MissingValues.Omit` to `Mark.QqPlot` or `Mark.qqPlotColumn`. The table lists
the skipped indices in `OmittedRows`. An empty sample has no points. A single observation pairs with the median.
Preparation rejects infinite observations and nonfinite theoretical quantiles.

## Style a layer

Use thin, translucent strokes for simulated curves and draw the observations last. Each call returns a new layer with
the same data. Repeating a call replaces its previous setting.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Plot;

var day = Column.Copy([1, 2, 3]);
var simulated = Mark.Line(day, Column.Copy([2, 4, 3])).WithTitle("Simulated")
    .WithColor(Colors.SteelBlue).WithOpacity(0.5).WithLineWidth(1);
var observed = Mark.Line(day, Column.Copy([1, 3, 5])).WithTitle("Observed")
    .WithColor(Colors.Maroon).WithLineWidth(3);
var figure = Figure.Single(Panel.Create(simulated, observed));
```

```fsharp
open Axiotypic.Drawing
open Axiotypic.Plot.FSharp

let day = Column.ofArray [| 1; 2; 3 |]

let simulated =
    Mark.lineColumns day (Column.ofArray [| 2; 4; 3 |])
    |> Mark.withTitle "Simulated"
    |> Mark.withColor Colors.SteelBlue
    |> Mark.withOpacity 0.5
    |> Mark.withLineWidth 1.

let observed =
    Mark.lineColumns day (Column.ofArray [| 1; 3; 5 |])
    |> Mark.withTitle "Observed"
    |> Mark.withColor Colors.Maroon
    |> Mark.withLineWidth 3.

let figure = Panel.create [ simulated; observed ] |> Figure.single
```

| Setting | Applies to | Values and default |
| --- | --- | --- |
| `WithColor` | All marks, except points with [color values](#color-points-by-a-number) | `Rgba32` with straight alpha, 0 to 255 per channel. Text and untitled rules use the axis color by default. An explicit color stays the same in both themes. |
| `WithOpacity` | All marks | A finite factor from 0 to 1 inclusive, default 1. At 0 the layer still contributes to the axes, legend and tables. |
| `WithLineWidth` | Lines, step lines, fitted lines, sampled functions, contours, ECDFs, ranges, box plots and rules | A finite width in logical page units, greater than 0 and at most 8, default 2. Other marks reject a line width. |
| `WithDashes` | The same marks as `WithLineWidth` | A `LineDashes`: `Solid`, `Dashed`, `Dotted`, `LongDashed`, `DashDot` or `DashDotDot`. The caps of a range and the crossbars of a box plot stay solid. |
| `WithMarker` | Points, residuals, Q–Q plots and the outliers of box plots | A `MarkerShape`: `Disc`, `Square`, `Triangle`, `Diamond`, `InvertedTriangle` or `Cross`. |
| `WithMarkerSize` | The same marks as `WithMarker` | The diameter in logical page units of a disc with the same area, greater than 0 and at most 16, default 6. |
| `WithFillPattern` | Bars, counts, histograms and rectangles | A `FillPattern`: `Plain`, `RisingLines`, `FallingLines`, `Dots`, `CrossedLines` or `HorizontalLines`. Bands and areas are always plain and reject a pattern. |
| `WithTextPlacement` | [Text labels](#name-positions-with-text) | `Above` by default, or `Below`, `Left`, `Right` or `Center`. The distance must be finite and nonnegative. It defaults to 6 logical units. `Center` ignores it. |

By default the order of the titled series in a panel sets their markers, dashes and patterns. The table lists these
six styles in order. They let a reader match a mark to its name in the legend without color.

Text layers and untitled rules take no series color or style. Other layers without a title take a color and no style.
Their lines are solid, their points are discs and their fills are plain, unless you set them. Two such layers of one
kind then differ only in color. If a reader must tell them apart, give them titles.

The six series colors repeat. If six untitled lines come before a titled line, that line and the first one are both
solid and have the same color. The legend sample then matches both, and layout does not report it. Give each line a
title or set a style on the titled line, such as `WithDashes(LineDashes.Dashed)`.

To keep a style when you add or remove a series, set it. This tells a plan from its measurements without color:

```csharp
using Axiotypic.Plot;

var day = Column.Copy([1, 2, 3]);
var output = Column.Copy([11, 15, 14]);
var planned = Mark.Line(day, Column.Copy([10, 12, 14])).WithTitle("Planned").WithDashes(LineDashes.LongDashed);
var measured = Mark.Line(day, output).WithTitle("Measured").WithDashes(LineDashes.Solid);
var readings = Mark.Points(day, output).WithTitle("Measured").WithMarker(MarkerShape.Diamond).WithMarkerSize(10);
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let day = Column.ofArray [| 1; 2; 3 |]
let output = Column.ofArray [| 11; 15; 14 |]

let planned =
    Mark.lineColumns day (Column.ofArray [| 10; 12; 14 |])
    |> Mark.withTitle "Planned"
    |> Mark.withDashes LineDashes.LongDashed

let measured = Mark.lineColumns day output |> Mark.withTitle "Measured" |> Mark.withDashes LineDashes.Solid

let readings =
    Mark.pointsColumns day output
    |> Mark.withTitle "Measured"
    |> Mark.withMarker MarkerShape.Diamond
    |> Mark.withMarkerSize 10.
```

The [complete example](https://github.com/axiotypic/axiotypic-dotnet/tree/main/plot/samples/MarkersAndDashes) adds a
rectangle with a pattern. To show numbers as colored cells, draw a [heat map](#draw-heat-maps) and not a layer of
rectangles for each color.

Plot multiplies the color's alpha by the opacity and rounds to the nearest byte, rounding ties up. Each stroke and
fill, including point outlines and fill patterns, uses that alpha. Overlapping strokes can build up color. SVG and
raster output use the same recorded picture.

The six default markers are a disc, a square, a triangle, a diamond, an inverted triangle and a cross, in that order.
They cover the same area, that of a disc with a radius of 3 units, unless you set another size. Titled points and the
outliers of a box plot also get an outline 1.5 units wide in the background color, which separates them from lines and
other markers. The outline covers none of an opaque marker. In a translucent layer some color shows through the inner
half of the outline.

A line and its points share a legend sample 24 units wide. Dashes beside a marker, a marker above the default size, or
dashes on a line wider than 2 units can widen the samples, so that each part of the dashes shows. This leaves less room
for the labels. A fill under the same title leaves a clear strip for the line, because the line has the color of the
fill. A large marker also keeps the plot area further from the edges of the page or grid cell, so that a point on a
limit is drawn whole. The limits of the axes stay the same.

A rule without a title is a reference line and not a series. It is solid, in the color of the axes, and the layers after
it keep the colors and styles that they would have without it. `WithColor`, `WithOpacity`, `WithLineWidth` and
`WithDashes` each change only that part of it. Give a rule a title to make it a series, with a color, dashes and an
entry in the legend.

In a panel's own legend, layers with the same nonblank title are one series. Layers with the same settings share an
entry. Different settings get separate samples under the same title. A line width, a marker, dashes or a pattern part
two layers only if both can use it, so a wide line with dashes and points with a marker share a sample. If two lines of
different widths and points have one title, the points share the row of the line that comes first in the panel. Give the
lines different titles to choose the row yourself. Line dashes, point shapes and fill patterns still distinguish series
without color. There are six such styles by default. If two titled series with the same kinds of marks have the same
one, by default or by choice, the layout succeeds and reports `IndistinctSeries` once. Line widths and marker sizes do
not count as a difference. Untitled layers do not count toward the six and are not checked.

Use `WithTheme(PlotTheme.Dark)` for a dark page, and `WithBackground` for a page of [another
color](#fit-a-figure-into-an-app). `WriteSvg` supplies the SVG title and description. Give the figure a
description with `WithDescription` or let it use `PreparedFigure.Summary`. The summary includes category labels and uses
the layer key when there is no title. In the SVG title and generated summary, characters that XML cannot represent
become U+FFFD. An explicit description must already be valid XML text.

The summary writes a `double` in the shortest form that reads back as the same number, such as `1.2`. It rounds a limit
calculated from binary floating-point values to the nearest `double`, unless that would give infinity or hide a nonzero
value. If shortening the limits would make them equal or reverse their order, the summary gives both exactly. A linear
limit from integers or decimals alone is exact, such as `4/15`. A margin depends on both ends of the data range.

## Color points by a number

Show a third measurement with the color of each point. Here the six soil samples have a position and a moisture reading,
and one reading is missing. A color bar on the right shows which color stands for which number.

```csharp
using Axiotypic;
using Axiotypic.Plot;

int?[] moisture = [12, 18, 25, null, 31, 44];
var points = Mark.Points([0, 1, 2, 3, 4, 5], [2, 4, 1, 3, 5, 2])
    .WithColorValues(Column.FromNullable(moisture)).WithMarkerSize(12).WithKey("samples");
var scale = ColorScale.LowToHigh(new Range<int>(10, 40)).WithTitle("Moisture (%)").WithMissingLabel("Not measured");
var figure = Figure.Single(Panel.Create(points).WithColorScale(scale));

var table = figure.Prepare().GetTable("samples");
var readings = table.Values<int>("color"); // 12, 18, 25, 0, 31, 44
var measured = table.Present("color"); // true, true, true, false, true, true
```

```fsharp
open Axiotypic
open Axiotypic.Plot.FSharp

let moisture = Column.ofOptions [| Some 12; Some 18; Some 25; None; Some 31; Some 44 |]

let scale =
    ColorScale.lowToHighBetween (Range<int>(10, 40))
    |> ColorScale.withTitle "Moisture (%)"
    |> ColorScale.withMissingLabel "Not measured"

let figure =
    Mark.points [| 0; 1; 2; 3; 4; 5 |] [| 2; 4; 1; 3; 5; 2 |]
    |> Mark.withColorValuesColumn moisture
    |> Mark.withMarkerSize 12.
    |> Mark.withKey "samples"
    |> Panel.single
    |> Panel.withColorScale scale
    |> Figure.single

let table = figure.Prepare().GetTable("samples")
let readings = table.Values<int>("color") // 12, 18, 25, 0, 31, 44
let measured = table.Present("color") // true, true, true, false, true, true
```

Give one number for each row, in the order of the positions. Plot copies an array. Only layers from `Mark.Points` and
`Plots.Points` take color values, and other layers throw an `InvalidOperationException`.

Choose the scale for the question:

| Scale | Colors | Use it for |
| --- | --- | --- |
| `ColorScale.LowToHigh()` | One order of lightness, which stands out more from the page as the numbers rise. This is the default. | Amounts, such as moisture |
| `ColorScale.Around(0)` | Blue below the middle value, orange to brown above it and gray at it. | Differences with a sign, such as residuals |

Both forms take a range as well, such as `ColorScale.Around(0, new Range<int>(-5, 10))`. Around a middle value, both
sides change color at the same rate. With limits of −5 and 10, the color of −5 is as strong as that of 5, and only 10
has the strongest color. Give the middle value the type of the numbers, because Plot compares them exactly.

- **Limits.** Without a range they are the smallest and the largest number of the points that have a position. They
  have no margin. They do not depend on the limits of the axes, and the colors never change those.
- **Equal numbers.** They all get the color halfway along the scale. The bar then shows limits on both sides of the
  number. Around a middle value, the limits reach from that value to the number.
- **Outside the limits.** In this example 44 has the color of 40, and the bar ends in a point at the top. The summary
  counts such numbers.
- **Missing numbers.** The point is an empty outline and never takes the color of a number. A key below the bar names
  it. If every number is missing and the scale has no range, there is a key and no bar. A range still gives a bar.
- **Errors.** `TryPrepare` reports `InvalidData` for an infinite number and for limits that leave out the middle value.
  Plot checks the limits only when a layer uses the scale.
- **Title.** A scale without a title uses the name of the column, if it has one.
- **One or the other.** `WithColor` sets one color for a layer, so preparation reports `InvalidData` for a layer with
  both.
- **Exact values.** The table of the layer has the columns `x`, `y` and `color`. A reader does not need the colors to
  find a number. `Values` has a placeholder for a missing one, here 0, so check `Present` as well. `ExactValues` has
  `NaN` there.
- **Opacity.** A point with an opacity below 1 mixes with what is behind it and no longer matches the bar.
- **Legend.** The marker of the layer has the color of the axes. Plain points under the same title get a sample of
  their own, and a line can share one.

`WithLegend(false)` hides the legends and keeps the color bar. If the page has too little room for the bar, its title or
its labels, layout reports `NotEnoughSpace` with the channel `color`.

### Share a color bar across a grid

By default each panel finds its own limits, so the same color can stand for different numbers in two panels. Share the
scale to compare them. Here the two zeros have one color, and so have the two tens.

```csharp
using Axiotypic.Plot;

var first = Panel.Create(Mark.Points([1, 2, 3], [1, 3, 2]).WithColorValues([-10, 0, 10]))
    .WithColorScale(ColorScale.Around(0).WithTitle("Residual (mm)"));
var second = Panel.Create(Mark.Points([1, 3], [2, 1]).WithColorValues([0, 10]));
var figure = Figure.Grid(1, 2, first, second).WithSharedColorScale();
```

```fsharp
open Axiotypic.Plot.FSharp

let colored x y values = Mark.points x y |> Mark.withColorValues values |> Panel.single

let first =
    colored [| 1; 2; 3 |] [| 1; 3; 2 |] [| -10; 0; 10 |]
    |> Panel.withColorScale (ColorScale.around 0 |> ColorScale.withTitle "Residual (mm)")

let second = colored [| 1; 3 |] [| 2; 1 |] [| 0; 10 |]
let figure = Figure.grid 1 2 [ Some first; Some second ] |> Figure.withSharedColorScale true
```

The grid has one bar on its right, for all of its panels. The limits cover the numbers of every panel. One panel can set
the scale for the others. If several set it, they must agree on the middle value, and on each range, title or label for
missing values that they set. Otherwise `TryPrepare` reports `InvalidData` and names both panels. Pass `false` to
restore a bar for each panel.

## Draw heat maps

A heat map shows a table of numbers as colored cells. Here three schools test reading in three terms, and each cell has
the change in the mean score. One school had no test in the spring.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Plot;

// A row for each school and a column for each term.
double[] change = [-1, -0.25, 0.5, 0, double.NaN, 0.75, 0.25, 0.5, 1];
var heatMap = Mark.HeatMap(["Autumn", "Spring", "Summer"], ["Ash Road", "Bridge", "Castle"], new ReadOnlyTensorSpan<double>(change, [3, 3]))
    .WithCellLabels().WithKey("change");
var scale = ColorScale.Around(0.0).WithTitle("Change in score").WithMissingLabel("No test");
var figure = Figure.Single(Panel.Create(heatMap).WithColorScale(scale));

var table = figure.Prepare().GetTable("change");
var numbers = table.Values<double>("value");
var tested = table.Present("value"); // false only at index 4, for Bridge in the spring
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

// A row for each school and a column for each term.
let change = [| -1.; -0.25; 0.5; 0.; nan; 0.75; 0.25; 0.5; 1. |]

let heatMap () =
    let matrix = ReadOnlyTensorSpan<float>(change, ReadOnlySpan [| 3n; 3n |])
    Mark.heatMapOfMatrix [| "Autumn"; "Spring"; "Summer" |] [| "Ash Road"; "Bridge"; "Castle" |] &matrix

let scale =
    ColorScale.around 0.
    |> ColorScale.withTitle "Change in score"
    |> ColorScale.withMissingLabel "No test"

let figure =
    heatMap ()
    |> Mark.withCellLabels TickFormat.Automatic
    |> Mark.withKey "change"
    |> Panel.single
    |> Panel.withColorScale scale
    |> Figure.single

let table = figure.Prepare().GetTable("change")
let numbers = table.Values<float>("value")
let tested = table.Present("value") // false only at index 4, for Bridge in the spring
```

Give the numbers in one of these forms:

| Data | C# | F# |
| --- | --- | --- |
| A matrix with a row for each y and a column for each x | `Mark.HeatMap(x, y, tensor)` | `Mark.heatMapOfMatrix x y &tensor` |
| A row for each cell, as arrays | `Mark.HeatMap(x, y, values)` | `Mark.heatMap x y values` |
| A row for each cell, as columns | `Mark.HeatMap(x, y, values)` | `Mark.heatMapColumns x y values` |

`Plots` has the same calls and makes the panel. The [color scales](#color-points-by-a-number) and the [shared color
bar](#share-a-color-bar-across-a-grid) are those of colored points, so a number has one color in all of them. The limits
cover every cell.

- **Labels.** Both axes show categories, even if the labels are numbers. They are in declared order or, without one, in
  the order of their first appearance. Two equal labels of a matrix fail preparation.
- **First row.** It is at the top, as in a printed table. `Axis.Category().Reverse()` puts it at the bottom. Panels that
  share the axis take the same direction.
- **Missing cells.** They have diagonal lines on the color of the page, and a key below the color bar names them. Zero
  has a color like any other number. A pair that the rows leave out is a missing cell, and so is each pair of a declared
  category that no row uses. A row without a label belongs to no cell, so it is left out. `OmittedRows` lists it.
- **Two numbers for one cell.** Preparation reports `InvalidData` and names the second row. Plot does not choose a
  number or take a mean.
- **Numbers in the cells.** `WithCellLabels` writes them in black or white, whichever contrasts more with the cell. All
  have the same number of decimal places, which is no more than show three digits of the largest number. If that takes
  more than 28 places, the numbers have exponents, such as `1.25e-32`. Pass a `TickFormat` to choose the places or to
  write percentages. Layout leaves out a number that does not fit its cell and reports one `NotEnoughSpace` warning for
  the layer.
- **Numbers over other layers.** The color of a translucent cell includes the heat maps behind it. If other marks or
  numbers are behind it, a plain background hides them around the number. A later layer can cover the number.
- **Exact values.** The table has a row for each cell and the columns `x`, `y` and `value`. It goes along the first row
  of cells, then the second. `SourceRows` gives the caller's row for each cell. For a matrix, that is the same index.
- **Size.** A heat map can have up to 1,048,576 cells. The axes show every label, so a large matrix needs a large page.
- **Legend.** A heat map is no series. It has no legend entry, even with a title, and `WithColor` throws an
  `InvalidOperationException`.
- **Other layers.** To draw points over the cells, set both axes to `Axis.Category()` and add the points after the heat
  map.

## Draw ranges and error bars

Use `Mark.RangeY` to draw a vertical interval at each horizontal position. Set `caps` to true for error bars.
Add a point layer when you also have estimates. Here the second interval has equal endpoints.

```csharp
using Axiotypic.Plot;

int[] positions = [1, 2, 3];
var bars = Mark.RangeY(positions, [1, 2, 4], [3, 2, 7], caps: true).WithKey("limits");
var estimates = Mark.Points(Column.Copy(positions), Column.Copy<int>([2, 2, 5]));
var figure = Figure.Single(Panel.Create(bars, estimates));
var upper = figure.Prepare().GetTable("limits").Values<int>("upper");
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let positions = [| 1; 2; 3 |]
let bars = Mark.rangeY true positions [| 1; 2; 4 |] [| 3; 2; 7 |] |> Mark.withKey "limits"
let estimates = Mark.pointsColumns (Column.ofArray positions) (Column.ofArray [| 2; 2; 5 |])
let figure = Panel.create [ bars; estimates ] |> Figure.single
let upper = (Figure.prepare figure).GetTable("limits").Values<int>("upper")
```

For horizontal intervals use `Mark.RangeX` (`Mark.rangeX` in F#). Both orientations take arrays or columns.
In F# use `Mark.rangeXColumns` or `Mark.rangeYColumns` for columns. A position can be a number, instant or category.
Use `Axis.Category()` on the position axis for plain category keys. A column from an ordered series keeps its order.

Both endpoints contribute to the limits. A missing position or endpoint leaves the whole row out.
A lower endpoint above its upper endpoint fails preparation, even on a reversed axis. Limits cut the line and
hide caps beyond the limits. Equal endpoints draw a single cap or, without caps, a dot.

The table keeps the original types in `position`, `lower` and `upper`. Each complete interval has one row in
source order, even when outside the plot. `SourceRows` holds its original index and `OmittedRows` lists missing rows.

## Name positions with text

Use `Mark.Text` to write a label at each position. Here the third town has no label, so its point has no name.

```csharp
using Axiotypic.Plot;

double[] east = [0, 3, 7, 11];
double[] north = [0, 4, 1, -2];
var names = Mark.Text(east, north, ["Ashby", "Brook", null, "Castle Hill"]).WithTextPlacement(TextPlacement.Below, 8);
var panel = Plots.Points(east, north).Add(names.WithKey("names"))
    .WithX(Axis.Linear().WithMargin(0.1)).WithY(Axis.Linear().WithMargin(0.1));
var labels = Figure.Single(panel).Prepare().GetTable("names").Values<string>("label");
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let east = [| 0.; 3.; 7.; 11. |]
let north = [| 0.; 4.; 1.; -2. |]

let names =
    Mark.text east north [| "Ashby"; "Brook"; null; "Castle Hill" |]
    |> Mark.withTextPlacement TextPlacement.Below 8.
    |> Mark.withKey "names"

let wide = Axis.linear |> Axis.withMargin 0.1
let panel = Plots.points east north |> Panel.add names |> Panel.withX wide |> Panel.withY wide
let labels = (panel |> Figure.single |> Figure.prepare).GetTable("names").Values<string>("label")
```

Positions take the same types as points. For columns, use the same `Mark.Text` in C# and `Mark.textColumns` in F#.

- **Place.** A label is above its position by default, 6 units from it. Choose `Above`, `Below`, `Left`, `Right` or
  `Center`, and a distance to the nearest edge of the text. The height of the text includes the room that its font keeps
  above and below the letters. The side is that of the page, so a reversed axis moves the position and not the side.
- **Missing values.** A row without a position or a label is left out, and so is one with a blank label. The table keeps
  `x`, `y` and `label` for the others, with their row numbers and those left out. The summary gives the number of labels.
- **Limits.** Only the positions count for automatic limits. A position outside fixed limits has a row in the table but
  no label on the page.
- **Edges.** A label can go past the plot area. If it would leave the page, or its cell in a grid, layout reports
  `NotEnoughSpace` with its row. Use another place, a [wider margin](#change-the-margin-around-the-data) or wider fixed
  limits. A larger page does not always help. Layout keeps no room for labels, and other ticks can make the space beside
  the plot area smaller.
- **Style.** Labels have the text style of the figure and the color of the axes. `WithColor` and `WithOpacity` change
  that. With an opacity of 0 the labels are not drawn and cannot leave the page. The layer is no series. It takes no
  series color and has no legend entry, even with a title.
- **Overlaps.** Labels stay where you put them, even if they overlap. The layout succeeds and warns with
  `OverlappingLabels` in `layout.Diagnostics`. `Layer` and `Row` give the later label, and `Overlapped` has the layer and
  row of the earlier one. If a label overlaps that of a tick, `Overlapped` has the channel `x` or `y` and the text of the
  tick. Layout lists the first ten overlaps of each panel, and one more warning says that there are others. It compares
  the boxes of the text, so letters can be slightly apart in a pair that it lists. It does not check titles, legends,
  color bars or marks.

This reads the warnings:

```csharp
var crowded = Panel.Create(Mark.Text([1, 1], [2, 2], ["Ashby", "Brook"]).WithKey("names"));
foreach (var warning in Figure.Single(crowded).Layout().Diagnostics)
{
    if (warning.Overlapped is { } other)
    {
        // names 1 overlaps names 0
        Console.WriteLine($"{warning.Layer} {warning.Row} overlaps {other.Layer ?? other.Channel} {other.Row?.ToString() ?? other.Label}");
    }
}
```

```fsharp
let crowded = Mark.text [| 1; 1 |] [| 2; 2 |] [| "Ashby"; "Brook" |] |> Mark.withKey "names"

for warning in (crowded |> Panel.single |> Figure.single).Layout().Diagnostics do
    match warning.Overlapped with
    | NonNull other when other.Row.HasValue ->
        // names 1 overlaps names 0
        printfn $"{warning.Layer} {warning.Row} overlaps {other.Layer} {other.Row}"
    | NonNull other -> printfn $"{warning.Layer} {warning.Row} overlaps {other.Channel} {other.Label}"
    | Null -> ()
```

## Fill an area to a baseline

Use `Plots.Area` to show how a series moves above and below a target. Here the line from 8 to 12
crosses the target of 10 halfway between the first two observations. The fill meets the target there.

```csharp
using Axiotypic.Plot;

var panel = Plots.Area([0, 1, 2, 3], [8, 12, 13, 9], 10);
var figure = Figure.Single(panel);
```

```fsharp
open Axiotypic.Plot.FSharp

let panel = Plots.area 10 [| 0; 1; 2; 3 |] [| 8; 12; 13; 9 |]
let figure = Figure.single panel
```

For a layer, use `Mark.Area` or `Mark.area`. Each call also accepts columns. In F# use `Plots.areaColumns`
or `Mark.areaColumns`. Supply a finite baseline in the same numeric type as the heights. On a logarithmic
axis the baseline must be positive. It contributes to the y limits when at least one pair is complete.

Complete x positions must increase in numeric or UTC order, even across gaps. A missing x or y breaks
the fill. An isolated observation has no area. The prepared table keeps `x`, `y` and `baseline` for each
complete pair, along with the original row indices and the indices of omitted pairs.

## Fill a band

Use `Mark.Band` to fill the space between two curves. Supply the lower and upper values at each numeric or UTC x position.
Here the band goes behind the estimates. Set its opacity so other layers remain visible.

```csharp
using Axiotypic.Plot;

int[] x = [0, 1, 2];
var band = Mark.Band(x, [1, 2, 1], [5, 6, 5]).WithOpacity(0.3);
var line = Mark.Line(Column.Copy(x), Column.Copy<int>([3, 4, 3]));
var figure = Figure.Single(Panel.Create(band, line));
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let x = [| 0; 1; 2 |]
let band = Mark.band x [| 1; 2; 1 |] [| 5; 6; 5 |] |> Mark.withOpacity 0.3
let line = Mark.lineColumns (Column.ofArray x) (Column.ofArray [| 3; 4; 3 |])
let figure = Panel.create [ band; line ] |> Figure.single
```

To supply a mask or a column with missing values, use the column overload of `Mark.Band` or `Mark.bandColumns` in F#.
A missing position or bound breaks the band. The table keeps the same typed columns and source indices as a range.
Both bounds of every complete row contribute to the y limits, even if that row stands alone.

Read complete rows in source order. Each x must exceed the previous x, even after a gap. A lower value may equal its
upper value but cannot exceed it. These rules also apply on reversed axes. A single interval or a run of equal bounds
has no area to fill. A band uses a solid fill. Pair each titled band with a line or points to distinguish series
without relying on color.

## Label an uncertainty band

Give a band a `BandInterval` when its bounds represent uncertainty. The level is a fraction strictly between zero
and one. For example, a level of 0.95 with pointwise coverage applies at each x separately. Use
`IntervalCoverage.Simultaneous` only when the level applies to the whole set of positions together.

```csharp
using Axiotypic.Plot;

var interval = new BandInterval(IntervalKind.MeanConfidence, 0.95, IntervalCoverage.Pointwise);
var band = Mark.Band([0, 1, 2], [1, 2, 1], [5, 6, 5], interval).WithKey("limits");
var table = Figure.Single(Panel.Create(band)).Prepare().GetTable("limits");
var level = table.Interval!.Level;
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let interval = BandInterval(IntervalKind.MeanConfidence, 0.95, IntervalCoverage.Pointwise)
let band =
    Mark.uncertaintyBand interval [| 0; 1; 2 |] [| 1; 2; 1 |] [| 5; 6; 5 |]
    |> Mark.withKey "limits"

let prepared = band |> Panel.single |> Figure.single |> Figure.prepare
let level = (prepared.GetTable("limits").Interval |> nonNull).Level
```

Use `MeanConfidence` for confidence limits on the mean response, `Prediction` for a new observation or
`Credible` for a posterior interval. Compute the bounds before passing them to Plot. Confidence limits for
a slope describe the slope alone.

Use the column overload of `Mark.Band` or `Mark.uncertaintyBandColumns` for missing values or UTC positions.
The table keeps the interval even if every row is missing. The summary includes the kind, level, coverage and
number of omitted rows. For a band with no stated uncertainty, `Interval` is null.

## Hold the data in columns

The two columns can have different types. These examples use a category axis to space the dates evenly in order of
first appearance. The vertical axis measures decimal prices.

```csharp
using System.Collections.Immutable;
using Axiotypic.DataFrames;
using Axiotypic.Plot;

DateOnly[] days = [new(2026, 12, 21), new(2026, 12, 22), new(2026, 12, 23)];
var prices = new Series<decimal>([1.5m, 2.5m, 3.5m]);
ImmutableArray<double> readings = [20.5, double.NaN, 21.0];

var x = Column.Copy(days);
var lastTwo = Column.Copy(days.AsSpan(1, 2));
var y = Column.FromSeries(prices);
var shared = Column.Share(readings); // no copy
var panel = Plots.Line(x, y).WithX(Axis.Category());
```

```fsharp
open System
open System.Collections.Immutable
open Axiotypic.DataFrames
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let days = [| DateOnly(2026, 12, 21); DateOnly(2026, 12, 22); DateOnly(2026, 12, 23) |]
let prices = Series<decimal>([| 1.5m; 2.5m; 3.5m |])
let readings = ImmutableArray.Create(20.5, nan, 21.0)

let x = Column.ofArray days
let lastTwo = Column.ofArray days[1..2]
let y = Column.FromSeries prices
let shared = Column.ofImmutableArray readings // no copy
let panel = Plots.lineColumns x y |> Panel.withX Axis.category
```

In C#, `Plots.Points` and `Plots.Line` each take two arrays, two columns or two series. F# has a function for each,
such as `Plots.line`, `Plots.lineColumns` and `Plots.lineSeries`. `Mark` makes a layer from the same arrays or columns,
with the same names. For a series, pass `Column.FromSeries(series)`. Both classes also [take records](#plot-records).

`Share` is the only method that keeps the caller's storage. It takes an `ImmutableArray<T>`, which has no members that
change it. To avoid copying a large array, wrap it with `ImmutableCollectionsMarshal.AsImmutableArray` and never write
to it again.

If the values are objects, such as inner arrays, the column holds the same objects as the source. Do not change them
while the column is in use. This is true of `Copy` too.

A column keeps [missing values](#leave-out-missing-values) in place, so every value stays at its original row.

### Label numeric categories

On a category axis, a number without a label or a declared category shows no trailing zeros after the decimal point and
no sign on a zero. So `1.0m` and `1.00m` both show 1, and `-0.0` shows 0. They are one category, because they are
equal. `Values<T>` still returns the original numbers from the table of a layer.

- **Choose the text.** Give the series value labels, then pass it to `Column.FromSeries`. Layers and panels that share
  the axis need the same labels.
- **Declare the categories.** Each declared category keeps its own text, such as 1.00. Columns with no declared
  categories take that text if they share the axis and have equal numbers in the same order. A set with a comparer that
  tells 0.0 from -0.0 gives each its own category, 0 and -0.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Plot;

var doses = new Series<decimal>([1.0m, 2.5m]).WithValueLabels([new(1.0m, "1.00"), new(2.5m, "2.50")]);
var panel = Plots.Points(Column.FromSeries(doses), Column.Copy([3, 5])).WithX(Axis.Category());
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let doses = Series<decimal>([| 1.0m; 2.5m |])
doses.ValueLabels.Add(1.0m, "1.00")
doses.ValueLabels.Add(2.5m, "2.50")

let panel =
    Plots.pointsColumns (Column.FromSeries doses) (Column.ofArray [| 3; 5 |])
    |> Panel.withX Axis.category
```

### Copy categories with a comparer

A series can have categories in a set that hides its comparer, such as a wrapper around a set that ignores case.
`FromSeries` rejects the series if a copy would merge two categories or lose the category of a row. Pass the comparer to
`ReadOnlyCategorySet.Create` with the set to avoid this. For an array of keys, [give the order of the
categories](#set-the-order-of-categories) to `Column.Categorical`.

## Plot records

To plot a list of records, give a function for each position. This draws the observations as points and adds the fitted
values as a line.

```csharp
using Axiotypic.Plot;

(double Time, double Observed, double Fitted)[] rows = [(0, 1.5, 1), (1, double.NaN, 3), (2, 4.5, 5)];

var observed = Plots.Points(rows, r => r.Time, r => r.Observed);
var fitted = Mark.Line(rows, r => r.Time, r => r.Fitted);
var panel = observed.Add(fitted);
```

```fsharp
open Axiotypic.Plot.FSharp

let rows =
    [ {| Time = 0.; Observed = 1.5; Fitted = 1. |}
      {| Time = 1.; Observed = nan; Fitted = 3. |}
      {| Time = 2.; Observed = 4.5; Fitted = 5. |} ]

let observed = rows |> Plots.pointsBy (fun r -> r.Time) (fun r -> r.Observed)
let fitted = rows |> Mark.lineBy (fun r -> r.Time) (fun r -> r.Fitted)
let panel = observed |> Panel.add fitted
```

`Points` and `Line` on `Plots` and `Mark` take records, as do `pointsBy` and `lineBy` in F#. Each call reads the sequence
once and calls both functions once for each record. Two calls read it twice, as above, so put the result of a slow query
or a stream in a list first.

Records stay in their original order, and a line joins them in that order. Plot does not sort them or combine records with
the same position. If the sequence or a function throws, reading stops and your code gets the same exception.

A NaN or another [missing value](#leave-out-missing-values) leaves out its record. Each function must return the
underlying type, and not a nullable number or an F# option. For a floating-point number, return NaN when there is no
value:

```csharp
using Axiotypic.Plot;

(double Time, double? Observed)[] rows = [(0, 1.5), (1, null), (2, 4.5)];

// The line has a gap at time 1.
var panel = Plots.Line(rows, r => r.Time, r => r.Observed ?? double.NaN);
```

```fsharp
open Axiotypic.Plot.FSharp

let rows =
    [ {| Time = 0.; Observed = Some 1.5 |}
      {| Time = 1.; Observed = None |}
      {| Time = 2.; Observed = Some 4.5 |} ]

// The line has a gap at time 1.
let panel = rows |> Plots.lineBy (fun r -> r.Time) (fun r -> r.Observed |> Option.defaultValue nan)
```

For other types, such as `int?` and `decimal?`, [make a column](#leave-out-missing-values) for each position.

## Leave out missing values

Plot treats each of the following as missing:

- a null, `None` in `Column.ofOptions` or `ValueNone` in `Column.ofValueOptions`
- a floating-point NaN
- the NA of a type such as `NaInt<int>`
- a flag of false beside the value

```csharp
using Axiotypic.Plot;

int[] day = [1, 2, 3, 4];
var fromNull = Column.FromNullable<double>([20.5, null, 21, 22]);
var fromFlags = Column.Copy([20.5, 0, 21, 22], [true, false, true, true]);
var same = fromNull.Equals(fromFlags); // true

// The line has a gap at day 2.
var prepared = Figure.Single(Panel.Create(Mark.Line(Column.Copy(day), fromNull))).Prepare();
var empty = prepared.IsEmpty; // false
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let day = Column.ofArray [| 1; 2; 3; 4 |]
let fromOptions = Column.ofOptions [| Some 20.5; None; Some 21.; Some 22. |]
let fromFlags = Column.ofMasked [| true; false; true; true |] [| 20.5; 0.; 21.; 22. |]
let same = (fromOptions = fromFlags) // true

// The line has a gap at day 2.
let prepared = Mark.lineColumns day fromOptions |> Panel.single |> Figure.single |> Figure.prepare
let empty = prepared.IsEmpty // false
```

For nullable values or F# options, make a column first so Plot sees the underlying type and the missing rows.

`Column.FromNullable` also takes text and other objects. A null is missing, and empty text is present:

```csharp
using Axiotypic.Plot;

string?[] groups = ["A", null, "B", "A"];
var column = Column.FromNullable(groups);

// The bars count A twice and B once. Without Omit, the null is an error.
var figure = Figure.Single(Panel.Create(Mark.Counts(column, MissingValues.Omit)));
```

```fsharp
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let groups: (string | null) array = [| "A"; null; "B"; "A" |]
let column = Column.FromNullable groups

// The bars count A twice and B once. Without Omit, the null is an error.
let figure = Mark.counts MissingValues.Omit column |> Panel.single |> Figure.single
```

F# needs the type of the values when the array or span does not show it, as in `Column.FromNullable<float> [||]` and
`Column.FromNullable<int>(ReadOnlySpan<_>.Empty)`.

If one value of a row is missing, the whole row is. A line then has a gap, and a point is not drawn. The other value of
the row does not change the limits.

An infinite value in a complete observation fails preparation. To omit it on purpose, give it a false flag, as in
`Column.Copy(values, Array.ConvertAll(values, double.IsFinite))`.

`IsEmpty` is true when no layer has a row to draw after preparation. Declared categories and fixed limits still apply.
Clipping rows to the axis limits during layout does not change `IsEmpty`.

## Take columns from a data frame

A `Source` reads typed columns from a data frame. An untitled axis takes the column name if all named columns agree.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Plot;

var table = new DataFrame(
[
    new Series<double>([0, 1, 10]).WithName("dose"),
    new Series<double>([10, -7, 22]).WithName("response"),
]);

var columns = Source.FromFrame(table);
var figure = Figure.Single(Plots.Points(columns.Column<double>("dose"), columns.Column<double>("response")));
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let table = DataFrame()
table.Add(Series<float>([| 0.; 1.; 10. |], name = "dose"))
table.Add(Series<float>([| 10.; -7.; 22. |], name = "response"))

let columns = Source.ofFrame table
let dose = Source.column<float> "dose" columns
let response = Source.column<float> "response" columns
let figure = Plots.pointsColumns dose response |> Figure.single
```

`Column` throws an `ArgumentException` if no column has the name, if several have it, or if the column holds another type.
Nothing is converted. Ask by position, as in `columns.Column<double>(0)` or `Source.columnAt<float> 0 columns`, when columns
share a name or have none.

A `DataFrame` names a column that has no name with a number that no other column uses, such as "0". That number can differ
from its position, so ask for the first column with `columns.Column<int>(0)` and not with `columns.Column<int>("0")`. The
axis gets the number as its title, so set a title of your own.

`FromFrame` copies no values. A source copies a column the first time that you ask for it, and returns the same copy after
that. A value that changes before the first call shows in the figure, and one that changes after it does not. Ask for every
column that you need before you change the frame.

If the columns on one axis have different names, the axis has no title. A title from `WithTitle` always wins, and an empty
one hides the name. A name that does not fit [on three lines](#draw-a-figure) is an error, as any title is.

## Take a column from a tensor

`Column.FromTensor` copies a tensor with one dimension. The tensor can skip storage, so one column of a matrix works.
An empty tensor of rank zero also gives an empty column.

```csharp
using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Plot;

// Three rows of two values.
var matrix = new ReadOnlyTensorSpan<double>([0, 10, 1, -7, 10, 22], [3, 2]);
var x = Column.FromTensor(matrix.Slice([NRange.All, new NRange(0, 1)]).Squeeze());
var y = Column.FromTensor(matrix.Slice([NRange.All, new NRange(1, 2)]).Squeeze());
var panel = Plots.Points(x, y);
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let evenRows () =
    // Every second value of the array.
    let view = ReadOnlyTensorSpan<float>([| 0.; 1.; 2.; 3. |], ReadOnlySpan [| 2n |], ReadOnlySpan [| 2n |])
    Column.ofTensor &view
```

## Related libraries

Plot draws with [Drawing][drawing] and measures labels with [Typography][typography]. F# callers can add
[Axiotypic.Plot.FSharp][plot.fsharp]. C# callers need no F# runtime.

[dataframes]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md
[box-plots]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/plot/samples/BoxPlots
[density]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md#density-curves
[gallery]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/README.md
[view-action]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/ViewAction.cs
[two-views]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/plot/samples/SelectAndZoom
[plotting-plan]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/plotting-plan.md
[plotting-api]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/plotting-api.md
[content]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/src/Axiotypic.Content/README.md
[drawing]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing/README.md
[raster]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing.Raster/README.md
[plot.raster]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot.Raster/README.md
[typography]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/typography/src/Axiotypic.Typography/README.md
[plot.fsharp]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot.FSharp/README.md

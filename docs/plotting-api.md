# Plotting from C# and F#

**API design for the [plotting plan](plotting-plan.md).** The `Axiotypic.Plot` library can [describe a
figure](../plot/src/Axiotypic.Plot/README.md#compose-a-figure), [check
it](../plot/src/Axiotypic.Plot/README.md#check-a-figure-before-drawing-it) and [draw it with outlined
labels](../plot/src/Axiotypic.Plot/README.md#draw-a-figure). The [paired gallery](../plot/README.md) runs the C# and F#
examples for the first release. The [contract signatures](plotting-contracts/README.md) hold the approved types that it
still lacks, for grouping, color by group, facets and [surfaces](#surfaces). The [C#](plotting-reference.cs) and
[F#](plotting-reference.fsx) reference programs run today and use only existing numerical operations.

## One fit in two languages

Fit once, then draw the observations and the fitted line. Both examples keep the original integer coordinates,
give the line a finite domain and write the same figure to a caller-owned `Stream`. A call with no style uses the
[default face](typography.md#a-default-face) and a logical size of 640 × 480. For a different page, call
`Layout` with a size and a `TextStyle` built from your own [font face](typography.md#first-independent-use).
Both forms of `WriteSvg` pass the figure's title and description to the [Drawing](drawing.md) SVG writer. Pass an
`idPrefix` to keep the names in one figure apart from those in another when a page holds both inline.

```csharp
using Axiotypic;
using Axiotypic.Drawing;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Plot;

static Figure ResponsePlot(int[] x, double[] y)
{
    var domain = new Range<int>(0, 10);
    var fit = LinearRegression.Fit(x, y);
    var panel = Plots.Points(x, y)
        .Add(Mark.FittedLine(fit, domain).WithTitle("Least squares"))
        .WithX(Axis.Linear(domain).WithTitle("Dose"))
        .WithY(Axis.Linear().WithTitle("Response"));

    return Figure.Single(panel).WithTitle("Response by dose");
}

var figure = ResponsePlot([0, 1, 10], [10, -7, 22]);
figure.WriteSvg(output);
figure.Layout(new SizeD(1200, 800), style).WriteSvg(report);
```

```fsharp
open System
open Axiotypic
open Axiotypic.Drawing
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let responsePlot (x: int[]) (y: float[]) : Figure =
    let domain = Range<int>(0, 10)
    let fit = LinearRegression.Fit(ReadOnlySpan<int>(x), ReadOnlySpan<float>(y))
    let line = Mark.fittedLine fit domain |> Mark.withTitle "Least squares"

    Plots.points x y
    |> Panel.add line
    |> Panel.withX (Axis.linearBetween domain |> Axis.withTitle "Dose")
    |> Panel.withY (Axis.linear |> Axis.withTitle "Response")
    |> Figure.single
    |> Figure.withTitle "Response by dose"

let figure = responsePlot [| 0; 1; 10 |] [| 10.; -7.; 22. |]
figure.WriteSvg(output)
figure.Layout(SizeD(1200., 800.), style).WriteSvg(report)
```

`FittedLine` evaluates the fit at both ends of the domain, keeping the limits exact and rounding each height once.
Changing the viewport or hiding the points cannot refit the line. A fitted line on a logarithmic or square-root axis
gives `AxisTypeMismatch`. Sample the fitted function yourself and draw it with `Mark.Line`.

Wrap a single `Panel` in `Figure.Single`. The following calls produce identical output for the same inputs.

```csharp
Figure.Single(Plots.Line(x, y)).WriteSvg(output);
```

```fsharp
let line = Plots.line x y |> Figure.single
line.WriteSvg(output)
```

Only the overloads without a style and `Figure.DefaultTextStyle` touch the two default faces. An application that
passes its own style everywhere can trim the embedded fonts away.

### SVG, PNG and in-memory bitmaps

Add [Axiotypic.Plot.Raster](../plot/src/Axiotypic.Plot.Raster/README.md) for PNG and in-memory pixels. Call
`figure.WritePng(png)` or `figure.ToBitmap()` for one output at the default size. For several outputs, lay out the
figure once. Both writers leave the caller's streams open. Neither requires a UI framework or graphics context.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Plot.Raster;

var layout = figure.Layout(new SizeD(1200, 800), style);
layout.WriteSvg(svg);
layout.WritePng(png, scale: 2);

using var bitmap = layout.ToBitmap();
bitmap.CopyPixelsTo(destination, stride);
```

```fsharp
open System
open Axiotypic.Drawing
open Axiotypic.Plot.Raster

let layout = figure.Layout(SizeD(1200., 800.), style)
layout.WriteSvg(svg)
layout.WritePng(png, scale = 2.)

let copyPreview (destination: byte[]) stride =
    use bitmap = layout.ToBitmap()
    bitmap.CopyPixelsTo(Span<byte>(destination), stride)
```

The PNG is 2400 × 1600 pixels. The preview is 1200 × 800. Both keep the same logical size, ticks, font sizes and
margins. Use the pixel copy for a UI or image pipeline that already accepts pixels. The destination takes four bytes per
pixel in RGBA order, with straight alpha, top row first. The stride is the byte distance between row starts. For this
preview it must be at least 4800 bytes. Validate the required length with checked arithmetic before writing any row.
Dispose the rendered bitmap after copying. PNG export handles its own temporary storage.

Use [Drawing.Raster](../drawing/src/Axiotypic.Drawing.Raster/README.md) and call
`Rasterizer.RenderInto` with `layout.Picture` to draw directly into a caller-owned `Span<byte>` and avoid copying a
bitmap. To inspect a bitmap without copying, call `bitmap.GetRowSpan(row)`. Its `ReadOnlySpan<byte>` holds one
row of RGBA bytes and is valid until the bitmap is disposed.

`WriteSvg` produces a vector drawing. With Plot.Raster, a [mixed export](plotting-rendering.md#mixed-svg-output)
selects layers by key, for example the observations in a scatter plot, and retains vector axes, text and the fitted
line. The choice is part of the export request, so the same figure can still produce a fully vector file.

```csharp
using Axiotypic.Plot.Raster;

figure.WriteSvg(svg, ["observations"], scale: 300.0 / 96);
```

```fsharp
open Axiotypic.Plot.Raster

figure.WriteSvg(svg, [ "observations" ], scale = 300. / 96.)
```

### Small public surface

| Value | Responsibility | Typical operation |
| --- | --- | --- |
| `Column<T>` | An owned snapshot of typed values, validity and metadata | Select once from a frame and reuse in several layers |
| `Layer` | A mark and its input channels, title and styling | `Mark.Points(x, y)`, `Mark.RuleY(0.0)` |
| `Panel` | Ordered layers with shared coordinate scales and guides | `Panel.Create(points, line)` or `Plots.Points(x, y).Add(line)` |
| `Figure` | One or more panels, page title, description, layout, theme, background, choice of legend and its placement | `Figure.Single(panel)`, `Figure.Grid(1, 2, left, right)` |
| `PreparedFigure` | Validated domains, resolved layers, accessible data and diagnostics | Inspect counts, render repeatedly or bind to a host |
| `PlotLayout` | Drawing picture and the transforms between values and positions, for one logical size, with the labels that show a replacement glyph. It also finds the points and bins at a position. | Write the same picture to SVG and PNG |
| `ViewState` | The selected item and the visible range of each axis, for one [view](#views) | Reset zoom without changing the figure |
| `PlotItem` | One point or bin, with its panel, layer, source rows and exact values | Describe a selection to a screen reader |

`Plots` and `Mark` are factories. With arrays, `Plots.Line(x, y)` means
`Panel.Create(Mark.Line(x, y))`, so the two give equal panels. Both copy the arrays into columns. Figures, panels, layers,
axes and columns are equal when they describe the same thing with equal data. The plural name `Plots` keeps the
factory distinct from the namespace, so `using Axiotypic.Plot;` can precede `namespace Axiotypic.Consumer;`.

Layers paint in insertion order. A [grid](../plot/src/Axiotypic.Plot/README.md#arrange-panels-in-a-grid) takes existing
panels unchanged. Call `Add` on the panel that needs the new layer. Layers are read-only and can be replaced by key.
All `With…`, `Add` and replacement operations return new values and share unchanged data. Two views can display the
same figure independently.

By default the panels have separate axes and legends. Choose `WithSharedX` and `WithSharedY` independently to
[compare panels](../plot/src/Axiotypic.Plot/README.md#compare-panels-on-common-axes) by row, column or grid.
`WithSharedLegend` matches titled layers across the page by explicit key, falling back to the title for layers with
generated keys. A series needs one title and one set of style overrides. Compare a line width, a marker, dashes or a
pattern only between layers that can use it.

An app that embeds a figure can supply [the page and the
legend](../plot/src/Axiotypic.Plot/README.md#fit-a-figure-into-an-app). `WithBackground` takes one color, which can be
transparent, and leaves the ink to the theme. `WithLegend(false)` hides every legend of the figure. The two are choices
of the figure and not of a writer, so SVG and bitmaps agree. `WithLegendPlacement` puts the legends below the plot areas
or to their right. Keep the title of a layer apart from its place in a legend.
It also names the series in the summary, the tables and the warnings.

Use IDs for matching data, layers, axes and panels. Generate deterministic local defaults for a single snapshot.
Let callers provide keys across refreshes. Validate uniqueness within the parent. A layer with no key gets one from
its place in the panel, such as `layer-1`. It gets a new one in another panel. The call that repeats a key throws an
argument error. A replacement takes over the key of the old layer, unless the caller gave it one of its own. Titles,
translated labels and palette positions can change without breaking selection.

### Make the language boundary deliberate

* **C#.** Use named factories, generic inference, collection expressions with a known target type,
  immutable options and named arguments. Start with array overloads for common calls. Put span and
  tensor entry points on column factories. Keep `ReadOnlySpan<T>` and `scoped` lifetimes inside
  synchronous operations. Avoid forcing users to specify a type for an empty collection accidentally.
* **F#.** Publish an `.fsi` surface with curried functions, data-last modifiers, and explicit names
  for arrays, series, columns and sequences where inference would compete. Convert `option` and
  `voption` into a validity mask. Provide `Result` for callers who want to handle errors as data.
  Reserve a computation expression for repetitive composition if real gallery examples justify it.
* **Both.** F# modules construct and return the same CLR values as the C# API. Wrap delegates once
  when projecting records. No F# dependency in the core. Allow a .NET application to call an F#
  function returning `Figure`, add a title in C# and hand it to a host. Check the reverse direction
  too. Use `Figure` as the type name in signatures and the qualified F# module for functions.

The reference script needed `sample.Quantiles<double>()` to resolve the existing one- and two-type
parameter overloads. Give F# functions with different conversion policies different names. Test
each example in a compiled consumer and in F# Interactive before publishing the overload set.

## Typed input paths

The common entry point is a pair of columns of independent types. Do not require both coordinates to implement the same
numeric interface. A date and a decimal, a category and a count, and an integer and a double are routine combinations.

| Source | C# sketch | F# sketch |
| --- | --- | --- |
| Arrays | `Plots.Points(x, y)` | `Plots.points x y` |
| Existing typed series | `Plots.Line(times, prices)` | `Plots.lineSeries times prices` |
| Span slice | `Column.Copy(values.AsSpan(start, count))` | `Column.ofArray values[start .. finish]` for a copied slice |
| Immutable array | `Column.Share(immutableValues)` | `Column.ofImmutableArray immutableValues` |
| Strided vector | `Column.FromTensor(view)` | `Column.ofTensor &view` in a synchronous scope |
| Named frame columns | `source.Column<decimal>("price")` | `Source.column<decimal> "price" source` |
| Nullable samples | `Column.FromNullable(readings)` | `Column.ofValueOptions readings` |
| Text with nulls | `Column.FromNullable(groups)` | `Column.FromNullable groups` |
| Values with a flag for each | `Column.Copy(values, present)` | `Column.ofMasked present values` |
| Keys with an explicit order | `Column.Categorical(stageNames, stageOrder)` | `Column.ofCategorical stageOrder stageNames` |
| Existing numeric points | `Plots.Points(points)` | `Plots.ofPoints points` |
| Application records | `Plots.Points(rows, r => r.Time, r => r.Value)` | `rows \|> Plots.pointsBy (fun r -> r.Time) (fun r -> r.Value)` |
| Layer from records | `Mark.Line(rows, r => r.Time, r => r.Value)` | `rows \|> Mark.lineBy (fun r -> r.Time) (fun r -> r.Value)` |

Plot pairs ordinary columns by position. The caller must supply the same rows in the same order. A factory rejects
unequal lengths, but columns carry no row keys that would reveal a different order. For records, `Points` and `Line` on
`Plots` and `Mark`, and `pointsBy` and `lineBy` in F#, read both coordinates from each record in one pass. They do not
sort or combine records. A missing coordinate excludes that pair and leaves the other pairs at their original row
numbers.

For `IReadOnlyDataFrame`, create a source that resolves typed handles by name or position, checks `IReadOnlySeries<T>`
once and snapshots each selected column on first use. Require the caller to keep the frame stable until all selected
columns have been read. Reject an absent name, ambiguous name or mismatched element type at binding. Retain names
and labels for default guides. Offer an explicit projection for an unsupported type.

Every path copies except `Column.Share`. An `ImmutableArray<T>` cannot change through its own members, so the column
keeps the caller's storage with no copy. A caller with a large array that it will never write again can wrap it once
with `ImmutableCollectionsMarshal.AsImmutableArray`. That call is the caller's promise, and the name says so. Do not add
a sharing overload for a plain array or `Memory<T>`.

### Two columns from a frame

Assume a frame with two numeric columns, `dose` and `response`. The axis titles come from the column names. If the
columns on one axis have different names, that axis gets no title until the caller gives it one.

```csharp
var source = Source.FromFrame(frame);
var dose = source.Column<double>("dose");
var response = source.Column<double>("response");
var figure = Figure.Single(Plots.Points(dose, response));
```

```fsharp
let source = Source.ofFrame frame
let dose = Source.column<float> "dose" source
let response = Source.column<float> "response" source
let figure = Plots.pointsColumns dose response |> Figure.single
```

### Ordered counts

```csharp
int[] codes = [70, 40, 70];
var stages = CategorySet.CreateOrdered(40, 10, 70);
var answers = Series.Create(codes, "stage", stages);
var bars = Plots.Counts(answers).WithY(Axis.Linear().WithTitle("Responses"));
var figure = Figure.Single(bars).WithTitle("Responses by stage");
```

```fsharp
let stages = CategorySet.CreateOrdered(ReadOnlySpan<int>([| 40; 10; 70 |]))
let answers = Series.Create([| 70; 40; 70 |], "stage", stages)
let figure =
    Plots.counts answers
    |> Panel.withY (Axis.linear |> Axis.withTitle "Responses")
    |> Figure.single
    |> Figure.withTitle "Responses by stage"
```

`Counts` includes every declared category. The table's `SourceRows[2]` holds rows 0 and 2 for code 70, while
`SourceRows[1]` is empty for code 10. Value labels such as Started, Practicing and Complete change only the display.
For an array with no name or labels, `Column.Categorical(codes, [40, 10, 70])` declares the same order in one call.
`Bars(categories, heights)` takes one height per category. Aggregate repeated categories before calling it.

### Grouped bars

To [compare series within a category](../plot/samples/GroupedBars/), use one layer per series.
Apply `WithBarLayout(BarLayout.Grouped)` to the panel in C# or pipe it to `Panel.withBarLayout BarLayout.Grouped`
in F#. The default is `BarLayout.Overlay`. Both layouts require matching category keys, labels and order.
Use the same declared levels on each series when some pairs are missing. An empty layer keeps its place.

Each grouped bar table retains the original `category` and `height` columns for complete pairs, with
`SourceRows` and `OmittedRows`. Counts keep their frequencies and group membership. The summary gives
the position of each series in the group.

### Stacked bars

Choose `BarLayout.Stacked` to [add the contributions within each category](../plot/samples/StackedBars/).
The same category rules apply as for grouped bars. The layers accumulate in paint order from zero,
with separate totals for positive and negative values. Missing pairs contribute nothing.

Each bar or count table also gives the exact `start` and `end` of each segment. Read them with
`ExactValues` even when a cumulative sum exceeds the range of the original type. The original height
or count, category and source rows remain available. The summary reports segments and omissions.

### A histogram that remains inspectable

```csharp
double[] values = [0, 1, 1, 2, 4];
double[] edges = [0, 1, 4];
var bars = Mark.Histogram(values, Bins.Edges(edges), HistogramScale.Density).WithKey("heights");
var result = Figure.Single(Panel.Create(bars)).Prepare();
var table = result.GetTable("heights");
```

```fsharp
let edges = Bins.edges [| 0.; 1.; 4. |]
let bars =
    [| 0.; 1.; 1.; 2.; 4. |]
    |> Mark.histogram edges HistogramScale.Density
    |> Mark.withKey "heights"
let result = bars |> Panel.single |> Figure.single |> Figure.prepare
let table = result.GetTable("heights")
```

Find a table by the key of the layer that produced it. `GetTable` throws an argument error for an unknown key, a layer
without a table or a key used in several panels. `TryGetTable` returns false in each case. Use
`result.GetTable("panel-2", "heights")` or the corresponding overload of `TryGetTable` to select a panel. For a layer
replacement, use `figure.ReplaceLayer("panel-2", "heights", bars)` or `Figure.replaceLayerIn` in F#.

To find the tables without knowing their keys, go through `result.Tables`. Each entry has the panel key, the layer key
and the table. An entry holds the table and not only its keys, because a surface has no panel key to look it up with.

The table gives its `RowCount`, its `Names` and, from `GetColumnType`, the type of each column. Use `TryGetValues<T>` to
read the columns whose types your code handles. Finding a type is not enough to read its values. A category can have a
key of the caller's own type, and code that learns such a type only at run time needs reflection to call the method.

The table has lower bound, upper bound, count and density columns. The counts are 1 and 4. The
density heights are 1/5 and 4/15. The areas sum to one. Inspect these values without decoding a
graphic. Bars of one color are [filled as one path](drawing.md#a-small-recording-api), so no line shows
where two of them meet. A count histogram needs an explicit conversion to expected bin counts before comparison.

### Step lines

Use `Plots.Step(x, y, StepPosition.End)` or `Plots.step StepPosition.End x y` to hold each height until
the next position, as in the [stock example](../plot/samples/StepLine/). Use `StepPosition.Start` to
change at the earlier position instead. For a layer, use `Mark.Step` or `Mark.step`. The table contains
one row per complete observation. The summary names the end of the interval where the height changes.

### Sample a function or distribution

To [overlay a distribution](../plot/samples/FunctionCurve/) on a density histogram, add
`Mark.Function(model.Density, domain, sampleCount)` in C# or `Mark.functionCurve domain sampleCount model.Density`
in F#. Use `Plots.Function` or `Plots.functionCurve` to make a panel with the curve alone. To compare two curves, give
both the same domain and count, as in the [dose example](../plot/samples/DoseCurves/).

The count includes both endpoints. The layer samples once, in ascending order, before returning. Its table has
one row per grid position. Read `x` and `y` as doubles. Nonfinite results are NaN in the table and gaps on the page.
The [sampling rules](plotting-rendering.md#statistical-recipes) explain the limits of a fixed grid.

### Lines of equal value

Use `Mark.Contours` to draw [lines of equal value](../plot/samples/Contours/) over two inputs. It takes x positions, y
positions and a tensor with a row for each y and a column for each x. It also takes a function, a range for each input
and the number of positions along each.

| Input | Levels | C# | F# |
| --- | --- | --- | --- |
| Tensor | Chosen by Plot | `Mark.Contours(x, y, values)` | `Mark.contours x y &values` |
| Tensor | Given | `Mark.Contours(x, y, values, levels)` | `Mark.contoursAt levels x y &values` |
| Function | Chosen by Plot | `Mark.Contours(f, xRange, yRange, 101, 81)` | `Mark.functionContours xRange yRange 101 81 f` |
| Function | Given | `Mark.Contours(f, xRange, yRange, 101, 81, levels)` | `Mark.functionContoursAt levels xRange yRange 101 81 f` |

One layer draws all the levels, so it has one style and one legend entry. Separate line layers for each level would
differ only in color, and the layout would report `IndistinctSeries`. Each line has its level as a label. If a line has
no room for one, the layout says so with a `NotEnoughSpace` warning and still draws the figure. The table gives the
level of each point, and `EmptyLevels` lists the levels without a line. The [contour
rules](plotting-rendering.md#statistical-recipes) say how the lines are found and labeled.

### An empirical cumulative distribution

```csharp
var curve = Mark.Ecdf([4, 1, 2, 2, 4, 4]).WithKey("readings");
var table = Figure.Single(Panel.Create(curve)).Prepare().GetTable("readings");
var shares = table.ExactValues("probability");
```

```fsharp
let curve = Mark.ecdf [| 4; 1; 2; 2; 4; 4 |] |> Mark.withKey "readings"
let result = curve |> Panel.single |> Figure.single |> Figure.prepare
let shares = result.GetTable("readings").ExactValues("probability")
```

The [empirical distribution](../plot/samples/Ecdf/) gives the fraction of observations at or below each value.
The three jumps are at 1, 2 and 4. The counts are 1, 2 and 3, so the cumulative shares are 1/6, 1/2 and 1.
The `value` column keeps the type of the readings. The `count` column and `SourceRows` give the size and
membership of each group of ties. Use `Plots.Ecdf` or `Plots.ecdf` to make the panel in one call.

### Box plots

Draw a single sample with `Plots.BoxPlot(values)` or `Plots.boxPlot values`. Use two arrays to
[compare groups](../plot/samples/BoxPlots/). In C# call `Plots.BoxPlot(routes, minutes)`. In F# call
`Plots.boxPlotBy routes minutes`. Use the corresponding `Mark` functions to add a layer to a panel.

The [prepared table](../plot/src/Axiotypic.Plot/README.md#draw-box-plots) gives one row per observed category.
Inspect the five positions with `ExactValues`. Read the quantile method from `Values<QuantileMethod>("method")`.
Each entry of `OutlierRows` is a subset of the corresponding `SourceRows` entry, in original row order.
Fixed limits can hide an outlier on the page. The table and summary still include it.

### Residuals against fitted values

Use `Plots.Residuals(fit)` or `Plots.residualsOfFit fit` for a Numerics least-squares result. The
[residual example](../plot/samples/Residuals/) supplies the fitted values and signed residuals directly.
The panel labels the axes and adds a zero reference for complete pairs. Use `Mark.Residuals` for points alone.
Read the fitted values, residuals and input row indices from the point table, keyed `residuals` in the panel.

### Sample and theoretical quantiles

Use `Plots.QqPlot(values, distribution)` in C# or `Plots.qqPlot distribution values` in F# to compare a sample
with a continuous distribution from Statistics. The [normal quantile example](../plot/samples/QqPlot/) keeps
one point for each score, even when two scores agree. The `Mark` functions let you add those points to a panel. The
[residual example](../plot/samples/ResidualQuantiles/) uses the source rows to name the cells of a fitted table.

Read `probability` with `ExactValues` for the midpoint probability, `theoretical` with `Values<double>` for the
horizontal coordinate and `observed` with `Values<T>` for the original value. Each entry in `SourceRows` gives
the original index. The [ordering and tail rules](plotting-rendering.md#statistical-recipes) apply before clipping.

### Ranges and error bars

Pass the position, lower bound and upper bound together to [draw intervals](../plot/src/Axiotypic.Plot/README.md#draw-ranges-and-error-bars).
`Mark.RangeX` and `Mark.RangeY` name the axis that carries the endpoints. Each interval contributes one row to the
table and to the accessible count. Keep the original position key in the table even when a categorical axis uses its
index for drawing. A point layer can supply an estimate independently of either bound.

### Filled areas

Use `Plots.Area(x, y, baseline)` or `Plots.area baseline x y` to shade the space between a curve and a
fixed value. For a layer, use `Mark.Area` or `Mark.area`. The [filled area example](../plot/samples/FilledArea/)
crosses the target twice. Supply the baseline in the numeric type of y. Each complete pair contributes
one row to the table, with columns `x`, `y` and `baseline`. The summary reports the baseline even for empty input.

### Text

Use `Mark.Text(x, y, labels)` or `Mark.text x y labels` to [name positions](../plot/src/Axiotypic.Plot/README.md#name-positions-with-text).
Choose the side and the distance with `WithTextPlacement(TextPlacement.Right, 8)` or `Mark.withTextPlacement`. This is a
setting of the layer, like a marker, so both languages have the same default and other marks reject it. Add
`WithTextConnector(TextConnector.Arrow)` or `Mark.withTextConnector TextConnector.Arrow` for an arrow from the nearest
edge of the measured box to the point. `TextConnector.Line` draws the shaft without a head. A connector keeps the label's
color and opacity, and its head has a fixed size in page units. If the box covers the point or leaves too little room for
the head, the label remains and `OmittedConnector` identifies its row. Text is no
series, so it has no legend entry. A problem with a label has the channel `label` and its source row. Two labels that
overlap are both drawn, and the layout has an `OverlappingLabels` warning. One diagnostic has only one layer and row, so
`Overlapped` holds those of the other label, or the axis and the text of a tick.

### Bands

Call [`Mark.Band`](../plot/src/Axiotypic.Plot/README.md#fill-a-band) with numeric or UTC x positions and the two y bounds.
Use `Mark.band` for arrays or `Mark.bandColumns` for columns in F#. Supply the intervals directly. A missing value in
any column leaves a gap. Complete rows must have strictly increasing positions and ordered bounds, even across gaps
or on reversed axes. Preparation reports the offending source row. The table preserves the original types and row
numbers in the same way as a range. The summary counts complete intervals, including those outside the plot.

For an [uncertainty band](../plot/samples/UncertaintyBand/), pass a `BandInterval` as the fourth argument to
`Mark.Band`. In F# pass it first to `Mark.uncertaintyBand` or `Mark.uncertaintyBandColumns`. Read the kind,
level and coverage from `PreparedTable.Interval`. The interval labels the bounds and leaves their positions unchanged.

### Grouping and small multiples

Grouping, color by group and facets are still proposals. Assume a frame with `when`, `reading`, `site` and
`instrument`. Bind once and reuse the selected columns.

```csharp
var source = Source.FromFrame(frame);
var time = source.Column<DateTimeOffset>("when");
var reading = source.Column<decimal>("reading");
var instrument = source.Column<string>("instrument");
var site = source.Column<string>("site");

var trend = Mark.Line(time, reading).GroupBy(instrument).ColorBy(instrument);
var page = Figure.FacetColumns(Panel.Create(trend).WithX(Axis.Utc()), site, SharedScale.Y);
```

```fsharp
let source = Source.ofFrame frame
let time = Source.column<DateTimeOffset> "when" source
let reading = Source.column<decimal> "reading" source
let instrument = Source.column<string> "instrument" source
let site = Source.column<string> "site" source

let page =
    Mark.lineColumns time reading
    |> Mark.groupBy instrument
    |> Mark.colorBy instrument
    |> Panel.single
    |> Panel.withX Axis.utc
    |> Figure.facetColumns site SharedScale.Y
```

Both languages pass the same `SharedScale` value, one of `None`, `X`, `Y` or `Both`. A pair of
Boolean arguments in C# and an enumeration in F# would be two vocabularies for one choice.

Grouping partitions paths. Style mapping chooses colors. A constant `WithColor` sets paint and adds no category to the
legend. The [layer settings](../plot/src/Axiotypic.Plot/README.md#style-a-layer) also include `WithOpacity` for all
marks and `WithLineWidth` and `WithDashes` for lines, step lines, sampled functions, contours, ECDFs, ranges, box plots
and rules. `WithMarker` and `WithMarkerSize` set the points of scatter, residual and Q–Q plots and the outliers of box
plots. `WithFillPattern` sets the pattern of bars, counts, histograms and rectangles. F# has the same settings, such as
`Mark.withColor` and `Mark.withDashes`. A mark rejects a setting that it cannot use. Each setting leaves the source
columns, exact tables and description unchanged. Reject a varying line color within one path until segment styles are
defined. Give matching instruments the same color and dash across sites, even when a site lacks a series. Preserve row
order within a group. A stable sort by time is an explicit transformation.

## Colors from numbers

Use `Layer.WithColorValues(values)` or `Mark.withColorValues values` to give each point the color of a number. The panel
holds the scale, with `Panel.WithColorScale` or `Panel.withColorScale`, because one color bar explains every layer in
it. `Figure.WithSharedColorScale()` or `Figure.withSharedColorScale true` uses one scale and one bar for a grid. See the
[example](../plot/src/Axiotypic.Plot/README.md#color-points-by-a-number) in both languages.

The name keeps amounts apart from groups. `WithColorValues` takes numbers and has a color bar. The proposed
[`ColorBy`](#grouping-and-small-multiples) takes categories and has a legend. A number that names a group, such as a
route, belongs in `ColorBy`.

A `ColorScale` has no colors of its own. It says which numbers it covers and whether they have a middle value. The theme
chooses the [colors](../plot/eng/Color-scales.md), as it does for a series. Every layer that turns numbers into colors
uses the same scale and bar.

### Heat maps

Use `Mark.HeatMap` to show a [table of numbers as colored cells](../plot/samples/HeatMap/).

| Input | C# | F# |
| --- | --- | --- |
| Matrix with a row for each y and a column for each x | `Mark.HeatMap(x, y, values)` | `Mark.heatMapOfMatrix x y &values` |
| Arrays with a row for each cell | `Mark.HeatMap(x, y, values)` | `Mark.heatMap x y values` |
| Columns with a row for each cell | `Mark.HeatMap(x, y, values)` | `Mark.heatMapColumns x y values` |

* **Categories only.** Both axes show categories, even for numeric labels. Cells with edges at measured positions would
  need the edges as input, and a matrix of labels has none.
* **The first row at the top.** A reader compares the picture with the printed matrix. `Axis.Reverse` turns it around,
  as it does for any axis.
* **Missing and zero.** A missing cell has lines and never a color of the scale. A pair that no row has is missing too.
  Calling it zero would invent a number.
* **One number for each cell.** Two rows for one cell fail preparation. A mean or a sum is the caller's decision.
* **Cell labels are a request.** `WithCellLabels` writes the numbers. Without it a large matrix stays readable, and the
  table has every number either way.

Report a fixed color on a layer with color values during preparation and not in the call. The two calls can then come in
either order with the same result. Sharing by row or by column is left out until a figure needs it.

## Numeric ticks

Use `Axis.WithTicks(values)` or `Axis.withTicks values` to label positions in data units. For literal labels use
`Axis.WithTicks(values, labels)` or `Axis.withTickLabels values labels`. The [residual example](../plot/src/Axiotypic.Plot/README.md#choose-numeric-ticks)
shows both forms and how to restore automatic ticks. An empty list hides ticks. The data still determine the
limits unless the caller sets them.

Check order, missing and nonfinite values, and label counts and uniqueness when the caller supplies the arrays.
Check the scale kind and domain during preparation. A shared group uses the same request on every panel.
Keep the position type's precision through projection. In F#, `MeasuredPlot.withXTicks` and
`MeasuredPlot.withYTicks` check the units against the corresponding axis.

## Tick formats

Use `Axis.WithTickFormat(TickFormat.Percent(0))` or `Axis.withTickFormat (TickFormat.Percent 0)` for percentages, and
`TickFormat.Fixed` for a fixed number of decimal places. `TickFormat.Automatic` restores the default. The
[example](../plot/src/Axiotypic.Plot/README.md#format-tick-labels) shows both languages.

On a UTC axis use `TickFormat.Year`, `MonthAndYear`, `Date`, `Time` or `DateAndTime`. There is an
[example](../plot/src/Axiotypic.Plot/README.md#format-dates-and-times) for these too. They are values without settings.
The precision of a time follows the visible ticks, as it does without a format. Take no .NET format string, because
Plot could not tell which parts of a date it leaves out.

A format is a value of its own, so that panels can compare formats and other guides can take one later. It never
changes data, limits or summaries. Check the scale kind, literal labels and shared formats during preparation. Check
the text during layout, because it depends on the culture and the visible ticks.

## Grid lines

Use `Axis.WithGridLines()` or `Axis.withGridLines true` to continue each major tick of an axis across the plot area.
Pass `false` to hide the lines, which is the default. The [example](../plot/src/Axiotypic.Plot/README.md#draw-grid-lines)
shows both languages. The setting belongs to one panel. Panels that share a scale can choose different lines, so a
difference is no conflict.

## Minor ticks

Use `Axis.WithMinorTicks(values)` or `Axis.withMinorTicks values` to add shorter marks without labels at positions in data
units. An empty list removes them, and an axis has none by default. `Axis.WithMinorGridLines()` and
`Axis.withMinorGridLines true` continue them across the plot area. That setting is separate from the one for major ticks,
so an author can show either kind of line or both. The [example](../plot/src/Axiotypic.Plot/README.md#add-minor-ticks)
shows both languages.

Check the positions as for [numeric ticks](#numeric-ticks). During preparation, reject a position that the axis, or
another panel of a shared group, also requests as a major tick. Compare all requested positions, including those outside
the limits. Accept a minor tick that meets an automatic major tick, because the caller does not choose those. In F#,
`MeasuredPlot.withXMinorTicks` and `MeasuredPlot.withYMinorTicks` check the units.

## Equal units

Use `Panel.WithEqualUnits()` or `Panel.withEqualUnits true` to give one unit the same length on both axes. Pass `false`
to restore the default. The [example](../plot/src/Axiotypic.Plot/README.md#compare-distances-in-any-direction) shows
both languages. The setting belongs to the panel, because it ties its two axes together.

Accept two linear axes only. Report any other kind during preparation, with one `AxisTypeMismatch` for each axis. Keep the
limits, and [shorten one axis](plotting-rendering.md#portable-rendering) instead. In F#, `MeasuredPlot.withEqualUnits`
requires the same unit of measure on both axes.

## UTC axes

Select [a UTC axis](../plot/src/Axiotypic.Plot/README.md#plot-instants-on-a-utc-axis) with `Axis.Utc()` or `Axis.utc`.
For fixed limits pass increasing instants to `Axis.Utc(start, end)` or `Axis.utcBetween start finish`.
Each limit can have its own type. This lets Plot reject a local or unspecified `DateTime` before any implicit
conversion to `DateTimeOffset` could supply the machine's offset.

Use `DateTimeOffset`, UTC `DateTime` or `DateTime64` on either axis. Keep the input type, offset and source row
in tables. Compare instants in UTC when ordering bands and range bounds. `ToPosition` accepts each instant type
and `FromPositionUtc` returns a `DateTimeOffset` with offset zero.

Use `Axis.WithUtcTicks(dates)` or `Axis.withUtcTicks dates` to place calendar labels at chosen instants. The
[forecast example](../plot/samples/UtcAxis/) shows both languages and a [date format](#tick-formats). For literal
labels use `Axis.WithUtcTicks(dates, labels)` or `Axis.withUtcTickLabels dates labels`. Check strict order in UTC
and reject two offsets for the same instant. On shared axes compare all requested instants in UTC and their labels
before clipping to the final limits. As with [numeric ticks](#numeric-ticks), an empty array hides ticks.
Clear a request with `Axis.WithAutomaticTicks()` or `Axis.withAutomaticTicks`.

## Logarithmic and square-root axes

Use `Axis.Log10()` for positive amounts or `Axis.SquareRoot()` for nonnegative amounts. The F# values are
`Axis.log10` and `Axis.squareRoot`. Both accept the same numeric types as a linear axis. They infer limits
before projecting the data and accept fixed ranges and reversed directions. See the
[paired examples and domain rules](../plot/src/Axiotypic.Plot/README.md#use-a-logarithmic-or-square-root-axis).

Keep statistics, tables, ticks and summaries in data units. Reject an invalid coordinate on a complete row
with `InvalidData`, even outside fixed limits. A log axis cannot place the baseline of a bar. A two-point
fitted line on either transformed axis gives `AxisTypeMismatch`. Sample the function explicitly in data space.

## Surfaces

A [surface](../plot/samples/Surface/) shows the shape of a value over two inputs in one picture. It hides part of
itself, so it explains better than it measures. The [guide](../plot/src/Axiotypic.Plot/README.md#draw-a-surface) sends
readers who need values to the [lines of equal value](#lines-of-equal-value). `WithFloorLines` is approved for
[#1817](https://github.com/axiotypic/axiotypic-dotnet/issues/1817) but not yet written.

Fit a line to the points (−1, −1), (0, 1) and (1, 0). These examples draw the root mean squared error for each slope and
intercept, with lines of equal error on the floor.

```csharp
static double Error(double slope, double intercept) =>
    Math.Sqrt(0.5 + 2 * Math.Pow(slope - 0.5, 2) / 3 + intercept * intercept);

var surface = Plots.Surface(Error, new Range<double>(-2, 3), new Range<double>(-1.5, 1.5), 51, 31)
    .WithX(Axis.Linear().WithTitle("Slope"))
    .WithY(Axis.Linear().WithTitle("Intercept"))
    .WithZ(Axis.Linear(new Range<double>(0, 3)).WithTitle("Error"))
    .WithFloorLines([1, 1.5, 2, 2.5])
    .WithView(turn: 30, elevation: 30);

var bowl = Figure.Single(surface).WithTitle("Error by slope and intercept");
var errors = bowl.Prepare().GetTable("surface");
```

```fsharp
let error slope intercept =
    sqrt (0.5 + 2. * (slope - 0.5) ** 2. / 3. + intercept * intercept)

let bowl =
    Plots.surfaceFunction (Range<float>(-2., 3.)) (Range<float>(-1.5, 1.5)) 51 31 error
    |> SurfacePanel.withX (Axis.linear |> Axis.withTitle "Slope")
    |> SurfacePanel.withY (Axis.linear |> Axis.withTitle "Intercept")
    |> SurfacePanel.withZ (Axis.linearBetween (Range<float>(0., 3.)) |> Axis.withTitle "Error")
    |> SurfacePanel.withFloorLines [| 1.; 1.5; 2.; 2.5 |]
    |> SurfacePanel.withView 30. 30.
    |> Figure.ofSurface
    |> Figure.withTitle "Error by slope and intercept"

let errors = bowl.Prepare().GetTable("surface")
```

For values that already exist, call `Plots.Surface(x, y, values)` or `Plots.surface x y &values`. The tensor has a row
for each y and a column for each x. The types of these arguments, the order of the samples and the rules for missing
values are those of the lines of equal value. A surface needs at least two positions along each axis, because a single
row has no cells. Fewer throw an argument error.

### Where a surface lives

**A panel of its own.** `SurfacePanel` holds one surface and three axes. It has no `Add`, so a 2D layer cannot enter it
and the compiler says so. With a third axis on `Panel`, every kind of mark would have to handle or refuse that axis. So
would bar layouts, equal units, shared axes and `PanelLayout`. In other ways it works as a `Panel` does. It is an
`IContentSource`, so a report shows its picture and tables. `ToString` gives its summary, and two surfaces with equal
data and settings are equal.

**A figure of its own.** `Figure.Single(surface)` is the only way to draw one. `Figure.Grid` keeps taking `Panel`
values. Title, description, theme, tables, SVG and PNG work as for any figure. A later change can add a common base type
and an overload of `Grid` that takes it. That change first has to settle what a shared axis or legend means beside a
surface.

**What the overloads break.** In C#, `Figure.Single(null!)` does not compile, because both overloads accept a bare null.
Cast it to `Panel`. Code that stores the method without a type also stops compiling, in both languages. Give the type,
as in `Func<Panel, Figure> make = Figure.Single;` or `let make: Panel -> Figure = Figure.Single`. The later overload of
`Grid` has a similar effect on a call with no cells, such as `Figure.Grid(1, 1)`. That call always throws today.

**What the lists hold.** `Figure.Surface` returns the surface, or null for a figure with 2D panels. `Figure.Panels`,
`Figure.PanelKeys` and `PlotLayout.Panels` are empty for a surface. A `PanelLayout` turns a page position back into an x
and a y. A position on a surface has no single answer. `PreparedFigure.Tables` has one entry, with the key `surface` and
a null panel key.

**Members that read the lists.** These must not take an empty list to mean an empty figure. `PreparedFigure.IsEmpty` is
true only if no cell has all four values. Two figures are equal only if their surfaces are equal too. `Rows` and
`Columns` are 1. `WithSharedX`, `WithSharedY` and `WithSharedLegend` return the same figure, as they do for one panel.
`ReplaceLayer` throws `ArgumentException`, because a surface has no layers. So does `GetTable` with a panel key.

### The view

`WithView` takes two angles in degrees. At a turn of 0, x runs to the right and y runs away from the reader. A positive
turn moves the box clockwise, seen from above. Any finite turn is valid. The elevation is the height of the eye above
the floor, from 0 up to but not including 90. Other values throw `ArgumentOutOfRangeException`.

**The default is a turn of 30 and an elevation of 30.** The floor is square and the box is half as high as it is wide.
Both floor axes then increase to the right. The choice comes from the surface above, drawn at this turn with automatic
limits. Its lowest point stays in view at any elevation from 29° up. In a box 0.7 as high as it is wide, it takes 38°.
An elevation of 20.5° hides the point in both boxes. A deeper bowl or another turn can still hide it, so the summary
gives its position.

### Axes, limits and tables

* **Axes.** Use linear, logarithmic or square-root axes, in either direction. Report `AxisTypeMismatch` for the others.
  The grid sets the x and y limits with no margin. The z axis includes every value and adds the usual 5%.
* **Minor ticks.** Report `AxisTypeMismatch`, because a surface does not draw them.
* **Grid lines.** Always draw them at each tick, on the floor and the two far walls. `Axis.WithGridLines` has no effect
  on a surface. An axis does not record whether the caller asked for no lines or never set them.
* **Fixed limits.** Preparation first rejects a value that the axis cannot place, such as 0 on a log axis, with
  `InvalidData`. This applies even outside fixed limits, as in 2D. Then cut the surface where it leaves the box, as a
  line is cut in 2D. If fixed z limits leave out a value that the axis can place, the layout succeeds with one
  `OutsideLimits` warning. It names the position farthest outside, taking the first in row order from a tie, and counts
  the others.
* **Floor lines.** `WithFloorLines()` chooses the levels and `WithFloorLines(levels)` takes them. Both draw the lines of
  #1816 under the surface. They have no labels, because the surface could cover one. The table `floor` is the table of
  #1816 for the same grid and levels. It has a row for each point, with its level, line number, x and y.
* **Table.** `surface` has a row for each grid position, with columns `x`, `y` and `z`. All x positions for the first y
  come first. `OmittedRows` lists the missing positions. The row of a diagnostic is a row of this table.
* **Summary.** State the ranges, the size of the grid, the missing positions and both angles. Give the lowest and
  highest values to four significant digits, including final zeros, with their positions. The example gives 0.7071 and
  2.630. List up to ten equal values, then count the rest.
* **Color.** `WithColor` sets the fill. The default is the light blue of the first series on the dark theme, in both
  themes, because the lines are hard to see on the darker blue of the light theme. The lines on the surface take a
  darker shade of it. Throw `ArgumentException` for a color that is not opaque, because hidden cells would show through
  it.

The [rendering page](plotting-rendering.md#a-surface-in-a-box) gives the projection, the paint order and the label
rules.

## Views

A view says which part of a prepared figure to show and which mark is selected. `ViewState` is immutable, as a figure
is. Each action returns another view, so an app can keep several views of one figure, and a test can replay a list of
positions and keys without a window.

```csharp
var view = ViewState.Create(prepared);
var layout = view.VisibleFigure.Layout(new SizeD(640, 480), style);
var position = layout.Panels[0].PlotArea.Center;
view = view.SelectAt(layout, position).Zoom(layout, position, 1.25).Apply(ViewAction.SelectNext);
```

```fsharp
let start = View.create prepared
let layout = start.VisibleFigure.Layout(SizeD(640., 480.), style)
let position = layout.Panels[0].PlotArea.Center

let view =
    start
    |> View.selectAt layout position
    |> View.zoom layout position 1.25
    |> View.apply ViewAction.SelectNext
```

* **A range is not a filter.** `VisibleFigure` has the same layers and tables with other axis limits, so a zoom cannot
  change a count or a fit. It is a `PreparedFigure`, so every way to draw one works for a view.
* **The range is a share of the axis.** The view keeps the two ends as shares of the prepared axis, in proportion to the
  distance on the page. Panning and zooming then work alike on linear, logarithmic, square-root and UTC axes. The limits
  come from the prepared ones each time, and a whole range gives exactly those back.
* **The layout finds marks and the view keeps one.** `FindItems` needs page positions. A selection is a row or a bin, so
  it stays correct after a resize or a reversed axis. The keys need no layout at all.
* **A bin has no row of its own.** `Row` is null for a bin. `SourceRows` has every row that the bin counts, from the
  table that preparation made.
* **A limit is inside the range.** A `decimal`, `double` or `float` with the same text as a limit stays visible. The
  `float` 0.6 is slightly more than 0.6, so a limit that reads 0.6 includes both. `Half` and `BFloat16` round too much
  for this. The reported limits are rounded, so a pointer action works from the limits that the layout drew.
* **The keys select only what is drawn.** They have no page, so the painter skips a histogram bar by a rule that needs
  none. It skips a bar of at most a billionth of either axis. It also skips one that a limit cuts to at most a hundred
  thousandth, because such a bar only touches the limit.
* **A changed layer clears the selection.** `WithFigure` keeps it only if the key, the kind and all values of the layer
  are the same. On an axis of categories it compares their keys and labels too. Without keys for the observations,
  nothing says that row 3 of the new data is the same observation as before.
* **Hosts own the input.** Plot has no events, timers or key bindings. It names the actions in `ViewAction`, and the
  host decides what starts each one.

The [sample](../plot/samples/SelectAndZoom/) has two views and reads its input as commands. Lines, bars and the other
marks have no items yet. Linked views, selection by a rectangle and a spatial index for very large scatter plots are
also left for later. `FindItems` looks at every point.

## Units and measurement scales

Support F# units at the point where values and limits meet. `MeasuredPlot` keeps both units through
composition, then hands a finished panel to the common API.

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols

let times = [| 0.0<s>; 1.0<s>; 10.0<s> |]
let distances = [| 0.0<m>; 2.0<m>; 16.0<m> |]
let panel =
    MeasuredPlot.line times distances
    |> MeasuredPlot.withYLimits 0.0<m> 20.0<m>
    |> MeasuredPlot.withTitles "Time (s)" "Distance (m)"
    |> MeasuredPlot.toPanel
```

`MeasuredPanel<'X,'Y>` carries two measure parameters. It holds the limits, margins and titles until `toPanel` builds
the axes, so any can come first. Passing seconds as a distance limit must
fail compilation. Provide a decimal path too. Include negative compilation tests in API review.
[F# measures are erased](https://learn.microsoft.com/en-us/dotnet/fsharp/language-reference/units-of-measure).
Ordinary numeric arrays and display titles alone cannot restore them. Require a runtime binding
to retain checked units after `toPanel` or when mixing independently authored layers.

The proposed adapter for [measured projections](../site/guides/measurements/select-observations.qmd)
will carry units and original source indices at runtime. A projected quantity from C# should need only
`Column.FromMeasured(projection)`. In F# offer `Column.ofMeasured projection` and checked decimal bindings using
[Values.FSharp](../values/src/Axiotypic.Values.FSharp/README.md). Preserve precision, validity and category keys.
Require a common unit for a shared axis, or an explicit conversion with a rounding policy. If units clash or paired
projections have different source indices, report a typed error before drawing, even for columns of equal length.
Reject a numeric mean of nominal codes. For ordered categories use ranks for ordering and observed-category summaries.
Never interpolate their codes as magnitudes.

## Errors, rendering and updates

Use ordinary argument errors for invalid factory calls such as different lengths. When a figure combines inputs, report
all resolvable errors together. `Prepare` and `Layout` throw a `PlotException` that holds the diagnostics. `TryPrepare`
and `TryLayout` return the same diagnostics as values. `Figure.tryPrepare` and `Figure.tryLayout` return an F# `Result`.

A `PlotDiagnostic` has a code, a message and, where they apply, the panel, layer, channel and original
row. Callers test the code and never the message. When Typography declines a label, `Label` holds the
label and `Text` holds Typography's own diagnostic, with the range and the script.

A style can request replacement glyphs. A successful layout lists replacements in `PlotLayout.Diagnostics` alongside
warnings about precision or indistinguishable series. The examples below select just the text warnings.

```csharp
if (prepared.TryLayout(new SizeD(640, 480), style, out var layout, out var diagnostics))
{
    layout.WriteSvg(svg);
    foreach (var replaced in layout.Diagnostics)
    {
        if (replaced.Text is { } text)
        {
            Console.Error.WriteLine($"Replaced part of '{replaced.Label}': {text.Code}");
        }
    }
}
else
{
    foreach (var diagnostic in diagnostics)
    {
        Console.Error.WriteLine($"{diagnostic.Code}: {diagnostic.Message} {diagnostic.Text?.Code}");
    }
}
```

```fsharp
match prepared |> Figure.tryLayout (SizeD(640., 480.)) style with
| Ok layout ->
    layout.WriteSvg(svg)

    for replaced in layout.Diagnostics do
        match replaced.Text with
        | Null -> ()
        | NonNull text -> eprintfn $"Replaced part of '{replaced.Label}': {text.Code}"
| Error diagnostics ->
    for diagnostic in diagnostics do
        match diagnostic.Text with
        | Null -> eprintfn "%A: %s" diagnostic.Code diagnostic.Message
        | NonNull text -> eprintfn "%A: %s %A" diagnostic.Code diagnostic.Message text.Code
```

Distinguish invalid data, an empty selection, precision loss and an unsupported host feature. A drawing backend cannot
fix invalid input by omitting a layer.

Two mismatches need a named diagnostic, since the type system cannot catch them at the call.

* **Axis and column.** An axis is not generic, so `Axis.Linear` over a text column, or a `Range<int>` domain on an axis
  that carries dates, compiles. `Prepare` reports it with the axis, the layer, the channel and both types. With no axis
  given, a column with declared categories gets a category axis and any other column gets a linear one. `Range<T>`
  accepts number types only, so instants need `Axis.Utc`.
* **Text the engine cannot place.** A label can hold text in a script that
  [Typography declines](typography.md#what-the-first-preview-qualifies). `Layout` then fails with
  the label, the source range and the script, and writes no partial figure. A caller can ask for a
  visible replacement glyph through the [text style](typography.md#what-the-first-preview-qualifies).
  `PlotLayout.Diagnostics` then says which labels were replaced.

A convenience writer prepares and lays out the figure once. Reuse `PreparedFigure` for several sizes, the data table and
application integration. In a Windows application, a local helper such as `WinUiChart.TryBind(chart, prepared)` checks
the host's capabilities and returns specific reasons on failure. This helper and the Windows SDK dependency belong to
the app. Let the caller opt into a portable view explicitly. A successful binding owns subscriptions until disposed.
Replacing the figure preserves compatible view state by key.

Keep the following behaviors in the paired example suite from the first release.

| Exercise | Required outcome |
| --- | --- |
| Build from arrays, mutate the originals and re-render | Same table, geometry and labels |
| Pass an F#-built figure to C# and the reverse | Same types and diagnostics, no serialization |
| Supply a gap as NA, a validity bit or an absent F# value | Same path break and source rows |
| Pair columns of different lengths | The factory throws `ArgumentException` before drawing |
| Project records with a different coordinate missing in each of two rows | Keep only complete pairs at their original row numbers |
| Supply an F# measured limit in the wrong unit | The compiler rejects the call |
| Put text on a linear axis and infinity in the other column | Both languages report the same data errors and locations |
| Draw long category names and long legend entries, below the plot and on the right | Same tables, summaries and SVG bytes |
| Lay out a figure on a page too small for either axis | Both languages report `NotEnoughSpace` for each axis |
| Render from C# and F# using the same font bytes and dimensions | Identical layout, SVG bytes and diagnostics on the same runtime |
| Render with no style on a machine with no installed fonts | The default face draws every label, with identical SVG bytes on every platform |
| Put a label in a declined script on one axis | Typed layout diagnostic and no output, or on request a layout that lists each replaced label with its text and range |
| Set measured limits, margins and titles in any order | The finished axis has them all |
| Add a new layer or alter a theme | The earlier figure and any other view remain unchanged |

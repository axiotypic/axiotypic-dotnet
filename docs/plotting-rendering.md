# From numerical data to a chart

**Implementation design for the [plotting plan](plotting-plan.md).** The [public API](plotting-api.md)
builds a description with typed data. All Plot assemblies and their package dependencies are
managed .NET. The bold boundary in the diagram leads out to a Windows application that already
owns its UI. Neither data preparation nor rendering requires that application.

```mermaid
flowchart TD
    CS["C# factories"] --> Figure["Figure with owned columns"]
    FS["F# modules"] --> Figure
    Figure --> Prepare["Validate, group, compute statistics and resolve domains"]
    Prepare --> Data["Prepared panels and source keys"]
    Data --> Table["Summary and data tables"]
    Data -.-> Emitter["Test-only table emitter"]
    Data ==> Native["Application checks WinUI capabilities"]
    Native -->|supported| Chart["Samples, axes and series"]
    Native -->|unsupported| Reason["Reasons returned to host"]
    Data --> Layout["Portable scales, text and layout"]
    Typography["Typography measures labels"] --> Layout
    Layout --> Scene["Drawing.Picture"]
    Layout --> Queries["Plot transforms and the marks at a position"]
    Scene --> SVG["SVG"]
    Scene --> Bitmap["Bitmap in memory"]
    Bitmap --> PNG["PNG stream"]
    PNG -.->|selected layers in a later release| SVG
    Scene --> Surface["Future interactive surface"]
```

Native Chart needs values and series while a drawing surface needs coordinates and paint. Forcing both through a
low-level drawing interface would lose the native control's layout, accessibility and update behavior. Conversely,
asking every output to infer scales and calculate statistics would make the same figure disagree across hosts.

## What crosses each boundary

| Boundary | Data to agree first | What can change independently |
| --- | --- | --- |
| Input → layer | Typed column, logical length, validity, label, category metadata, unit if known, source and row keys | Storage layout, record projections and tensor traversal |
| Layer → prepared panel | Stable IDs, mark kind, named channels, group and path breaks, resolved domains, scale kind, styles, exact tables, source mapping, description and diagnostics | Statistical algorithms, host object model, text metrics |
| Panel → portable layout | Domain, requested ticks and formats, panel constraints, viewport, theme, locale, time zone and measured text | Tick density, margins, clipping, display resolution |
| Layout → drawing | A `Picture` of paths, rectangles, symbols and positioned text. Plot retains the domain transforms and finds the marks at a position. | SVG encoding, raster surface and device scale |
| Prepared panel → native adapter | Capability result or a validated plan for axes, data handles, series, styles and updates | SDK version, projection into WinRT collections and host lifetime |

Drawing owns the internal commands. Prepared panels are internal until an application needs them. They include
the exact columns, mark kinds, scales, domains, units, keys and presentation requirements that a host needs to assess
support. Keep UI types and serialization of arbitrary callbacks outside this contract.

For the ordinal example, the prepared layer must expose enough to reconstruct this table.

| Key | Position | Display text | Height | Source positions |
| --- | ---: | --- | ---: | --- |
| 40 | 0 | Started | 1 | 1 |
| 10 | 1 | Practicing | 0 | none |
| 70 | 2 | Complete | 2 | 0, 2 |

A simple element has a source key. An aggregate refers to a set of rows, represented by offsets into a shared index
vector when needed. A fitted line refers to a model and its input selection if known. A sampled curve has a parameter
value. Never manufacture an observation identity for a derived point. Default row numbers are local to one snapshot.
Require application keys to persist a selection across reordering.

### The prepared panel

The types are internal. [PreparedPanel.cs](../plot/src/Axiotypic.Plot/PreparedPanel.cs) defines the panel, its scales and
its layers.

The two running examples fill it like this.

| Member | Ordered counts | Fit over observations |
| --- | --- | --- |
| X scale | Band over keys 40, 10, 70 in declared order | Linear, explicit domain 0 to 10 |
| Y scale | Linear from 0 to 2, zero baseline | Linear from −7 to 22 from both layers |
| Layers | One of kind bars | Points, then a line titled Least squares |
| Channels | x holds the keys and their display text. y holds 1, 0, 2 | Points hold x 0, 1, 10 as `int` and y 10, −7, 22. The line holds x 0, 10 and y 1, 21 |
| Source | Row sets by offsets 0, 1, 1, 3 into indices 1, 0, 2 | Points map to rows 0, 1, 2. The line names the model and its input rows, with no row of its own |
| Table | Key, position, text, height | None for the points. Slope 2 and intercept 1 for the line |

### A second consumer for tests

One consumer cannot show that a contract is complete, since it can reach around it. The Plot tests have a second one, a
[table emitter](../plot/test/Axiotypic.Plot.Tests/TableEmitter.cs). It reads prepared panels only and writes every scale,
layer, channel, source map and table as plain text.

* Its output for each gallery figure is [checked in](../plot/test/Axiotypic.Plot.Tests/ExpectedText/).
* A test stops the portable layout from reading the figure once it has the prepared panels. Anything it needs from
  elsewhere is a missing member, and the emitter must then print it too.
* Treat WinUI Chart as a third reader. It covers categorical x only, so it cannot stand in for
  the emitter on continuous scales.

## Reuse the numerical libraries

| Existing building block | Use in plots | New work |
| --- | --- | --- |
| [Series and data frames](../numerics/src/Axiotypic.DataFrames/README.md#series-storage), `IReadOnlySeries<T>.AsReadOnlySpan()` | Typed column access without boxing decimal cells | Own a snapshot with copied metadata, source keys and a validity mask |
| [Category sets and lookups](../numerics/src/Axiotypic.DataFrames/README.md#stable-category-positions), `CategoryCounts` | Declared levels, comparers, rank and counts | Stable presentation order for nominal keys, shared palettes and row membership |
| [`DataPoint<T>`](../numerics/src/Axiotypic.DataFrames/DataPoint.T.cs) and [`HighLowDataPoint<T>`](../numerics/src/Axiotypic.DataFrames/HighLowDataPoint.cs) | Convenience inputs for homogeneous coordinates and intervals | Separate x and y types in the core. Check low ≤ high. |
| [Ranges](../core/src/Axiotypic.Core/README.md#ranges) | Numeric limits and optional bounds for comparable structs | Axis padding, time zones, tick generation and forward/inverse mapping |
| [Tensor spans](../numerics/src/Axiotypic.DataFrames/README.md#tensor-spans), [tensor reductions](../numerics/Tensor-reductions.md) | Vectors, matrix fields and per-dimension summaries | Define orientation, coordinate edges, colors and missing cells |
| [Quantiles](../numerics/src/Axiotypic.Statistics/README.md#quantiles), `Describe`, [distributions](../numerics/src/Axiotypic.Statistics/README.md#distributions), `Bootstrap.Mean` | Box summaries, density and probability curves, Q–Q values and bootstrap samples | Explicit-edge bins, ECDF steps, whisker policy, sampling grids and provenance |
| [Regression and least squares](../numerics/Least-squares.md) and [simple fits](../numerics/src/Axiotypic.Statistics/README.md#simple-linear-regression) | Predictions, residuals and coefficient intervals | Reference lines, diagnostic panels and labeled intervals |
| [Resampler](../numerics/src/Axiotypic.DataFrames/README.md#resampling), `DateTime64` | Explicit calendar aggregation | Date scales, zone-aware ticks and a choice of gaps for absent periods |
| [Clustering](../numerics/src/Axiotypic.Statistics/README.md#pairwise-distances-and-hierarchical-clustering) | `Dendrogram.Merges` and `Leaves` | Lay out branches and permute the matching heat-map dimension once |
| [Measured projections](../site/guides/measurements/select-observations.qmd) | Units, precision, masks, category keys, exclusions and source indices | Optional binding and unit-aware axis validation |

Plot owns mappings from numerical results to marks and guides. General-purpose histogram or empirical distribution
kernels belong in Statistics when they have independent callers and tests. Start with a small reviewed implementation
for explicit edges. Do not make future modeling, Bayesian or learning packages prerequisites. Their adapters can later
supply prediction grids, draws, weights and labeled intervals.

### Storage, conversion and ownership

1. **Snapshot synchronously.** A read-only series can share a writable array. Copy logical values, keys,
   category order and labels when creating a column. Reuse that owned column across layers. The one input
   that needs no copy is an `ImmutableArray<T>`, which the column can share. Never cache by the identity
   of a mutable source. Allow only stable key/comparer semantics. Materialize a sequence once. Keep
   [spans and memory](https://learn.microsoft.com/en-us/dotnet/standard/memory-and-spans/memory-t-usage-guidelines)
   inside their ownership contracts. Never retain a span, tensor view or returned pooled buffer.
2. **Distinguish storage from scale.** Read the category and measurement schema before interpreting a
   number. `DateTime64` implements integer arithmetic but represents Unix milliseconds. Map instants
   using UTC ticks and UTC labels. Keep a wall-clock `DateTime` distinct from an instant.
   Require a zone and an ambiguity policy when converting. A `DateOnly` can represent a calendar day
   even though it has no series tag. Support arrays independently of `Series<T>.IsSupported`.
3. **Constrain the operation.** Use [.NET generic math](https://learn.microsoft.com/en-us/dotnet/standard/generics/math)
   for numeric kernels. `INumber<T>` suits ordered real arithmetic, `IBinaryInteger<T>` suits integer offsets and
   `IFloatingPointIeee754<T>` suits operations requiring IEEE behavior. Use narrower operator or comparison constraints
   where sufficient. Keep text, dates and categories out of the numeric constraint. Require an explicit projection for
   complex values. Dispatch once per typed column, avoiding dynamic code and per-cell `object` conversions.
4. **Project late.** Retain exact extrema, bin edges, keys and labels. For integers widen before subtraction,
   including full signed ranges. For `Int128` or `UInt128` use checked wider arithmetic such as `BigInteger`
   for the exceptional path. Subtract a nearby origin in decimal or tick space before converting offsets.
   Handle decimal overflow explicitly. For extreme doubles scale first if the range would overflow. A
   checked conversion alone cannot detect rounded neighbors. Map to `double` for layout. Use single-precision
   [`Vector2`](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.vector2) for final device
   coordinates where the target needs it. Report loss of required distinctions during conversion. Retrieve
   exact values by key for tooltips.
5. **Respect tensor strides.** Accept a rank-one `ReadOnlyTensorSpan<T>` including padded views. For rank two define
   `z[row, column]` with y indexing rows and x indexing columns. Require explicit orientation and center or edge
   coordinates. Use `TensorPrimitives` on suitable contiguous finite spans and `Stats` or `TensorStatistics` where their
   contracts match. Confirm equivalence on strided views before optimizing. Pool scratch storage only within a call.

### Missing values and alignment

Pair columns by position only within an agreed source. Require equal lengths. Use the same row selection for every
channel of a layer. Check projected `SourceIndices` or application keys across sources. Preserve source order, including
equal x values, following [Plotly's connected lines](https://plotly.com/python/line-charts/). Separate data filters,
which change the statistical sample, from viewport clipping, which leaves it intact.

| Condition | Rule |
| --- | --- |
| NA, floating NaN, null, absent option or false validity bit | Treat the whole required pair as missing. Omit its point or bar. Split lines, areas and ribbons into contiguous runs as in [Matplotlib's masked data](https://matplotlib.org/stable/gallery/lines_bars_and_markers/masked_demo.html). |
| Missing inputs to a statistic | Reject with row information unless the caller requests omission. For omission, compact complete rows jointly and record exclusions before calling the kernel. Preserve `CategoryCounts`' documented missing policy for counts. |
| Infinity or value outside a scale's mathematical domain | Report `InvalidData` with the row. |
| No usable rows | Return an accessible empty state. Preserve an explicit category domain with zero counts. Do not fabricate continuous limits or a fitted model. |
| Unknown or repeated category text | Identify by key and original equality. Report `InvalidData` for a key outside the declared categories, and for display text that is blank or repeated. |

For nominal categories, freeze a caller-supplied order or use first appearance, appending unused declared levels in
snapshot order. Reindex counts to that order. Preserve ordinal rank exactly. `CategoryLookup<T>` rejects missing keys,
so a missing category that an unordered set declares is left out. A zero value with a false presence bit never
contributes to statistics. Omitting a row upstream loses the gap unless a source mapping or calendar grid is supplied.

### Statistical recipes

* **Bins.** Require at least two strictly increasing finite edges. Use [left-closed bins and include
  the final right edge](https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.hist.html).
  Return underflow and overflow counts separately. For edges 0, 1, 4 and inputs 0, 1, 1, 2, 4 the
  counts are 1 and 4. Density is count divided by the number included and the bin width. Return
  an empty result for zero included observations. Draw the true edges. Group comparisons must
  share edges. Add weights, automatic bin rules and cumulative modes only with explicit conventions.
* **ECDF.** Sort row indices in the observation type. Converting to double first could merge distinct
  integers or decimals. Combine ties, keep their source rows and divide the cumulative count by the
  number of included observations as an exact fraction. Draw right-continuous steps from zero to one.
  A jump before the displayed range still determines the height at its left limit in data order.
  A constant sample has one jump. An empty sample contributes no limits or steps.
* **Box plots.** Record `QuantileMethod.Linear`. For probability p, interpolate between the two values bracketing
  zero-based rank (n − 1)p, including ties. Keep exact fractions through interpolation and comparison to avoid
  rounding an observation onto a fence. For a
  [Tukey-style box](https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.boxplot.html),
  record the most extreme observations within 1.5 interquartile ranges of the box, including either fence.
  Draw a whisker and cap only if its observation extends past the corresponding quartile.
  Draw each outlier at its value and retain every source index, even when points coincide. A constant sample leaves
  one horizontal line. Transform positions after computing the statistics. Clip vertical strokes to the limits and
  draw horizontal edges, medians, caps and points only at their original positions.
* **Models.** Consume fits and diagnostics already computed by Statistics. Slope confidence limits describe a parameter.
  They cannot supply a confidence band for the fitted mean. Require explicit lower and upper series for uncertainty
  bands. Keep the kind (confidence for the mean, prediction or credible), level and pointwise or simultaneous coverage
  in both the table and the summary. A gap splits the geometry and leaves the interval description unchanged.
  Account for any draw weights before supplying posterior bounds.
* **Residuals.** Use the supplied fitted values on x and signed residuals on y in observation order.
  Retain the solver's residuals even when subtracting a rounded fitted value would give zero. Omit each
  incomplete pair from both domains. A residual panel puts the zero rule behind the points only when at
  least one pair remains. The table keeps the complete pairs before clipping.
* **Q–Q plots.** Sort the included observations in their original type. Give each tied observation a separate
  rank in source order. Record the exact probability `(i + 0.5) / n` for zero-based rank i among n observations.
  Use the distribution's quantile through the median. Above it, pass `(n - i - 0.5) / n` directly to
  `UpperQuantile` to avoid losing precision by subtracting a rounded probability from one.
* **Functions.** For n samples on [a, b], round each interior position `a + i * (b - a) / (n - 1)` once
  to double. Keep both endpoints. Check that the grid increases strictly before evaluating the function.
  Store only the samples. Use the distribution's upper-tail method for small tail probabilities. A nonfinite
  result breaks the path. A fixed grid cannot detect a discontinuity between positions. Bound any future
  adaptive sampling by screen error, recursion depth and evaluation count.
* **Contours.** On each side of a grid cell, interpolate linearly between the two values to find where they reach the
  level. Count a value equal to the level as above it. If two opposite corners are above the level and the other two are
  below, compare the exact mean of the four corners with the level to choose how the lines join. Draw nothing in a cell
  with a missing corner. Keep higher values on the left of each line, so that the order of its points is always the
  same. A ridge at the level has lower values on both sides, and both cells give the same piece. Draw it once, because a
  second stroke would fill the gaps of a dashed line. Tell crossings apart by their place on the grid, since two of them
  can round to the same doubles. If the sum in the interpolation nearly cancels, calculate it exactly and round the
  result once. Keep exact positions when fewer than 2²⁴ doubles fit across a cell. Work in data units. The axis limits
  come from the whole grid, and the axes only move the finished lines. To check for lost precision, project the grid
  positions, and compare neighboring levels that cross the same side of a cell. Other points of a line can differ by a
  rounding error alone.
* **Contour labels.** Cut each line at the limits first, and label each part that is left. Join the two ends of a closed
  line before that, because its first point means nothing to a reader. Center a level box on the line. Try the middle of
  an open line or the highest point of a closed one, then every four units on both sides. On a line of more than 80,000
  units, take 10,000 wider steps on each side instead, so that a search ends on any page. Take the first place where the
  box is inside the plot area, and where the box and a small margin meet no other contour, no other label and no second
  part of the same line. Hide at most a third of the line, and leave at least half the length of the gap on each side of
  an open one. Place the text of the caller first. Cut the line where it enters and leaves the margin, rather than paint
  over it, so that the page shows through. Sort the segments into the cells of a coarse grid, so that a search reads
  only those near the box.
* **Time.** `Resampler` omits empty periods and an integer mean truncates. Choose a fractional result
  before aggregating where needed. Calendar aggregation changes the data. Rendering fewer vertices
  at a narrow width must leave every statistic, domain and table unchanged.

## Portable rendering

**Scales.** Resolve shared domains from full, valid, transformed layers, including interval bounds and a zero baseline
for ordinary bars. Compute statistics in source units before applying a display scale. Explicit limits override padding.
Add a margin of 5% of the range at each end of automatic limits on a continuous axis, or the share that the caller sets.
Measure it along the drawn scale. Decide for each side whether a baseline is the outermost value, and add no margin
there. The baseline of bars, counts, histograms and areas counts for this. The zero and one of an empirical
distribution do not, because its line runs along them. Never extend a square-root axis below zero.
Reject an empty `Range<T>`. Expand a constant auto-domain by a documented type-appropriate step with an extrema check.
Keep axis reversal separate. A category axis returns a zero-based position in the declared order on inverse lookup.
Continuous inversion gives a coordinate estimate. Nearest-point queries then resolve the actual observation.

**Grouped bars.** Reserve four fifths of each category for bars. A single series uses that whole width. For multiple
series, divide it equally among bar and count layers in paint order. Center each bar in its place and use nine tenths
of the place for its width. Leave gaps for missing pairs. Reversing the category axis also reverses the order within
each group. Other marks keep their original positions.

**Stacked bars.** Keep a positive and a negative total for each category in each panel. Add each
height or count to the appropriate total in exact source units. A zero height leaves the positive
total unchanged. Include cumulative extremes in automatic and shared limits. Transform and clip
both ends of each segment after addition. A stack uses the width of a single bar.

**Ranges.** Compare bounds in the source type before reversing axes. Omit incomplete rows from both domains.
Clip each segment to the endpoint axis. Skip positions outside the other axis. Keep the true ends visible even
when a dash ends early. Draw solid eight-unit caps at visible endpoints of error bars, never at a cut. Equal bounds
give one cap or, for a plain range, a round dot.

**Filled areas.** Require strictly increasing numeric or UTC positions across all complete pairs. Split at each
incomplete pair. For each run of two or more observations, trace the curve forward and the horizontal baseline
backward. Keep that order through crossings so the fill tapers to zero where the curve meets the baseline.
Clip each closed path as for a band. Include the baseline in automatic limits only for nonempty data. Add no margin
beyond a baseline that is the outermost value.

**Bands.** Split at every missing position or bound. Trace the lower boundary in source order and the upper one in
reverse to close each run. Clip each polygon against all four limits before rounding any position. On a linear axis this
uses exact data coordinates, and on a nonlinear axis exact shares of the axis. Reversing an axis changes only the
projection. Fill all contours in one operation so adjacent intervals share a seamless translucent fill. SVG and raster
output replay the same path with the layer's opacity.

**Text.** Select rows with a position and a nonblank label before choosing limits. Project the position with the scale
of the marks, then apply the distance in page units, so that reversing an axis keeps the label on its side. Skip a
position outside the limits. Measure the labels of a panel together and give them one line height, but keep it apart
from that of the ticks. A tall letter then moves no axis. Reserve no space for labels, so that a larger page can refuse
one that a smaller page draws. Report `NotEnoughSpace` for each one that crosses the edge of the page or of its cell,
and go on past a label with unsupported text. A requested connector starts at the nearest point on the measured box and
ends at the projected data position. Draw it before the text in the label's color and opacity. Keep arrowheads a fixed
size in page units. If the box covers the position or leaves too little room for the head, keep the label and report
`OmittedConnector` with its source row. Leave out a layer whose color is fully transparent. Paint in layer order, in the
color of the axes by default. Then compare the box of each label with those of earlier labels and of the ticks.
Visit labels by layer and row, and for each one the earlier labels in that order, then the ticks of x and of y. Warn about
the first ten overlaps of a panel, and once more if there are others. Boxes that only touch do not overlap.

**Step lines.** Require strictly increasing numeric or UTC positions, even across gaps. For a change at the
start of an interval, draw the vertical segment first. For a change at the end, draw the horizontal segment
first. Use data order on reversed axes. Clip the two segments independently. After leaving the panel, start a
new path at the next visible point. Break at missing pairs and draw each isolated observation as a dot.

**Guides.** Separate tick location, label formatting and drawing. Start with decimal steps of 1, 2, 2.5, 5 or 10 times
a power of ten. Compute ticks from integer indices to avoid accumulated drift. Write each label exactly, so that two
ticks never share one. Make culture, number format and theme explicit inputs. Use invariant
formatting for SVG geometry independently of display labels. A setting of the layer
overrides the theme. Build legends from the resolved scale so repeated layers share entries.

**Tick formats.** Round a number once, from its decimal text and with halves away from zero. Write no sign on a number
that rounds to zero. Apply the culture before measuring. Leave out each automatic step with a tick that the
[format](plotting-api.md#tick-formats) would round, because rounded labels on even steps look uneven. Try the steps that
are left from fine to coarse. If no step in powers or roots is left, try higher powers and then steps in data units.
Report `InvalidData` if none is left, or if two visible chosen ticks read alike. If some are left but none fits, report
`NotEnoughSpace`.

On a UTC axis leave out each automatic step with a tick that the format would cut short. For a time without a date, also
leave out steps whose first and last ticks are a day or more apart. Their labels can differ and still look as if they
belong to one day. Cut the labels of chosen ticks short, and never round an instant up to the next day, month or year.
If the names in a culture make more labels alike than the format does, write the whole axis with the invariant culture.

**Grid lines.** Draw a [grid](plotting-api.md#grid-lines) at the final tick positions, after layout has settled them. A
grid therefore moves no tick, label or margin. Paint it after the background and before the axes and layers. Record the
lines of both axes as one path, so that they stay equally faint where they cross. Clip them to the plot area. Use the
axis color at about a sixth of its opacity in both themes.

**Minor ticks.** Project [minor ticks](plotting-api.md#minor-ticks) with the function that places major ticks and marks.
Keep them out of the choice of major ticks and the measurement of margins. After layout, leave out each one less than
0.01 page units from a major tick or from the minor tick before it. This tolerance covers the rounding of calculated
values, of `float` values and of the three decimals in an SVG file. It is a hundredth of the width of a line. Draw the
rest 3 units long, where a major tick has 5. That fits in the gap between an axis and its title when the major ticks are
hidden. Minor grid lines join the path of the major ones and look the same.

**Count axes.** Place automatic ticks at whole numbers when every layer counts categories or shows a histogram
on the count scale. Skip each step that has a fraction, which leaves 1, 2, 5, 10, 20, 25 and so on. Apply the
rule to automatic, explicit and shared limits. Shared panels must all show counts. A rule at a height is a layer on the
axis, so it brings back decimal steps. Limits that are less than 2 apart can contain one whole number or none. Draw
those ticks and no others. On a square-root axis use whole roots, then whole numbers if fewer than two roots remain.
Keep decimal steps for densities, shares and ordinary integer columns. Honor explicit tick positions on all these axes.

**Histogram bins.** Fill all bins in one operation, from edge to edge. Then draw a line one unit wide in the background
color at each edge between two bins, from the baseline to the top of the taller one. Leave it out when either bin is
less than five units wide on the page, where the lines would cover more than a fifth of that bin. Also leave it out
where a limit hides one of the two bins, so that the fill reaches both outer edges. The line has the opacity of its
layer.

**UTC scales.** Keep UTC ticks as integers through domain selection and clipping. A margin can put a limit between two
ticks, so keep that limit as an exact fraction, and clip it to the supported dates. Scale by elapsed time,
so successive calendar months can have different widths. For automatic ticks try Gregorian year and month
boundaries for long spans and aligned weeks, days or clock units down to 100 ns for shorter spans. Measure the labels
and try coarser intervals when space is tight. Include the date on clock labels that cross midnight. Use the requested
Gregorian culture or the invariant culture if the requested calendar differs. The host time zone plays no part.

Keep [chosen UTC instants](plotting-api.md#utc-axes) at their exact positions. If all visible ticks fall at
midnight, show dates. For two or more dates, show just the year if all are January 1, or the month and year
if all are the first of a month. If any tick falls later in the day, show clock times with enough fractional
digits to represent every visible instant. Include the date when the axis spans more than one UTC day.

Project equal instants to the same point and report `PrecisionLoss` when distinct visible ticks coincide
after projection. Invert the page fraction exactly and round to the nearest UTC tick with ties to even.
Keep the original offsets in the [forecast table](../plot/test/Axiotypic.Plot.Tests/ExpectedText/utc.txt).

**Nonlinear scales.** Clip the straight segments that join the projected vertices, so that a limit never moves the part
of a line that stays visible. Project ticks and marks with the same function. On a base-10 log axis use powers of ten,
skipping decades when space is tight. On a square-root axis square decimal steps in root space exactly. When fewer than
two ticks remain, choose steps in the original units and measure the gaps after projection. Keep the scale name and
limits in the original units in the summary.

Round a logarithmic or square-root limit with a margin to a decimal, because a rounded power or square can differ in
its last digit between platforms. Keep at least six significant digits of the limit and of its distance from the data,
so that a narrow axis keeps its margin too. Store the nearest double if it keeps those digits.

Compare exact limits before projection. Compute logarithms of ratios and rationalize differences of roots so
two nearby integers can remain distinct even when they round to the same double. Evaluate the transcendental
functions at double precision. Map the two endpoints exactly in both directions. Round the inverse to the nearest
representable value of the requested type with ties to even. Report `PrecisionLoss` when page positions coincide
under the same conditions as for a linear axis.

**Layer styles.** Give the six default markers the same visible area, with or without a title. Draw the outline in the
background color outside the marker, so that it covers none of it. Leave room in a legend row for the tallest marker and
its outline. Treat a rule without a title as part of the frame. Draw it solid in the axis color, give it no series number
and let each explicit setting replace only its own default. A rule with a title is a series like any other.

A marker, dashes or a pattern lets a reader match a mark to its name in the legend without color. Give one by default
only to a titled layer. Any other layer has no name to match, and a style that comes from the order of the layers would
look as if it meant something. Draw it with solid lines, discs and plain fills. Still give it the next color, so that
several untitled layers differ and the series after them keep their colors. It uses up none of the six styles. Colors
and styles can then fall out of step, so choose the styles such that no two series among the first 36 layers have both
the same color and the same style.

Keep a series' dashes, point shape and fill pattern when the caller supplies a color. Let an explicit marker, dashes or
pattern replace the one that the place of the series gives. Compare these choices only between layers that can use them,
so that a line and its points share a sample. Compare what is drawn when looking for series that differ only in color,
and leave out widths and sizes. Give each distinct set of layer settings in a titled series its own legend sample.
Resolve the sample and marks with the same pen and fill. Multiply straight alpha by the opacity once, rounding ties up
to a byte. Apply that alpha to each stroke and fill, including point outlines and patterns. Record the marks in layer
order so SVG and raster output composite the same drawing commands. See the [units and
defaults](../plot/src/Axiotypic.Plot/README.md#style-a-layer). Make a sample wide enough to show the line beside a large
marker, with at least one period of its dashes. Leave a clear strip in a fill for a line of the same color, and keep the
plot area far enough from each edge of the page or cell to draw a point on a limit whole.

A library that builds a figure for its callers sets the marker, dashes or pattern of each titled layer itself. Otherwise
the style of a layer would change when the data have no rows for another one, or when a caller puts the panel in a grid
with a shared legend.

**Page color.** Paint the page once. An opaque page can go under each cell of a grid again, but a second coat of a
translucent color would show. Paint nothing for a transparent page, so that every writer leaves it clear. An outline in
the background color must hide what is behind the marker. On a page that is not opaque, mix its color with the background
of the theme, and give the outline the opacity of its layer alone. Choose the ink from the theme and not from the page
color, because a transparent page says nothing about the color behind it.

**Layout.** Use logical units. Reserve a plot rectangle, generate ticks, measure actual strings, then reserve margins for
titles, labels and guides. Try sparser automatic ticks until the labels fit. For explicit
[numeric](plotting-api.md#numeric-ticks) or [UTC](plotting-api.md#utc-axes) ticks, project the positions within
the final limits using the scale of the marks. Keep them through every layout attempt, including the pass that
aligns shared axes. Localize generated labels and keep literal text as supplied. When space runs out,
report a layout diagnostic. Keep transforms for data, panel-relative and device coordinates so a rule, an inset label and
a pixel offset can coexist. Clip paths to the panel.

**Long titles.** Typography sets one line at a time, so break the title and measure each line. Break only at U+0020, and
only when one line does not fit. Try two lines, then three. For each count, choose the breaks that make the longest line
shortest. That choice does not depend on the room, so a larger page never needs more lines. Typography can refuse a part
of a title that it accepts as a whole, for example when a font feature has no forms for digits alone. Leave out breaks
that give such a line. Settle the figure title, then the vertical title, then the horizontal title, because the lines of
each take room from the next. If three lines do not fit, report the need of the longest line and quote the title. Never
shrink or cut it. Shared axes reserve the deepest and widest titles of their group.

**Long category names.** On a horizontal axis, try the names on one line, then on up to two lines, then on up to three,
then turned by 90 degrees. Use the first choice that fits, for all the names of the axis. On several lines, each name
must fit its own share of the axis, less half a line. It uses the fewest lines that do. Do not break names that differ
only in their spaces, because they would then look the same. A turned name ends at its tick and reads upward, like a
vertical title. Each choice needs another margin, so choose the vertical ticks again for it. A choice fits only if both
axes do. Turned one-letter names are lower than a line of text, so they can fit a page that is too low for one line. If
none fits, report the width that the turned names need, or quote the longest name with the height that it needs. If the
page is too low even for names on one line, report the vertical axis.

**Legends.** Arrange the entries in rows, from left to right. Each column is as wide as its widest entry, and an entry
takes the fewest lines that fit its column. Below the plot, use as many columns as fit the width. On the right, use as
few as fit the height. First try one line for each entry, then one line without the spaces around the title, then up to
two lines, then up to three. Stop when the legend fits and takes at most half of the page from the plot. If none does,
or if the rest of the figure then does not fit, use the choice that takes least from the plot. The size of a choice does
not depend on the page, so a larger page allows every choice that a smaller one does. The exception is a single column
below the plot. It uses the width of the page, so that an entry breaks only if it must, and a wider page can only make
it lower. Treat a shared legend in the same way, with the grid in the place of the plot.

**Independent panels.** Reserve the measured figure title once. Divide the rest of the page into equal cells with eight
logical units between neighbors. Count cells from one, left to right and then top to bottom. A blank reserves its space
and number. Measure ticks, axis titles and legends within each occupied cell. A wider label can narrow its own plot area
without moving the other panels' axes. Clip each panel to its cell. Use page coordinates for cell bounds, plot areas,
labels and scale transforms. Keep the same panel order in the summary, diagnostics and drawing. A grid of one cell uses
the single-panel layout, including its title placement.

**Shared axes and legend.** Group occupied cells by row, column or grid for each axis separately. Check scale kinds,
category keys and labels in order, direction, margin settings and fixed limits during preparation. Combine exact
observations before padding a single value or adding the margin once. Reserve the bottom strip needed by the tallest
legend and horizontal title together in each vertical group. Then reserve room for the widest vertical labels in each
horizontal group, and for the widest legend on their right. Panels that share a horizontal axis break or turn their
category names together. Equal axis lengths and common limits give matching ticks. A shared legend takes space once,
below the grid or to its right. Assign styles in panel and layer order and combine the marks of each series into one
sample with the same noncolor cues. A hidden legend takes no space and its titles need no glyphs. Keep the styles, the
check that a series has one style and the warning about series that look alike, because the caller's own legend depends
on them.

**Color bar.** Keep the number, its validity and its source row together with the position. Find the limits from the
rows that have a position, before any axis limit hides one. Use the same function from number to color for the points
and for the bar. Draw a missing number as an outline without a fill, so that it cannot be taken for a number. Paint
points in row order, whatever their colors.

Take a strip for the bar from the right of the panel, or of the whole grid if it is shared. Lay out the axes in the rest
of the width. Measure the labels of every set of ticks that the bar could have and reserve the widest. The width of the
strip then does not depend on the height of the plot area, which depends on the width. Put the bar beside the plot area.
If that is too low for its labels, use the full height of the strip. End the title above the key for missing values.
Panels that share a horizontal axis reserve the widest strip among them. A title of the figure and a legend below keep
the full width. A legend on the right has its own strip, outside that of the bar. When [equal
units](plotting-api.md#equal-units) shorten the horizontal axis, move the bar next to the plot area. Leave it in its
strip if it would touch a tick label or the title of that axis, because either can be wider than the plot area. Take no
strip when there is neither a bar nor a key.

Draw each color from its start to the top of the bar and cover it with the next. Colors that only touch would let the
page show between them in some viewers.

**Heat map.** Give each row and each column of cells an equal part of the axis. Paint from left to right and from top to
bottom, and let each opaque cell reach one unit under the next, for the same reason as in the color bar. Do not do so
for a translucent layer, because the overlap would show. Neighbors of one color share a path. Draw a missing cell in the
color of the page with diagonal lines, and use the same lines for its key. Choose black or white for the number in a
cell by its contrast with the color that the reader sees, after the opacity and with the heat maps behind the cell. If
another mark, another number or the lines of a missing cell show through, fill the box of the number with that color
first. Measure the numbers before drawing, leave out those wider or higher than their cell and report them once for the
layer.

**Equal units.** Choose the margins as usual, then shorten one axis so that [one unit](plotting-api.md#equal-units) has
the same length on both. Put the shorter axis in the middle of its space, and move its title with it. Choose the ticks
again for the new length. Their labels can change the room for the other axis, so repeat until the lengths settle, and
never raise a limit in a later pass. If the labels do not fit, start again with the ticks that allow the longest unit
before reporting `NotEnoughSpace`. Choose those separately for each axis, or for each group of panels that shares it.
Panels that share an axis need one length for it. Tie together all axes that shared scales or equal units connect, and
let the axis with the least room set the length of a unit. Every other axis then only gets shorter, so the two requests
never conflict. Check the kinds of the axes after sharing, because a panel can take an axis from another one.

**Export.** Render the picture through [Drawing's writers](drawing.md#output-choices). Include the chart title and
description. Keep exact tables and source keys available to the caller independently of any exported graphic.

**Interaction.** Keep selection, pan and zoom per [view](plotting-api.md#views). A point is found by its distance on the
page and a bin by its bar, and both lead to rows of the source. For sorted lines search by x and refine in screen space.
For dense scatter evaluate a spatial index. A linked view consumes keys or a typed interval with a source revision. A
resize invalidates layout. A selection can repaint only an overlay. A changed filter invalidates dependent statistics
and domains. Provide a readable summary, exact table, non-color series cues and keyboard access wherever there is a
pointer action.

### A surface in a box

A [surface](plotting-api.md#surfaces) is a height over each position of a rectangular grid. It uses a parallel
projection, so equal steps along a linear axis stay equal on the page and parallel edges stay parallel.

**Projection.** Place x and y on the floor as u and v, and the value as w, each from −½ to ½ along its axis. Let t be
the turn, e the elevation, h = ½ the height of the box as a share of its width, and s the width in page units.

```text
right = u cos t + v sin t
away  = v cos t − u sin t
page x = s × right
page y = −s × (h w cos e + away sin e)
```

Use exact sines and cosines at quarter turns. Choose the largest s at which the box, labels and titles fit.

**Paint order.** Paint the floor and the two far walls with a grid line at each tick, then the floor lines, then the
cells. Go through the columns and the rows of the grid from far to near. The signs of cos t and sin t give the
directions along u and v. On a reversed axis the positions run the other way along u or v, so take them in the opposite
order. Seen from above, a line of sight is straight, so it never turns back in x or in y. Each cell that it meets is at
or beyond the last one in both directions. The nearer cell is therefore always painted later, and no depth sort is
needed.

**One cell.** Four corners seldom lie in one plane. Split the cell into four triangles that meet at the mean position of
its corners in the box. On linear axes, its height is the mean that
[#1816](https://github.com/axiotypic/axiotypic-dotnet/issues/1816) uses to join lines. If the four projected corners
form a convex shape, the triangles fill it exactly, so paint the plain outline. Otherwise the cell folds over itself on
the page. Paint its triangles as one path, each wound the same way, so that overlaps do not cancel. The plain outline of
a folded cell would leave part of it unpainted.

**Gaps.** Fills that only touch let the background through at their shared edge. After each fill, draw a line one unit
wide in the same color along the edges of the cell, then the grid line, 0.5 units wide. Draw only the far edges, and a
near edge when no cell lies in front of it. The next cell draws the others after its own fill. This halves the strokes.
A folded cell can hide part of its own far edge. Leave out the grid line where another triangle of the cell lies in
front of the edge. With all four edges, a grid of 201 × 201 positions exceeds the limit of two million edges in
Drawing.Raster. With the far edges alone, a trial drew 241 × 241 positions and failed at 251 × 251. The PNG writer then
throws `InvalidOperationException`. The trial wrote both grids as SVG.

**Holes and cuts.** Leave out a cell with a missing corner. At fixed limits, cut the triangles, the grid lines and the
strokes that close the gaps before projecting them. Paint a cut cell from its triangles, even if its four corners form a
convex shape. Draw no line along the cut. The surface then stays inside the box. A stroke along its edge still reaches
out by half of its width, which is at most 0.5 units.

**Ticks, labels and titles.** Draw the x and y axes along the two near edges of the floor. At a quarter turn, two side
edges are equally near. Use the right one, because the z axis takes the left side. Draw the z axis on the left side of
the box or on the right, whichever meets the flatter floor edge, and on the left for a tie. A z axis that always
stays on the left runs into the floor labels at some turns. Point each tick straight out from its edge. Put a label
beyond its tick, on the outer side of the line through the edge. The whole box is on the inner side, so no label can
touch it. Write the x and y titles upright beyond the labels, and turn the z title by 90°.

Start with the most ticks and keep at least four units between labels. If two touch, move the floor labels out by up to
a line, then try fewer automatic ticks on one of their two axes. The labels of all three axes limit the size of the box,
so fewer ticks on the third axis can also make room. If the first two run out of choices, try every combination, from
many ticks to few. Keep every tick from `Axis.WithTicks`. Report `NotEnoughSpace` with the channel if an axis still has
no room, or if its labels alone are too wide for the page. This always happens to an axis seen end on, such as y at a
turn and an elevation of 0, and to z just below 90°. It can happen at other steep views too. The example has room at
every whole turn at 30°, 60° and 75°, on pages of 640 × 480 and 480 × 640. At 85° it has room at none of them.

**Checks.** Compare the painted cell at sampled page positions with a direct search along the line of sight. Use a ridge
that hides lower ground, and a rough surface with many folded cells. Check the labels at every whole turn, at an
elevation of 30° and at 640 × 480 and 480 × 640.

Also check the lines, because a test that compares only cells misses a line drawn over its own cell. Take one cell with
limits from 0 to 1 on each axis. Its heights are 1 and 0 at the first y, then 0 and 1 at the second. At a turn of 0 and
an elevation of arctan ¼, the cell hides its far edge at x = 0.3, so the page shows the fill there.

## Managed drawing

Plot is the first client of [Drawing and Typography](drawing-typography-plan.md). Keep the chart-specific work here. For
a given viewport, prepare the data and scale domains, then run the following layout steps.

1. Format candidate labels using the specified culture and units. Call
   [Typography](typography.md#coordinates-and-metrics) with the caller's style and font set. Use
   advances to align labels and transformed ink bounds to detect collisions. Reuse the actual measured
   lines for drawing. Propagate diagnostics with the axis or legend context. With no style, use the
   [default face](typography.md#a-default-face). When Typography declines part of a label, stop with the
   [typed diagnostic](plotting-api.md#errors-rendering-and-updates) unless the caller asked for a visible replacement.
2. Resolve the panel rectangle and domain transforms. Record clipped, ordered batches of marks
   into a [picture](drawing.md#a-small-recording-api). Keep data in the prepared figure. The
   picture needs only logical coordinates and paint. Add text using the Drawing.Text bridge.
3. Return `PlotLayout` containing the frozen `Picture` and the corresponding plot transforms. Add the
   hit index with its first user. A scale change from 1× to 2× during export reuses the picture. A change in logical
   width can move ticks and needs a fresh layout. A filter change can also change statistics.

Test the report label and the same glyphs on a rotated axis. A discrepancy in glyph positions
belongs to Typography or the bridge. A poor choice of tick density belongs to Plot.

## Bitmap and vector export

SVG and bitmaps read the same picture. SVG stores drawing instructions. A single line can have thousands of
vertices in one path. A scatter plot can have thousands of separately styled markers. Both the amount of geometry and
the way it is encoded affect file size and viewer cost. A bitmap stores the resulting pixels. At a fixed resolution,
drawing more points can take longer and change how well the image compresses, but the pixel buffer stays the same size.

| Need | Suggested output | Trade-off |
| --- | --- | --- |
| Publication figure, editable text or close zoom | Fully vector SVG | Complex paths and many markers can take time to load, draw and edit. |
| Compact transmission of a vector drawing | Gzip-compressed SVG where the consumer accepts it | Compression saves bytes. The viewer still processes all geometry. |
| Fixed-size report, thumbnail, dense scatter plot or heat map | Lossless [PNG](https://www.w3.org/TR/png-3/) | Zooming beyond the chosen pixel dimensions reveals pixels. |
| Application preview or custom drawing surface | In-memory bitmap | Avoids a PNG encode/decode round trip. The caller owns the buffer lifetime. |
| Dense observations with crisp labels and fits | SVG with selected layers embedded as transparent PNG | Only the bitmap layers have a resolution limit. Check support in the destination editor. |

### A file size comparison

The [reference program](plotting-bitmap-reference.cs) draws opaque navy squares on a white 1200 × 800 field, without
axes or text. It uses `Philox(42)` from Numerics. For each point draw a 3 × 3 square at integer coordinates. Each row
extends the previous drawing. Run from the root with `dotnet run --file docs/plotting-bitmap-reference.cs`. To inspect
the four PNGs, append `--` and the path to an existing empty directory.

| Points | SVG bytes | SVG gzip bytes | PNG bytes, filter None | PNG bytes, filter Up |
| ---: | ---: | ---: | ---: | ---: |
| 100 | 1,738 | 601 | 6,800 | 6,519 |
| 1,000 | 16,071 | 4,476 | 13,321 | 11,433 |
| 10,000 | 159,499 | 41,600 | 55,895 | 51,599 |
| 100,000 | 1,593,507 | 407,910 | 162,174 | 179,853 |

The SVG uses a single path. The PNG holds RGBA8 rows with one filter for the whole image. Both compressed
columns use the framework's `GZipStream` and `ZLibStream` at `CompressionLevel.Optimal`, measured with .NET
11.0.1 on Windows x64. The same runtime on Linux x64 gave identical sizes in every cell. Another runtime version
can give slightly different bytes for the same pixels. The Up files for 100 and 100,000 points passed their
chunk checksums and decoded to the full 1200 × 800 image in an independent zlib implementation.

* Raw SVG was smaller only at 100 points. From 1,000 points the PNG was smaller.
* Gzip-compressed SVG stayed smaller than PNG up to 10,000 points and was 2.5 times larger at 100,000.
* The Up filter saved 4 to 14 percent until the field filled, then cost 11 percent. Choose the
  filter by trial on each image rather than by rule.

Antialiasing, varying styles and resolution all move these crossovers. Avoid a hard point-count cutoff.

### Raster implementation

Use [Drawing.Raster](drawing.md#bitmaps) for owned bitmaps, drawing into caller-owned pixels and
[PNG encoding](drawing.md#png-encoding). A host can use the bitmap as a static preview
when native Chart declines a panel. Keep the exact data and chart summary available separately.

### Replacing a preview

Give each request its own cancellation source and pixel buffer. On the display thread, make the new request
current before canceling the old one. Reuse a prepared figure for a resize. When the data changes, prepare the new
figure with the token. On the [measured scatter plot](../plot/benchmarks/Cancellation.md) preparation took about 1 ms and
layout much longer. A statistic of a large sample can take longer to prepare than to lay out.

On a worker, pass the same token through preparation, layout and raster rendering. For example, with one pixel per
logical unit and a buffer of `stride * height` bytes, the three calls in C# are

```csharp
var prepared = figure.Prepare(token);
var layout = prepared.Layout(size, style, CultureInfo.InvariantCulture, token);
Rasterizer.RenderInto(layout.Picture, pixels, stride, cancellationToken: token);
```

The same calls in F# are

```fsharp
let prepared = figure |> Figure.prepareWith token
let layout = prepared.Layout(size, style, CultureInfo.InvariantCulture, token)
Rasterizer.RenderInto(layout.Picture, pixels.AsSpan(), stride, cancellationToken = token)
```

`TryLayout` takes the token after the culture and before the two outputs. For the default page, call
`figure.Layout(token)`. The figure's `ToBitmap` and `WritePng` methods pass their tokens through preparation and layout.
Each of these calls throws `OperationCanceledException` on cancellation, even if the figure also has a problem. To get every
problem, prepare the figure first with `CancellationToken.None`.

Preparation checks the token for each row that it scans, for each tick that you set and in each comparison of a sort.
It does not check it inside the density estimate of one category of a violin plot, because `KernelDensity.Estimate`
takes no token. Nor does it check it during one call to a quantile function, or one pass that copies, builds or
compares a column. Layout checks between labels, between runs and clusters within a label, and during mark placement,
so even an axis with many categories can stop before drawing. It does not check while the font's rules shape a run.

A canceled or failed render can leave some rows written.
Discard that output. Wait for the worker to finish before disposing the source or reusing the buffer.

On the display thread, check that the successful request is still current immediately before displaying it.
Keep the check and the display together, with no intervening wait. A worker can finish just before cancellation
and deliver its result after a newer one. If the display borrows the pixels, keep them until it releases them.

### Mixed SVG output

[Plot.Raster](../plot/src/Axiotypic.Plot.Raster/README.md#draw-dense-layers-as-images-in-an-svg-file) adds a `WriteSvg`
that draws chosen layers as images. It follows
[Matplotlib's per-layer rasterization](https://matplotlib.org/stable/gallery/misc/rasterization_demo.html), except that
the choice belongs to the export. The same figure can still give a fully vector file.

```csharp
layout.WriteSvg(svg, ["observations"], scale: 300.0 / 96);
```

```fsharp
layout.WriteSvg(svg, [ "observations" ], scale = 300. / 96.)
```

* **Parts.** Layout draws each layer as a [named part](drawing.md#a-small-recording-api) of the picture, such as
  `panel-1/observations`. `MixedSvgWriter` in Drawing.Raster turns the chosen parts into images. Plot only translates
  keys into the names of parts.
* **Order and clips.** Each image takes the place of its layer and keeps the clip of the plot area. Chosen layers with
  nothing drawn between them share an image. A line between two chosen layers stays between two images.
* **Area.** An image covers the marks that show, rather than the whole plot area. A point at the edge can stick out over
  the axis, so an image that stopped at the plot area would cut it.
* **Keys.** A key chooses the layer in every panel. In a grid that repeats a layer, this is the usual wish. A pair such
  as `("panel-2", "observations")` chooses the layer in one panel. The two keys stay apart because a layer can have any
  text as its key, also one that looks like a panel and a layer. An unknown key is an error, because a fully vector file
  in its place could go unnoticed.
* **No provider.** Without Plot.Raster, a call with layers does not compile. Plot itself has no such request, so it has
  nothing to refuse while the program runs.

An image can make the file larger. The [measurements](../plot/benchmarks/Bitmap-layers.md) give file sizes, writing times
and opening times from 100 to 100,000 points. Plot does not choose layers by itself. PDF output has
[its own assessment](drawing.md#pdf).

## WinUI integration

All WinUI code below belongs in the consuming application. It reads the same prepared panel as
any other host. Keep resource dictionaries, SDK references, WinRT collections and UI thread
dispatch in that application. The Plot packages have no WinUI types or runtime checks.

Use the public [Chart guide](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/chart)
updated 16 December 2026 and [WinUI release notes](https://github.com/microsoft/microsoft-ui-xaml/releases)
as a baseline. The guide identifies `2.5.4-experimental` as the introduction and recommends
`2.6.6-experimental` with its matching runtime for a trial. Pin a tested public SDK centrally for the
sample and repeat the checks on upgrades. Microsoft marks Chart experimental and advises against
production use. Make no production commitment until a supported SDK and deployment path are verified.

### Capability check before binding

| Prepared request | Proposed native mapping | Acceptance condition |
| --- | --- | --- |
| Category bars or a line over named categories | `CategoryAxis`, `LinearAxis`, `BarSeries` or `LineSeries` | Unique presented categories, exact order, empty levels, orientation, baseline and bounds survive. |
| Date-time trend | `DateTimeAxis` with `DateTimeOffset` samples, numeric y | Check irregular spacing, zone, label format and interval. Decline if time semantics change. |
| Filled area | `AreaSeries` | Continuous valid data and matching baseline. The documented missing-y behavior can fill to zero. Reject a requested gap. |
| Multiple series | Shared axes and references to the same `Samples` where applicable | Same dimension and physical layout, matching domains and compatible styles. |
| Continuous numeric x, scatter, unequal-width histogram, ribbon, log axis, heat map or arbitrary annotations | Return an unsupported feature and layer ID | A numeric x category cannot preserve metric distance. Markers on a line do not establish scatter support. |
| Explicit ticks, exact text placement, per-point styles or interaction | Check the individual property or event against the pinned runtime | Reject any required behavior that cannot be represented. Never discard a layer or silently change values. |

Validate the whole panel before mutation. Treat grids as unsupported initially. Report all failed requirements. The host
can choose the portable output for the **whole figure** or request a different chart. Avoid drawing a portable overlay
on native axes unless the control exposes reliable bidirectional coordinate transforms and layout notifications.

### First Windows sample

1. Use a Windows-targeted C# shell and the `Microsoft.UI.Xaml.Controls.Charts` namespace. Merge
   `XamlChartsResources` after `XamlControlsResources` in `App.xaml`. Exercise figures authored in
   each language. Keep SDK types confined to the host.
2. On the UI thread, build `Samples` handles with `ItemsSource` set to verified collections of
   strings, doubles or dates. Add them to `Chart.Data`. Check conversion, finite values and equal
   lengths beforehand. A bad collection can leave a dimension unbound with only debug output.
3. Add explicit axes to `Chart.Axes`, then set `XValues`, `YValues`, `XAxis` and `YAxis` on each
   series by object identity. Register in `Chart.Series`. An axis belongs to one chart. Detach
   series before removing their axes. Use fresh objects for a second view.
4. Begin with snapshot replacement. For live changes, test a projected `ObservableCollection<T>`
   against the control's observable vector support. Batch related x and y changes as one validated
   replacement. Avoid transient length mismatches. Rebuild index-based label and marker overrides
   from stable keys. Unsubscribe on unload, cancel stale work and test repeated attach/detach.
5. Prefer solid brushes, markers and dashes. On theme changes reassign new axis brushes, including
   for high contrast. Test scaling, resizing and light/dark transitions. Set `AutomationProperties.Name`
   and `HelpText`. Expose the same data in an adjacent accessible table. Although the release notes
   describe automation peers, the guide warns about point access and keyboard limitations. Verify
   the actual automation tree and keyboard behavior with the pinned runtime.

The following C# sketch shows the intended binding for the prepared stage table. The same procedure
accepts an F#-authored figure. It assumes an empty `Chart` on the UI thread, a successful capability
check and the application resources above. The arrays stand in for columns returned by the adapter.

```csharp
using Microsoft.UI.Xaml.Controls.Charts;

var stages = new Samples { ItemsSource = new string[] { "Started", "Practicing", "Complete" } };
var counts = new Samples { ItemsSource = new double[] { 1, 0, 2 } };
var x = new CategoryAxis { Label = "Stage" };
var y = new LinearAxis { Label = "Responses", Minimum = 0, Maximum = 3, Spacing = 1 };
chart.Data.Add(stages);
chart.Data.Add(counts);
chart.Axes.Add(x);
chart.Axes.Add(y);
chart.Series.Add(new BarSeries
{
    Title = "Responses",
    XValues = stages, YValues = counts,
    XAxis = x, YAxis = y
});
```

Use the stage table as the first assertion. Changing source row 0 from 70 to 10 produces counts 1, 1, 1. Complete now
refers to row 2 alone. Inserting a row at the start must move index overrides with the keyed observations. The irregular
fit must fail preflight without changing the existing native chart.

## Verification

| Test level | Evidence required |
| --- | --- |
| Numerical | Exact edges, keys, masks, counts and table values. Check density area, tied ranks, constant samples and source mapping. Compare fitted values with Statistics within a stated tolerance. |
| Mapping | Monotonicity and inverse round trips within numerical or pixel tolerance. Include reversed axes, full integer range, decimal neighbors, subnormal and extreme doubles, gaps and clipped segments. |
| Prepared contract | Compare the [table emitter](#a-second-consumer-for-tests) output for every gallery figure with its checked-in text. Fail the build when the portable layout reads the figure after preparation. |
| Rendering | Parse SVG and compare element order, finite coordinates, outline geometry, text escaping and clips. Decode PNG independently, verify dimensions and alpha, and compare mark positions at 1× and 2×. Check pixel copies with padded strides. Use pinned fonts and reviewed tolerances for antialiasing. |
| Managed dependencies | Inspect the transitive restore graph, package contents and publish output for each supported runtime identifier. Reject package-supplied native assets, and native imports or dynamic library loading in our assemblies and their package dependencies. Reject external rendering processes. The shared framework's own native components are allowed, so compare with a bare .NET publish. Render the gallery with no UI stack or installed fonts. |
| Language and platform | Compile the [paired examples](plotting-api.md). Run the portable suite on Windows and Ubuntu, x64 and Arm64. Publish a trimmed [Native AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/) smoke app for each language. Publish a browser WebAssembly client on a machine without the `wasm-tools` workload and render one figure in it. Run native binding and automation checks separately on Windows. |
| Performance | Benchmark snapshot, statistics, layout, drawing, encoding, redraw and hit tests separately. Compare raw SVG, compressed SVG and PNG bytes, viewer load time, allocations, peak working set and latency distribution with hardware, dataset and backend. |

Start BenchmarkDotNet with 1,000, 100,000 and 1,000,000 points. Compare contiguous and strided inputs, one and many
groups, decimal and double values, sparse gaps and repeated resizes. Require no per-row boxing on typed paths and no
statistical recomputation on a simple resize. Set latency budgets from these measurements. For dense monotone lines,
trial preserving the first, last, minimum and maximum of each pixel column in original order within each contiguous
run. Compare with the full curve for spikes and gaps. Keep full data for selection and exact export. Treat scatter
aggregation as an explicit change of representation.

Run `dotnet build Axiotypic.slnx` and `dotnet test --solution Axiotypic.slnx` for the portable work. Keep the build and
tests independent of Python, browsers and installed Windows UI workloads. If more reference data are needed, follow the
repository's [recorded reference workflow](development.md#update-the-python-reference-values).

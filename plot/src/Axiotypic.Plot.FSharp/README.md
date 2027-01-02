# Axiotypic.Plot.FSharp

This library composes figures from F# with pipelines over [Axiotypic.Plot][plot]. See the [paired gallery][gallery]
for examples of figures, statistics and SVG export in both languages.

Call `figure.WriteSvg(stream)` to write SVG. Add `Axiotypic.Plot.Raster` to [export the same picture as PNG][png].
Labels use one line. Figure and axis titles can wrap to three lines. Plot declines right-to-left text, paragraph layout
and color fonts. Load only trusted fonts when supplying a text style.

The modules are `Column`, `Source`, `Bins`, `Mark`, `Axis`, `Panel`, `Plots`, `SurfacePanel`, `MeasuredPlot`, `Figure`
and `View`. They return the C# types, so a C# program can use the result. The Plot README shows [the same figure in both
languages][compose-a-figure].

`Panel.create` takes a list, an array or a sequence of layers, and `Panel.single` takes one. F# cannot pass layers one by
one to the C# method `Panel.Create`.

Use the same arrays or columns for a panel and for a layer. `Plots.line x y |> Panel.add (Mark.points x y)` draws a line
with a point at each pair. For columns, use `Plots.lineColumns` and `Mark.pointsColumns`.

Use `Plots.countsArray values` to count each distinct value, or `Plots.histogram bins scale values` to count numbers in
intervals. To choose what happens to missing values, use `Plots.countsColumn` or `Plots.histogramColumn`.
See [counts and histograms][counts].

Use `rows |> Plots.pointsBy x y` or `Plots.lineBy` to [plot records][records] with a function for each position. To add
a layer from records, use `Mark.pointsBy` or `Mark.lineBy`.

Use `Plots.residuals fitted errors` or `Plots.residualsOfFit fit` for a [residual plot][residuals]. If at least one
pair is complete, the panel includes a horizontal reference at zero.

Use `Plots.functionCurve (Range<float>(0., 4.)) 9 model.Density` for a [sampled function][functions].
The layer keeps the values and leaves a gap at each nonfinite result.

Use `Mark.contours x y &values` to draw [lines of equal value][contours] from a tensor with a row for each y and a
column for each x. `Mark.functionContours` samples a function of x and y. Plot chooses the levels. To give your own, use
`Mark.contoursAt levels` or `Mark.functionContoursAt levels`. Plot labels each line with its level where space allows.

Use `Plots.surface x y &values` or `Plots.surfaceFunction` to draw the same kind of grid as a [surface][surface]. Change
it with the `SurfacePanel` functions, then pass it to `Figure.ofSurface`.

Use `Plots.ecdf values` to see the fraction of observations at or below each value.
The [empirical distribution table][ecdf] gives the count, probability and source rows at each jump.

Use `Plots.qqPlot NormalDistribution.Standard scores` to compare scores with normal quantiles. The
[Q–Q plot table][quantiles] keeps each observation and source index, including ties.

Use `Panel.withBarLayout BarLayout.Grouped` to [compare series within each category][grouped].
Supply a layer per series with `Mark.bars`, `Mark.barsColumns`, `Mark.countsArray` or `Mark.countsColumn`.

Use `Panel.withBarLayout BarLayout.Stacked` to [add each series to a running total][stacked].
Positive and negative values accumulate separately within each category.

Use `Plots.step StepPosition.End x y` to [hold each value until the next change][step].
For a layer over columns, use `Mark.stepColumns`. Choose `StepPosition.Start` to change at the earlier x.

Use `Plots.boxPlot values` for one sample or `Plots.boxPlotBy categories values` to compare groups.
The [box plot table][box-plots] gives exact quartiles, whiskers and the source rows of outliers.

Use `Plots.violin values` or `Plots.violinBy categories values` to see the shape of each sample.
For limits, a bandwidth or equal widths, pass `ViolinOptions` to `Plots.violinWith` or `Plots.violinByWith`.
The [violin plot table][violins] gives the bandwidth, the width and the quartiles.

Use `Plots.heatMapOfMatrix x y &values` to show a [matrix as colored cells][heat-maps]. Use `Plots.heatMap x y values`
or `Plots.heatMapColumns` if each cell has a row. `Mark.withCellLabels TickFormat.Automatic` writes the numbers in the
cells.

Use `Plots.area baseline x y` or `Mark.areaColumns baseline x y` to [fill an area to a baseline][area].
The curve can cross the baseline. A missing observation breaks the fill.

Use `Mark.text x y labels` or `Mark.textColumns` to [name positions with text][text]. A null or blank label leaves its
row out. Choose the side and the distance with `Mark.withTextPlacement TextPlacement.Right 8.`.

Use `Mark.uncertaintyBand interval x lower upper` or `Mark.uncertaintyBandColumns` to describe the
[level and coverage of supplied bounds][uncertainty]. The prepared table retains the interval.

Use `Mark.withOpacity` on any layer, and `Mark.withColor` on any but a heat map. Lines, step lines, fitted lines,
sampled functions, contours, ECDFs, ranges, box plots and rules also take `Mark.withLineWidth` and `Mark.withDashes`.
Points, residuals, Q–Q plots and box plots take `Mark.withMarker` and `Mark.withMarkerSize`. Bars, counts, histograms
and rectangles take `Mark.withFillPattern`. See [how to style a layer][layer-style] for ranges, defaults and a complete
example.

Use `Mark.withColorValues numbers` or `Mark.withColorValuesColumn` to [color points by a number][color-values]. Choose
the scale with `Panel.withColorScale`, such as `ColorScale.lowToHigh` or `ColorScale.around 0.` for differences with a
sign. Use `Figure.withSharedColorScale true` to give a number the same color in every panel of a grid.

`Figure.grid 2 2 [ Some first; Some second; None; Some last ]` arranges existing panels in row order.
The blank leaves the last panel in cell four. Use `Figure.replaceLayerIn "panel-4" "limits" layer` when
several panels use that layer key. Use `Figure.withSharedX AxisSharing.Column` to align horizontal axes down
each column, `Figure.withSharedY AxisSharing.Row` to align vertical axes across each row and
`Figure.withSharedLegend true` to show each titled series once below the grid. Use
`Figure.withLegendPlacement LegendPlacement.Right` to put the legends to the right of the plot areas or the grid.

Use `Figure.withBackground Colors.Transparent` and `Figure.withLegend false` to [fit a figure into an app][app] that has
its own background and draws its own legend.

Use `View.create prepared` to [select points and bins, pan and zoom][view] in one view of a prepared figure.
`View.apply` takes an action for a key. `View.selectAt`, `View.pan` and `View.zoom` take a layout and positions on the
page. `View.selection` gives the selected item as an option.

Use `Axis.utc |> Axis.withUtcTicks dates` to mark chosen instants with [UTC calendar labels][utc].
For your own text, use `Axis.utc |> Axis.withUtcTickLabels dates labels`. Supply the instants in increasing
UTC order, even on a reversed axis. Use `Axis.withAutomaticTicks` to clear the request.

Use `Axis.withTickFormat (TickFormat.Percent 0)` or `TickFormat.Fixed 2` to [format the numbers beside the ticks][format].
On a UTC axis use `Axis.withTickFormat TickFormat.Date` or another [date or time format][dates].

Use `Axis.withGridLines true` to [continue each major tick across the plot area][grid-lines].

Use `Axis.withMinorTicks [| 2; 5; 20; 50 |]` to [add shorter marks without labels][minor-ticks], and
`Axis.withMinorGridLines true` to draw a line at each of them.

Use `Panel.withEqualUnits true` to [give one unit the same length on both axes][equal-units].

`Figure.prepare` checks a figure and raises `PlotException` if it finds a problem. `Figure.tryPrepare` returns a
`Result` whose error lists the problems found. See [the example in both languages][check-a-figure-before-drawing-it].
`Figure.prepareWith` and `Figure.tryPrepareWith` do the same with a [cancellation token][cancel].

`Figure.tryLayout` draws a prepared figure on a page of one size, and returns a `Result` in the same way. The Plot
README has [an example in both languages][draw-a-figure].

Read a setting from the property of the C# type, such as `panel.X` or `layer.Opacity`. The Plot README shows how to [read
and reuse the settings][settings].

`Column.ofArray` copies an array into a column, and `Column.ofImmutableArray` shares one. See the [column
example][hold-the-data-in-columns].

`Column.ofCategorical order values` gives a category axis its [order][category-order], including categories that no value
has.

`Column.ofOptions`, `Column.ofValueOptions` and `Column.ofMasked` make columns with missing values. The Plot README
has [an example][leave-out-missing-values].

`Source.column` reads a typed column from a data frame, and `Column.ofTensor` copies a tensor with one dimension. The
Plot README has examples of [frames][take-columns-from-a-data-frame] and [tensors][take-a-column-from-a-tensor].

## Check the units of the limits

`MeasuredPlot` takes values with F# units. Limits in another unit do not compile. Set the limits, margins and titles in
any order.

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Plot.FSharp

let times = [| 0.0<s>; 1.0<s>; 10.0<s> |]
let distances = [| 0.0<m>; 2.0<m>; 16.0<m> |]

let panel =
    MeasuredPlot.line times distances
    |> MeasuredPlot.withYLimits 0.0<m> 20.0<m>
    |> MeasuredPlot.withYTicks [| 0.0<m>; 10.0<m>; 20.0<m> |]
    |> MeasuredPlot.withXTickLabels [| 0.0<s>; 10.0<s> |] [| "Start"; "Finish" |]
    |> MeasuredPlot.withTitles "Time (s)" "Distance (m)"
    |> MeasuredPlot.toPanel
```

`MeasuredPlot.lineDecimal`, `pointsDecimal`, `withXLimitsDecimal` and `withYLimitsDecimal` do the same for `decimal`.
Use `withXTicksDecimal`, `withYTicksDecimal`, `withXTickLabelsDecimal` or `withYTickLabelsDecimal` for decimal ticks.
For minor ticks use `withXMinorTicks`, `withYMinorTicks`, `withXMinorTicksDecimal` or `withYMinorTicksDecimal`.
The compiler rejects seconds on the distance axis. Set limits and ticks in either order. Clear a request for major ticks
with `withAutomaticXTicks` or `withAutomaticYTicks`. An empty array removes the minor ticks.

`MeasuredPlot.withMargins 0. 0.05` sets the margins of the horizontal and the vertical axis. An axis with fixed limits
has no margin.

`MeasuredPlot.withEqualUnits true` gives one unit the same length on both axes. It compiles only if both axes have the same
unit. Seconds and meters do not.

F# removes units when it compiles. The finished panel has none, so nothing checks the units of a layer that you add to it.

## Design

See the [API design][plotting-api] for the reasons behind the calls and for those that are still proposals.

[plot]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md
[utc]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#plot-instants-on-a-utc-axis
[functions]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#sample-a-function
[contours]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#draw-lines-of-equal-value
[surface]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#draw-a-surface
[ecdf]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#read-an-empirical-cumulative-distribution
[counts]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#count-observations-and-draw-intervals
[category-order]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#set-the-order-of-categories
[grouped]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#group-bars-by-category
[stacked]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#stack-bars-by-category
[step]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#draw-a-step-line
[quantiles]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#compare-sample-and-theoretical-quantiles
[violins]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#draw-violin-plots
[heat-maps]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#draw-heat-maps
[box-plots]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#draw-box-plots
[residuals]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#plot-residuals-against-fitted-values
[settings]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#read-and-reuse-the-settings
[app]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#fit-a-figure-into-an-app
[view]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#select-points-and-bins-pan-and-zoom
[grid-lines]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#draw-grid-lines
[color-values]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#color-points-by-a-number
[minor-ticks]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#add-minor-ticks
[equal-units]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#compare-distances-in-any-direction
[format]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#format-tick-labels
[dates]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#format-dates-and-times
[gallery]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/README.md
[compose-a-figure]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#compose-a-figure
[area]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#fill-an-area-to-a-baseline
[text]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#name-positions-with-text
[uncertainty]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#label-an-uncertainty-band
[layer-style]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#style-a-layer
[check-a-figure-before-drawing-it]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#check-a-figure-before-drawing-it
[cancel]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#cancel-a-long-preparation
[draw-a-figure]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#draw-a-figure
[png]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#export-a-png
[hold-the-data-in-columns]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#hold-the-data-in-columns
[records]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#plot-records
[leave-out-missing-values]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#leave-out-missing-values
[take-columns-from-a-data-frame]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#take-columns-from-a-data-frame
[take-a-column-from-a-tensor]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md#take-a-column-from-a-tensor
[plotting-api]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/plotting-api.md

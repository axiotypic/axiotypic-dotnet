# Annotations, axis controls and later Plot features

Start with the [residual plot][residuals]. Label the point farthest above or below the fitted line. Let the
author choose which values appear on the vertical axis and draw faint lines through them. A reader should be able to
find the original observation in the table and read the same result in a printed report.

This proposal builds on the [Matplotlib comparison][comparison] and the [feature priorities][priorities].
The [Plot stream][stream] defines the work through P36. The [workplan][workplan] sets the order.
The [six follow-up tasks][follow-up] add up to an estimated nine pull requests.
Agree on each public API with the stream owner before implementation.

## Which work belongs where

| Need | Existing work | Boundary for this plan |
| --- | --- | --- |
| Space around the data | [P30][p30] and [the margin change][margins] | Reuse `Axis.WithMargin`. Text size, ticks and grid lines must never add a second margin. |
| Markers, dashes, patterns and reference lines | [P31][p31] and [the change to marker areas and rules][markers] | Keep style choices per layer in P31. A later size scale reads a different value for each point. |
| Whole numbers on count axes and separators between bins | [P32][p32] and [PR 1414][count-pr] | Keep one automatic tick algorithm. P32 excludes formats chosen by the caller. A line between histogram bins is independent of a grid line. |
| Long titles, category names and legends | [P33][p33] | Reuse its measured boxes, wrapping, rotation and grid alignment. Keep automatic layout of these labels separate from text placed by an author. |
| Names at data positions | [P34][p34] | Use its text mark, offsets, tables, omission rules and overlap warnings. Arrows and automatic bar labels are separate additions. |
| Equal distances on both axes | [P35][p35] | Place labels and grid lines using the final centered plot area. Leave axis ratio and its checks in P35. |
| Horizontal bars and counts, bars with a start value | [P36][p36] | Use the bar geometry from P36 for value labels. P36 owns the waterfall change and coordination with [SHAP qualification][shap]. |

Only the correspondence diagrams in [the categorical examples][categorical] need both P34 and P35. They compare
distances within each set of labeled points. Keep the statistical calculations and worked examples in that task. The
[residual quantile and dose curve checks][quantiles] can use the existing layers.

Follow the stream's order for P30 and P31. Agree on the order of edits to `plot/src`, especially the layout files
shared with P32 and P33. These changes can affect the same expected pictures even when neither needs the other.
The [follow-up tracker][follow-up] keeps the six additions separate from the seven tasks in the original plan.

## The first figure

The [line fit][fit] predicts 1, 3 and 21. The observed values are 10, −7 and 22. Subtract each prediction from
its observation to get the [residuals][residuals] 9, −10 and 1. The second observation has the largest absolute
residual. Keep the zero line that `Plots.Residuals` already supplies.

| Check | Expected result |
| --- | --- |
| Label the second observation | The text "Observed −7" sits above (3, −10). Its box is centered on the point's x position. Its bottom edge is six page units above the point. |
| Keep the original rows | Supply all three positions and a label column with only the middle value present. The label table identifies row 1, counting from zero, and lists 0 and 2 as omitted. The residual table still has all three rows. |
| Choose ticks | Set the y limits to −12 and 12 and request −10, 0 and 10. Each value has one label. Reversing y reverses their order on the page. |
| Draw grid lines | The horizontal lines at −10 and 10 pass through their ticks. The zero rule remains a reference layer above the grid. It keeps its opacity and has no legend entry. |
| Change the page | Repeat at 640 × 480 and 480 × 640. The label stays above the point, also with a reversed y-axis. A PNG at twice the scale doubles the pixel offset without changing the layout. |

Use [P34][p34] for the first two checks, alongside its gallery of at least ten labels. The next two checks
cover numeric ticks and grid lines. Use the last check for all three changes.

## Annotations

### Label points under P34

Split the existing task at the boundary between preparation and layout. Add the public calls with their checks
in the last change. The split and the names of new methods are proposals.

1. **Prepare the rows.** Use the same position types as `Mark.Points`. Copy the label column and select complete
   triples before either axis sees a value. Include only anchor positions in automatic limits. Preserve the typed
   positions, text, source rows and omissions in the table. Count the labels in the summary. Test missing labels
   and positions separately, including an extreme value paired with a missing label.
2. **Place and draw the labels.** Measure each visible string with the figure's text style. Project its data
   position, called its anchor, using the same scales as the points. Apply the offset in page units after
   projection. Use the axis color by default and honor layer color and opacity. Paint in layer order.
   Exclude text from the series count and both local and shared legends.
3. **Check the edges and overlaps.** Keep overlapping labels in place and limit warnings as described below.
   Use the existing unsupported text policy. Test a missing glyph, a replacement and an empty layer.
   Expose `Mark.Text` and the corresponding F# functions. Verify the paired samples and a shared grid with reversed axes.

**Sparse category labels.** For points at A, B and C with only B labeled, declare the same levels A, B and C
in that order on both position columns. The [category scale][categories] then puts B in the middle. The text
table keeps source row 1 and lists 0 and 2 as omitted. Without declared levels the complete text rows supply
only B. Expect `AxisTypeMismatch` when the point layer supplies A, B and C.

**Panel edges.** Skip an anchor outside fixed data limits as for points, but keep its row in the table. A label
may enter the margin. The [grid renderer][grid-source] clips each panel to its cell, so treat that cell as the
panel's page. If any text would cross a page or cell edge, report `NotEnoughSpace` with the panel, layer and
source row before drawing. Check both sides of a shared boundary. A label that overlaps a tick label but stays
inside the cell should draw with a warning identifying the layer, row and tick.

**Overlap warnings.** Use the [text measurer][measurer] and [layout][layout] to check the boxes before drawing.
Visit text labels in layer order, then source row order. For each label, check earlier labels in the same order,
then ticks in axis order (x before y) and increasing value order. Report the first ten overlaps per panel.
On the eleventh, issue one warning that further overlaps were omitted and stop looking for pairs in that panel.
Continue checking edges and cancellation. Test 10,000 labels at one anchor, including cancellation during layout.

For two overlapping text labels, give one warning naming both source rows and their layer keys. The current
[diagnostic][diagnostic] has one row field. Agree how to identify the other row without parsing the message.

### Add a line or arrow from a label to its point

One pull request after P34. Extend the text layer with an optional straight line, with or without an arrowhead.
Reuse the label's position, offset, color and opacity. Start at the label's nearest edge and end at the data point.
Draw the line before its text. Keep the arrowhead size in page units. Leave automatic movement and bent lines for a
separate use case.

Check the tip against the projected anchor after a resize and an axis reversal. If the box covers the anchor or
there is too little room for the head, keep the label and warn about the undrawn arrow. No new series, source row
or contribution to the limits should appear. With the option off, the SVG must match P34 byte for byte.

### Label bars and counts

Two pull requests after P34 and P36. Attach the option to the bar layer so replacing that layer also replaces
its labels. Use the final bar positions, including group offsets. Share the calculation with the
[bar painter][painter] before it clips the ends or discards zero-area rectangles.

1. **Label the end.** Draw the value at the true end, with the offset pointing outwards on either orientation.
   A bar from 2 to 6 reads "6". For [ordered counts][counts], the unused middle category reads "0".
   Omit missing bars and skip the label if the true end lies outside fixed limits. Test a reversed category axis,
   a reversed value axis and a missing bar in a group.
2. **Label the change.** Center the signed change on a segment. The bar from 2 to 6 reads "4". In the
   [stacked example][stacks], South's Tuesday segment runs from −2 to −6. Its change is −4. Read the
   [prepared starts and ends][stack-source] and keep the original source groups. Test both signs, labels wider
   than a segment and the overlap warning.

For a segment label, project both ends before clipping and average their page positions. Skip the label if that
center lies outside the plot. On a square-root axis a bar from 0 to 4 reads "4" at the position of 1, halfway
along the bar in either axis direction. With limits of 2 and 4, the end is visible but the center is outside.

Use the distinction between [endpoint and segment labels][mpl-bars] to make the choice explicit. Leave custom
per-row wording to the text mark where the author supplies the positions.

## Axis controls

### Choose major ticks

A major tick is a short mark beside an axis, usually with a label. P37 covers two kinds of positions.
P32 governs automatic count spacing and P33 governs label layout. Neither text marks nor equal scales are prerequisites.

1. **Numeric positions.** Use [`Axis.WithTicks(values)` and `Axis.withTicks values`][numeric] for linear, log
   and square-root axes. Accept positions in the original units. Keep the values exact until projection. Allow
   literal labels and preserve the F# unit checks when adding tick positions to a measured panel.
2. **UTC positions.** Use [`Axis.WithUtcTicks(dates)` and `Axis.withUtcTicks dates`][instants] for the instant
   types supported by `Axis.Utc`. Compare instants in UTC before checking their order. Preserve elapsed time
   and use the existing calendar labels unless the caller supplies text.
   Category and ordered axes already take their names and order from the data. Leave their layout to P33.

Copy inputs. Reject mismatched lengths, blank or repeated labels, missing values, nonfinite numbers, duplicates
and decreasing positions. Reversing the axis changes display order only. Use the existing distinction between
argument errors at construction and type or domain errors during preparation. For example, zero is invalid on a
log axis. A tick on a time axis must identify an instant. Two offsets representing the same instant are duplicates.

Keep a tick request separate from the data. [Matplotlib can enlarge the visible range][mpl-ticks] to include a
requested tick. Plot should keep its limits because reports often compare panels over a fixed range. Ignore valid
positions outside the final limits before formatting or measuring labels. An invisible tick cannot cause a
duplicate formatted label. With no limits, draw no ticks. An explicit empty list hides ticks and labels.
Use `Axis.WithAutomaticTicks()` to restore automatic spacing. Explicit positions override automatic count spacing.

Resolve the request in [axis sharing][sharing] after checking the axis type. If one panel supplies it, use it
for the shared group. If several do, require equal positions and labels. Name both panels and the axis on conflict.
Keep the request with the [prepared scale][prepared]. Check these cases before accepting the change.

| Input | Expected result |
| --- | --- |
| Ticks at 2⁵³ and 2⁵³ + 1 on a narrow numeric range | Two distinct positions and labels, as in the [precision example][precise]. |
| The same ticks labeled "A" and "B" on a fixed linear range from 0 to 2⁵⁵ | Both project to the same fraction. `TryLayout` returns false. `PrecisionLoss` takes precedence over `NotEnoughSpace` on that axis. A larger page gives the same error. |
| 1, 10 and 100 on a log axis, or 0, 1 and 4 on a square-root axis | The middle tick sits halfway between the other two. |
| January 1, February 1 and March 1, 2024 at midnight UTC | The two distances are in the ratio 31 to 29. |
| One tick inside fixed limits, then none | Draw just that tick, then none. The limits and prepared data stay unchanged. |
| A literal label too wide for a shared panel | Report `NotEnoughSpace` with the panel and axis. Never replace an explicit list with fewer automatic ticks. |

Check every retry in [`FigureLayout`][layout], including the choice of narrower vertical labels and the
[grid alignment pass][grid-source]. An explicit list has a single candidate. For automatic placement keep
[`Ticks`][ticks], [nonlinear ticks][nonlinear] and [`UtcTicks`][utc] as the sources of candidates.

### Draw grid lines

One pull request. This can use automatic ticks alone.
Propose `Axis.WithGridLines()` and `Axis.withGridLines true`. On x draw vertical lines and on y draw horizontal
ones. Use the final tick positions after layout. Clip to the plot area. Draw after the background and before axes
and layers. Leave the grid off by default. Allow each panel to choose which lines to show on shared scales.

Test sparse automatic ticks, category centers, a reversed log axis and an empty panel. Check that each line
meets its tick, no line crosses into a margin and none draws over the axis stroke. Test both themes and the
zero rule in the residual plot. Switching the grid on must leave the layout, legend and tables unchanged.
With numeric ticks from P37, repeat the check at −10, 0 and 10. With P34 too, check the full labeled figure.

### Format the labels

One pull request for numbers, then one for dates. Separate the choice of values from the text that represents
them. Start with fixed decimal places and percentages on numeric axes, then date and time choices on UTC axes.
Use immutable settings that can be compared across panels. Keep arbitrary formatting functions out of this step.

- Normalize equal requests on shared axes. Reject a format that conflicts with literal labels. Keep literal
  strings unchanged. For generated strings use the layout culture. SVG coordinates always use invariant numbers.
- Format before measuring. A share of 0.25 should read "25%" with zero decimal places in a culture that places
  the sign immediately after the digits. Keep 0.25 in the table and scale. Check two different decimal separators.
- If a format turns distinct values into the same label, try another candidate for automatic ticks. For explicit
  ticks report `InvalidData` with the axis and repeated label. Test 0.121 and 0.124 as whole percentages and
  two midnights formatted only as times. Report the same error if no automatic choice gives distinct labels.
  A collision of positions is a separate `PrecisionLoss` diagnostic.

### Add minor ticks

One pull request after major ticks and grid lines. Minor ticks are shorter, unlabeled marks between major ticks.
Start with explicit numeric positions. Reject duplicates and a position also requested as a major tick. If an
automatic major tick coincides with a minor tick, draw the major tick alone. Allow grid lines at major ticks,
minor ticks or both. Verify 1, 10 and 100 with minor ticks at 2, 5, 20 and 50 on a log axis. The minor ticks
must follow the log scale and leave the major labels and margins unchanged.

## Order of changes and checks

Prioritize the [first figure](#the-first-figure). Check its text ([P34][p34]), numeric ticks (P37) and grid
lines (P38) independently. The second column lists only the tasks that must finish first.

| Task | Needs | Pull requests | Check to show in review |
| --- | --- | ---: | --- |
| [P37 Major ticks][p37] | None | 2 | Numeric positions first, then UTC. The explicit list survives layout retries. |
| [P38 Grid lines][p38] | None | 1 | Each grid line meets its automatic tick and stops at the plot boundary. |
| [P39 Point callouts][p39] | [P34][p34] | 1 | The arrow follows the point while its head keeps the same size. |
| [P40 Tick formats][p40] | [P37][p37] | 2 | Decimal, percentage and time labels stay distinct in a shared grid. |
| [P41 Bar labels][p41] | [P34][p34] and [P36][p36] | 2 | The same segment can show its endpoint or its signed change. |
| [P42 Minor ticks][p42] | [P37][p37] and [P38][p38] | 1 | The log example has three labels and seven distinct tick positions. |

For each change, use `plot/src`, `plot/test`, `plot/samples` and the [gallery][gallery]. Update the
[API examples][api] and [rendering rules][rendering] with the behavior the change delivers. Keep proposed
calls out of the package guides until they compile.

1. Add a test that fails without the change. Use [fixed text metrics][fixed] for hand calculations and the
   bundled fonts for the gallery. Check labels, positions and diagnostic codes before comparing images.
2. Keep each option immutable. Mutate the caller's arrays after construction. Check equality, hashing, layer
   replacement and the original figure. Check the F# signatures and the C# unshipped API baseline. For measured
   ticks, compile an example that incorrectly gives seconds on a distance axis and require it to fail.
3. Compare the C# and F# tables, summaries, diagnostics and SVG bytes. Render PNG from the same layout.
   Keep existing SVG bytes when new options are absent. Check this against the version immediately before
   each change, since P30 through P33 intentionally change some defaults.
4. Run the [fast tests][fast] with `plot/plot.slnf`, then the paired programs and the [contract check][contracts].
   Follow the [build and test instructions][build] before review. All ordinary tests must work offline.

## What follows the first figure and axis controls

The next stages use the same tables, scales and layout. Each row gives a first example and the check that would
justify extending it. Split the larger stages into tasks when the example and public calls are agreed.

| Stage | First change and dependency | Check before extending it |
| --- | --- | --- |
| Color and size | Reuse the [grouping and color proposal][grouping] and its [contract stubs][contracts]. Keep categories distinct from continuous values. Give points a numeric color scale and a color bar. Then vary marker area by a second column, using P31's equal-area shapes. | In two panels, −10, 0 and 10 get the same colors on the same scale even if one panel lacks a value. Doubling the size value doubles area. A missing value stays distinct from zero. |
| Matrices and dense data | Reuse that color scale for a two-dimensional tensor. Start with rectangular cells. Add correlation matrices and counts in two-dimensional bins before considering hexagons. | A 2 × 3 matrix with one missing cell and one zero preserves row order, column order and both values in the table. A shared color bar explains two panels. Counts retain the source rows in each bin. |
| Panel layouts | Extend the existing grid with unequal row and column sizes. Keep the [facet proposal][grouping] for splitting observations into panels. | A fit and a smaller residual panel share horizontal positions, including after a resize. A shared legend and color bar leave both axes aligned. |
| Printing | Use the existing [mixed SVG design][mixed] for selected dense layers. Evaluate PDF separately in Drawing against the same picture. | Compare file size and rendering time on the same data. Verify layer order, transparency and vector labels. Keep pure SVG available. |
| Interactive use | Start with [per-view state][view] and the existing inverse scales. Add a way to identify the row under a pointer or keyboard cursor, then pan and zoom in a host. | Selecting a point identifies its source row. Selecting a bin identifies its group. Zooming one view leaves another view and the prepared tables unchanged. |

Revisit this order if the first users need a live view more than a printed report. The [later candidates][priorities]
already cover secondary axes, polar coordinates, fields and 3D. Keep them separate from the first set of changes.

[residuals]: ../plot/samples/Residuals/
[fit]: ../plot/samples/FittedLine/
[comparison]: plotting-matplotlib.md
[priorities]: plotting-plan.md#feature-priorities
[stream]: https://github.com/axiotypic/axiotypic-dotnet/issues/1236
[follow-up]: https://github.com/axiotypic/axiotypic-dotnet/issues/1466
[workplan]: https://github.com/axiotypic/axiotypic-dotnet/issues/32
[p30]: https://github.com/axiotypic/axiotypic-dotnet/issues/1228
[p31]: https://github.com/axiotypic/axiotypic-dotnet/issues/1229
[p32]: https://github.com/axiotypic/axiotypic-dotnet/issues/1230
[p33]: https://github.com/axiotypic/axiotypic-dotnet/issues/1231
[p34]: https://github.com/axiotypic/axiotypic-dotnet/issues/1232
[p35]: https://github.com/axiotypic/axiotypic-dotnet/issues/1233
[p36]: https://github.com/axiotypic/axiotypic-dotnet/issues/1235
[p37]: https://github.com/axiotypic/axiotypic-dotnet/issues/1473
[p38]: https://github.com/axiotypic/axiotypic-dotnet/issues/1474
[p39]: https://github.com/axiotypic/axiotypic-dotnet/issues/1476
[p40]: https://github.com/axiotypic/axiotypic-dotnet/issues/1478
[p41]: https://github.com/axiotypic/axiotypic-dotnet/issues/1480
[p42]: https://github.com/axiotypic/axiotypic-dotnet/issues/1482
[margins]: https://github.com/axiotypic/axiotypic-dotnet/pull/1346
[markers]: https://github.com/axiotypic/axiotypic-dotnet/pull/1350
[count-pr]: https://github.com/axiotypic/axiotypic-dotnet/pull/1414
[shap]: https://github.com/axiotypic/axiotypic-dotnet/issues/1210
[categorical]: https://github.com/axiotypic/axiotypic-dotnet/issues/1082
[quantiles]: https://github.com/axiotypic/axiotypic-dotnet/issues/1083
[categories]: ../plot/src/Axiotypic.Plot/Categories.cs
[grid-source]: ../plot/src/Axiotypic.Plot/FigureLayout.Grid.cs
[measurer]: ../plot/src/Axiotypic.Plot/TextMeasurer.cs
[layout]: ../plot/src/Axiotypic.Plot/FigureLayout.cs
[diagnostic]: ../plot/src/Axiotypic.Plot/PlotDiagnostic.cs
[painter]: ../plot/src/Axiotypic.Plot/PanelPainter.cs
[counts]: ../plot/samples/OrderedCounts/
[stacks]: ../plot/test/Axiotypic.Plot.Tests/ExpectedText/stackedBars.txt
[stack-source]: ../plot/src/Axiotypic.Plot/StackPreparation.cs
[mpl-bars]: https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.bar_label.html
[mpl-ticks]: https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.set_xticks.html
[numeric]: plotting-api.md#numeric-ticks
[instants]: plotting-api.md#utc-axes
[sharing]: ../plot/src/Axiotypic.Plot/Preparation.Sharing.cs
[prepared]: ../plot/src/Axiotypic.Plot/PreparedPanel.cs
[precise]: ../plot/samples/DecimalSecondsAndLargeIntegers/
[ticks]: ../plot/src/Axiotypic.Plot/Ticks.cs
[nonlinear]: ../plot/src/Axiotypic.Plot/Ticks.Nonlinear.cs
[utc]: ../plot/src/Axiotypic.Plot/UtcTicks.cs
[gallery]: ../plot/README.md
[api]: plotting-api.md
[rendering]: plotting-rendering.md#portable-rendering
[fixed]: ../plot/test/Axiotypic.Plot.Tests/FixedTextMeasurer.cs
[fast]: ../CONTRIBUTING.md#run-the-fast-tests-while-you-work
[contracts]: plotting-contracts/README.md
[build]: ../CONTRIBUTING.md#build-and-test
[grouping]: plotting-api.md#grouping-and-small-multiples
[mixed]: plotting-rendering.md#mixed-svg-output
[view]: plotting-api.md#small-public-surface

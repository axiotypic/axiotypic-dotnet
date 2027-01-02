# Plot gallery

## Run a sample

Each folder has a C# app, an F# script and instructions. Both programs write the same SVG in `artifacts/plots` and print
the same description of it. The sample that selects, pans and zooms writes an SVG for each of its two views. On macOS
and Linux you can also run either file directly, for example `./plot/samples/Histogram/Histogram.fsx`.

| Topic | Samples |
| --- | --- |
| Fit and count | [Fitted line](samples/FittedLine/), [Residuals](samples/Residuals/), [Histogram](samples/Histogram/), [Ordered counts](samples/OrderedCounts/) |
| Distributions | [Empirical cumulative distribution](samples/Ecdf/), [Box plots](samples/BoxPlots/), [Violin plots](samples/Violins/), [Q–Q plot](samples/QqPlot/), [Function curve](samples/FunctionCurve/) |
| Fitted models | [Residual quantiles](samples/ResidualQuantiles/), [Dose curves](samples/DoseCurves/) |
| Two inputs | [Lines of equal value](samples/Contours/), [surface](samples/Surface/) |
| Colors | [Heat map](samples/HeatMap/), [Colored points](samples/ColoredPoints/), [Shared color bar](samples/SharedColors/) |
| Axes | [UTC dates](samples/UtcAxis/), [Nonlinear axes](samples/NonlinearAxes/), [Minor ticks](samples/MinorTicks/), [Measured limits](samples/MeasuredLimits/), [Equal units](samples/EqualUnits/), [Decimal seconds and large integers](samples/DecimalSecondsAndLargeIntegers/) |
| Intervals | [Rules and rectangles](samples/RulesAndRectangles/), [Estimates and ranges](samples/EstimatesAndRanges/), [Band with a missing bound](samples/BandWithAMissingBound/), [Uncertainty band](samples/UncertaintyBand/), [Filled area](samples/FilledArea/) |
| Missing values | [Mask and option](samples/MaskAndOption/), [Complete pairs from records](samples/RecordSelectorsKeepOnlyCompletePairs/), [No complete rows](samples/NoCompleteRows/) |
| Data sources | [Frame and tensor](samples/FrameAndTensor/) |
| Category bars | [Grouped bars](samples/GroupedBars/), [Stacked bars](samples/StackedBars/) |
| Lines and legends | [Step line](samples/StepLine/), [Styled lines](samples/StyledLines/), [Markers and dashes](samples/MarkersAndDashes/), [Shared legend](samples/SharedLegend/) |
| Labels | [Labeled points](samples/LabeledPoints/) |
| Grids | [Independent panels](samples/IndependentPanels/), [Shared panels](samples/SharedPanels/) |
| Output | [Dense layers as images in SVG](samples/BitmapLayers/) |
| Views in an app | [Select, pan and zoom](samples/SelectAndZoom/) |

By default, Plot adds a [margin](src/Axiotypic.Plot/README.md#change-the-margin-around-the-data) of 5% at each end of
the data range on a continuous axis. It leaves no space beyond an outermost baseline. Fixed limits and single values
ignore the margin setting. The [residual plot](samples/Residuals/) shows how to
[choose numeric ticks and labels](src/Axiotypic.Plot/README.md#choose-numeric-ticks) without changing the axis limits.
It also has a [grid line](src/Axiotypic.Plot/README.md#draw-grid-lines) at each of those ticks.
The [cumulative distribution](samples/Ecdf/) shows how to
[write tick labels as percentages](src/Axiotypic.Plot/README.md#format-tick-labels), and the
[UTC axis](samples/UtcAxis/) shows how to [write them as dates](src/Axiotypic.Plot/README.md#format-dates-and-times).
The [minor ticks](samples/MinorTicks/) show how to
[mark values between the labels](src/Axiotypic.Plot/README.md#add-minor-ticks), with or without grid lines.

An axis has [ticks at whole numbers only](src/Axiotypic.Plot/README.md#read-counts-from-the-axis) when every layer on it
is a count or a histogram on the count scale. A thin line separates neighboring bins of a histogram. It is
[left out](src/Axiotypic.Plot/README.md#tell-neighboring-bins-apart) beside a bin that is less than 5 units wide on the
page.

## Test the gallery

Run the gallery with `dotnet test --solution plot/plot.slnf`. The [C# figures](test/Axiotypic.Plot.Tests/GalleryTests.cs)
and [F# figures](test/Axiotypic.Plot.FSharp.Tests/Gallery.fs) share the types in
[Axiotypic.Plot](src/Axiotypic.Plot/README.md). Each pair runs in one process. The tests compare both tables with the
expected file, then compare the summaries, labels, diagnostics and SVG bytes. Each language also writes the figure it
receives from the other using the bundled font.

The [sample tests](test/Axiotypic.Plot.Samples.Tests/PlotSampleTests.cs) run each program in a separate process. They
check the SVG page size, title and description and compare the file byte for byte with the gallery figure. The test of
the sample with two views sends both programs the same commands, then compares their text and files.

[Bitmap layer tests](test/Axiotypic.Plot.Tests/BitmapLayerTests.cs) draw chosen layers as images in SVG. They check the
order, the clips and the pixels, and that a request without layers gives the same bytes as before.

| C# test | F# function | What to look for | Expected table |
| --- | --- | --- | --- |
| `FittedLine` | `fit` | Fixed limits and a fitted line after changing the arrays | [Text](test/Axiotypic.Plot.Tests/ExpectedText/fitted-line.txt) |
| `Residuals` | `residuals` | Signed errors against fitted values, with a reference line at zero above the grid lines | [Text](test/Axiotypic.Plot.Tests/ExpectedText/residuals.txt) |
| `OrderedCounts` | `stages` | An ordered series with an unused middle category | [Text](test/Axiotypic.Plot.Tests/ExpectedText/stages.txt) |
| `GroupedBars` | `groupedBars` | Morning and evening orders side by side for each day | [Text](test/Axiotypic.Plot.Tests/ExpectedText/groupedBars.txt) |
| `StackedBars` | `stackedBars` | Gains and losses at two warehouses | [Text](test/Axiotypic.Plot.Tests/ExpectedText/stackedBars.txt) |
| `Histogram` | `histogram` | Unequal widths and exact densities | [Text](test/Axiotypic.Plot.Tests/ExpectedText/histogram.txt) |
| `CountHistogram` | `countHistogram` | Whole-number ticks and a line between neighboring bins | [Text](test/Axiotypic.Plot.Tests/ExpectedText/count-histogram.txt) |
| `FunctionCurve` | `density` | A triangular density over a histogram on the same scale | [Text](test/Axiotypic.Plot.Tests/ExpectedText/density.txt) |
| `Contours` | `contours` | Four levels of an error around its lowest value, with the last level cut by the grid | [Text](test/Axiotypic.Plot.Tests/ExpectedText/contours.txt) |
| `Surface` | `surface` | The same kind of error as the height of a surface, with its lowest point in view | [Text](test/Axiotypic.Plot.Tests/ExpectedText/surface.txt) |
| `Ecdf` | `ecdf` | Tied readings, cumulative probabilities as percentages and both tails | [Text](test/Axiotypic.Plot.Tests/ExpectedText/ecdf.txt) |
| `BoxPlots` | `boxes` | Waiting times by route with linear quartiles and an outlier | [Text](test/Axiotypic.Plot.Tests/ExpectedText/boxes.txt) |
| `Violins` | `violins` | Two violins of equal area that stop at zero, and three points for a route with too few waits | [Text](test/Axiotypic.Plot.Tests/ExpectedText/violins.txt) |
| `QqPlot` | `quantiles` | Tied scores against standard normal quantiles, with original row indices | [Text](test/Axiotypic.Plot.Tests/ExpectedText/quantiles.txt) |
| `UtcAxis` | `utc` | A tick with the full date at each forecast in UTC, with the original offsets in the table | [Text](test/Axiotypic.Plot.Tests/ExpectedText/utc.txt) |
| `NonlinearAxes` | `nonlinear` | A logarithmic dose axis and a square-root count axis in the original units, with grid lines on both | [Text](test/Axiotypic.Plot.Tests/ExpectedText/nonlinear.txt) |
| `MinorTicks` | `minorTicks` | Shorter marks between the labels of both axes, with a grid line at each minor tick of the dose axis only | [Text](test/Axiotypic.Plot.Tests/ExpectedText/minor-ticks.txt) |
| `EqualUnits` | `equalUnits` | Two legs of a route, where the second is twice as long on the page in another direction | [Text](test/Axiotypic.Plot.Tests/ExpectedText/equal-units.txt) |
| `RulesAndRectangles` | `intervals` | Intervals and two solid reference lines in the color of the axes | [Text](test/Axiotypic.Plot.Tests/ExpectedText/intervals.txt) |
| `EstimatesAndRanges` | `ranges` | Horizontal error bars and estimates on ordered categories | [Text](test/Axiotypic.Plot.Tests/ExpectedText/ranges.txt) |
| `BandWithAMissingBound` | `band` | A line over two parts of a translucent band | [Text](test/Axiotypic.Plot.Tests/ExpectedText/band.txt) |
| `UncertaintyBand` | `uncertainty` | Mean estimates with pointwise confidence limits | [Text](test/Axiotypic.Plot.Tests/ExpectedText/uncertainty.txt) |
| `FilledArea` | `area` | A curve that crosses the baseline twice | [Text](test/Axiotypic.Plot.Tests/ExpectedText/area.txt) |
| `IndependentPanels` | `grid` | Different units, a blank cell and repeated layer keys | [Text](test/Axiotypic.Plot.Tests/ExpectedText/grid.txt) |
| `SharedPanels` | `sharedGrid` | Common axes and one legend for two sensors | [Text](test/Axiotypic.Plot.Tests/ExpectedText/shared-grid.txt) |
| `ColoredPoints` | `coloredPoints` | Points colored by a number, with one missing and one above the limits | [Text](test/Axiotypic.Plot.Tests/ExpectedText/colored-points.txt) |
| `HeatMap` | `heatMap` | Cells colored around zero with their numbers, and lines in the cell without one | [Text](test/Axiotypic.Plot.Tests/ExpectedText/heat-map.txt) |
| `SharedColors` | `sharedColors` | One color bar for two panels, where equal numbers have equal colors | [Text](test/Axiotypic.Plot.Tests/ExpectedText/shared-colors.txt) |
| `DecimalSecondsAndLargeIntegers` | `precise`, `readPositions` | Map page positions back to neighbors at 2⁵³ on a reversed axis and to a decimal midpoint | [Text](test/Axiotypic.Plot.Tests/ExpectedText/precise.txt) |
| `MaskAndOption` | `gap` | A missing row leaves two points with no line between them | [Text](test/Axiotypic.Plot.Tests/ExpectedText/gap.txt) |
| `RecordSelectorsKeepOnlyCompletePairs` | `records` | Missing coordinates in different rows leave only rows 0 and 3 | [Text](test/Axiotypic.Plot.Tests/ExpectedText/records.txt) |
| `NoCompleteRows` | `empty` | A null and an absent value option give no limits | [Text](test/Axiotypic.Plot.Tests/ExpectedText/empty.txt) |
| `MeasuredLimits` | `measured` | Set titles and limits with F# units in either order | [Text](test/Axiotypic.Plot.Tests/ExpectedText/measured.txt) |
| `FrameAndTensor` | `frame` | A named frame column and a strided tensor | [Text](test/Axiotypic.Plot.Tests/ExpectedText/frame.txt) |
| `StepLine` | `step` | Stock levels that change at the end of each interval | [Text](test/Axiotypic.Plot.Tests/ExpectedText/step.txt) |
| `StyledLines` | `styled` | A thin, translucent simulation and a heavier observed line | [Text](test/Axiotypic.Plot.Tests/ExpectedText/styled.txt) |
| `MarkersAndDashes` | `marked` | A plan and its measurements, told apart without color | [Text](test/Axiotypic.Plot.Tests/ExpectedText/marked.txt) |
| `LabeledPoints` | `labeledPoints` | Twelve chemical elements, each with its symbol above its point and an arrow to it | [Text](test/Axiotypic.Plot.Tests/ExpectedText/labeled-points.txt) |
| `SharedLegend` | `shared` | A dark page with bars and points that share a legend | [Text](test/Axiotypic.Plot.Tests/ExpectedText/shared.txt) |

Two more samples fit their models with the categorical and regression libraries. The
[model figure tests](test/Axiotypic.Plot.Tests/ModelFigureTests.cs) check the numbers that they draw within a tolerance,
and compare the C# and [F# figures](test/Axiotypic.Plot.FSharp.Tests/ModelGallery.fs) byte for byte. The
[references](../numerics/test/Axiotypic.Statistics.Categorical.Tests/README.md#figures-of-residuals-and-dose-curves) come
from the margins of each table and from a separate solution of the score equations.

The gallery also checks where each language refuses an input. Unequal column lengths fail at construction.
For text on a linear axis, an infinite value and a page too small for both axes, the tests compare the diagnostic
codes and locations from C# `TryPrepare` and `TryLayout` with the F# `Result` errors.

[Margin tests](test/Axiotypic.Plot.Tests/MarginTests.cs) check the limits on each kind of axis. They also check that a
margin of zero and fixed limits give the same SVG bytes as before margins were added.

[Contour tests](test/Axiotypic.Plot.Tests/ContourTests.cs) check where the lines of equal value go and how they join.
[Layer tests](test/Axiotypic.Plot.Tests/ContourLayerTests.cs) check how a figure draws and describes them.
[Label tests](test/Axiotypic.Plot.Tests/ContourLabelTests.cs) check the levels on the lines and the gaps around them.

[Text tests](test/Axiotypic.Plot.Tests/TextTests.cs) check where a label goes around its position and when layout refuses
it. [Overlap tests](test/Axiotypic.Plot.Tests/TextOverlapTests.cs) check which labels get a warning and in what order.

[Surface tests](test/Axiotypic.Plot.Tests/SurfaceTests.cs) compare the painted surface with a direct search along the
line of sight. [Panel tests](test/Axiotypic.Plot.Tests/SurfacePanelTests.cs) check its table and text.
[Layout tests](test/Axiotypic.Plot.Tests/SurfaceLayoutTests.cs) check that no labels touch at any whole turn.

[Count axis tests](test/Axiotypic.Plot.Tests/CountAxisTests.cs) check which axes have whole-number ticks.
[Minor tick tests](test/Axiotypic.Plot.Tests/MinorTickTests.cs) check the spacing, conflicts with major ticks and each
choice of grid lines. [Equal unit tests](test/Axiotypic.Plot.Tests/EqualUnitsTests.cs) compare the length of one unit on
both axes, in single panels and on shared axes. [View tests](test/Axiotypic.Plot.Tests/ViewStateTests.cs) select, pan
and zoom with a sequence of positions and keys. They compare the rows, ranges and tables of two views, and compare C#
with the F# function `viewSteps`. [Separator tests](test/Axiotypic.Plot.Tests/HistogramSeparatorTests.cs) read the
pixels at the edges of the bins.

[Color scale tests](test/Axiotypic.Plot.Tests/ColorScaleTests.cs) check the numbers, the limits and what panels must
agree on. [Color bar tests](test/Axiotypic.Plot.Tests/ColorBarTests.cs) read the colors of points and of the bar from
the pixels. [Heat map tests](test/Axiotypic.Plot.Tests/HeatMapTests.cs) compare the cells with the published stops of
the scale, the ticks of the bar with the cells, and a missing cell with its key.

[Violin tests](test/Axiotypic.Plot.Tests/ViolinTests.cs) check the area or width of each shape, its outline against the
density, and that no shape goes beyond its limits.

[Label tests](test/Axiotypic.Plot.Tests/LabelTests.cs) check the SVG bytes against a fixed digest, exercise a declined
script and check the source range of each replacement. [Interval tests](test/Axiotypic.Plot.Tests/IntervalTests.cs)
check inverse positions, colors and the source rows behind counts. The
[F# unit tests](test/Axiotypic.Plot.FSharp.Tests/MeasuredPlotTests.fs) compile examples with incompatible limits and
require the compiler to reject them.

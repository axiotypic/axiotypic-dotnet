# A plotting library for Axiotypic

**Accepted on 22 December 2026.** Start a `plot/` family, with packages and namespaces named
`Axiotypic.Plot`, for statistical graphics and application charts. Give C# and F# callers one
immutable figure model, with idiomatic ways to construct it in each language. Calculate statistics
once in .NET. Render the figure as SVG first. A bitmap in memory and a PNG stream follow from the
same recorded picture in the next increment.

[Drawing and Typography](drawing-typography-plan.md) are independent libraries. Plot supplies
the first use cases and consumes their public APIs.

**All Plot packages must be fully managed .NET.** A package and its transitive dependencies
contribute only managed assemblies and data. Nothing beyond the .NET shared framework ships or needs
installing. The rule does not preclude the native components inside the .NET runtime, so the
framework's `ZLibStream` is in scope for PNG. No package-supplied native libraries, platform
graphics calls, browser processes or system font services. The same assemblies run as ordinary IL in
a Blazor WebAssembly app, with no workload or native relink. The [reasons and measurements](drawing-typography-plan.md#reconsidered-in-december-2026)
are recorded with the dependency boundary. A Windows application that already uses
WinUI can consume a prepared figure and bind it to Chart. The application owns that integration.

Start with two figures that make different demands on the design.

* **Three observations and a fit.** Plot `x = [0, 1, 10]` against `y = [10, −7, 22]`. Add a least
  squares line. With the x domain fixed at [0, 10], the middle observation must sit one tenth of the
  way across the plot. A renderer that spaces categories equally would misrepresent both the data and
  the slope.
* **Counts by stage.** The stages are ordered 40, 10, 70 and the responses are 70, 40, 70. Show three
  bars of heights 1, 0, 2, in that order. Give them meaningful labels, show the counts in a table and
  update one response. This is a good first native chart. It tests ordering, empty categories, labels,
  source identity and how the view updates.

Run both examples through both language APIs. Make a histogram with unequal bin widths the next test.
It looks like the second example but needs the first example's continuous x scale.

| Read next | Question |
| --- | --- |
| [C# and F# API](plotting-api.md) | How do I create, compose, inspect and reuse a plot? |
| [Numerical and rendering design](plotting-rendering.md) | Who owns the data, statistics, scales, geometry, fonts and events? |
| [Managed drawing](plotting-rendering.md#managed-drawing) | How do we draw paths and text without a native graphics stack? |
| [Bitmap and vector export](plotting-rendering.md#bitmap-and-vector-export) | How large is a dense plot as SVG or PNG? |
| [WinUI integration](plotting-rendering.md#winui-integration) | Which figures can safely use the native control? |
| [Parallel workstreams](#parallel-workstreams) | What can start now, what must agree and what ships together? |
| [Critical path and estimates](#critical-path-and-estimates) | What decides the date, and how long might it take? |
| [Implementation plan](plotting-implementation-plan.md) | Which pull requests deliver this, in what order, and what must each one show? |

## Check the inputs today

The [C# file-based app](plotting-reference.cs) and [F# script](plotting-reference.fsx) use today's
Numerics APIs. They check the inputs to a future renderer. The
[bitmap reference](plotting-bitmap-reference.cs) draws directly into RGBA rows, writes PNG with the
framework's zlib stream and compares byte counts with a compact SVG path, raw and gzip-compressed.
None needs a chart package or a window.
From the repository root with the SDK in [global.json](../global.json), run

```shell
dotnet build Axiotypic.slnx --configuration Release
dotnet run --file docs/plotting-reference.cs
dotnet fsi --warnaserror+ --exec docs/plotting-reference.fsx
dotnet run --file docs/plotting-bitmap-reference.cs
```

| Check | Expected result | Why it matters |
| --- | --- | --- |
| Fit using integer x and double y | Intercept 1, slope 2, endpoints (0, 1) and (10, 21) | The residuals 9, −10, 1 sum to zero and their dot product with x is zero. The fit differs from joining the observations. |
| Linear projection | x = 1 at 30 of 300 logical units | A category axis fails this test. Measure from the plot edge after layout. |
| Linear quartiles of y | 1.5, 10, 16 | The C# input has padding between samples. The F# input is a series. |
| Category counts | 1, 0, 2 | The codebook supplies the domain, including the unused level. |
| Adjacent integers above the exact double limit, C# | 2⁵³ and 2⁵³ + 1 have the same double representation | Subtract the origin before projection. |
| Measured decimal seconds, F# | Mean 1.00000000000000005 s | Both inputs would round to 1 as doubles. Keep exact data for labels and calculation. |

## Lessons from the reference libraries

### Matplotlib

The [explicit API](https://matplotlib.org/stable/users/explain/quick_start.html) gives a figure
responsibility for the page, an Axes for a plotting region and an Axis for one dimension. Artists
include lines, text and the decorations around them. This supports iterative scientific work and very
fine control. Use `Figure`, `Panel` and `Axis` to make the levels distinct. A one-call plot should
also return a value that can be extended. Avoid a global current figure, mutable artist tree and
process-wide defaults.

The hardest parts to reproduce are the
[coordinate transforms](https://matplotlib.org/stable/users/explain/artists/transforms_tutorial.html),
[tick placement and formatting](https://matplotlib.org/stable/api/ticker_api.html) and
[layout](https://matplotlib.org/stable/users/explain/axes/constrainedlayout_guide.html).
A threshold line spans the panel but its height is a data value. An annotation can follow a point
while keeping an offset in screen units. Support these cases before accepting arbitrary drawing hooks.
Separate file and display [backends](https://matplotlib.org/stable/users/explain/figure/backends.html).
Use the [plot catalog](https://matplotlib.org/stable/plot_types/index.html) to plan statistical,
matrix and field plots.

### Plotly

[Express](https://plotly.com/python/plotly-express/) builds the same
[graph objects](https://plotly.com/python/graph-objects/) that advanced callers use. Keep the short
path for columns, colors, grouping and [facets](https://plotly.com/python/facet-plots/).
Let a caller start with a scatter plot, add a fit, then put it beside a residual plot without starting
again. Make wide input an explicit choice of y columns and long input an explicit group column.
Avoid guessing from the number of numeric columns.

Plotly's [data, layout and frames](https://plotly.com/python/figure-structure/) make a useful exchange
model. Its [events](https://plotly.com/javascript/plotlyjs-events/) make selection and linked views
practical. Keep row identity and view state separate from the data. A rendered point index changes
under filtering. [Histogram counts](https://plotly.com/python/histograms/) can be computed in the
browser. Our table, SVG, bitmap, native adapter and any eventual browser adapter must consume identical
precomputed counts. Defer a public wire format and JavaScript runtime.

### Swift Charts

[Marks and scales](https://developer.apple.com/videos/play/wwdc2022/10137/) give a small vocabulary
for a large range of charts. A rule, points and a band can share one x scale. A fixed color is a
style, while color mapped to a variable generates a scale and guide. Keep this distinction, named
values for accessibility and a queryable mapping between values and positions. Compose layers in
ordinary C# and F# expressions.

Borrow [selection bindings and scrolling](https://developer.apple.com/videos/play/wwdc2023/10037/)
for hosts and [vectorized and function plots](https://developer.apple.com/videos/play/wwdc2024/10155/)
for the execution model. One layer can describe a million positions. One function can supply a curve.
Avoid creating an object or UI element per sample. Swift Charts is a design reference here. An Apple
host would need a separate interop and deployment proposal.

### WinUI Chart

Microsoft's [Chart guide](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/chart)
describes an experimental Cartesian control with line, area and bar series, shared axes, markers,
labels, palettes and observable data. The control can own native layout and theming for suitable
figures. Its x slot accepts categories or dates, even when the category codes are numbers. An area
can turn missing values into zero. Treat support as a property of the entire requested figure.
[Check the mapping](plotting-rendering.md#winui-integration) before touching a control.

### What to build and what to reuse

Reuse Numerics for statistical and tensor operations. Use [Typography](typography.md) to measure
the actual labels and [Drawing](drawing.md) to record a picture and export it. Keep domains,
guides, layer order, tick selection, accessibility summaries and data queries with Plot.
See the [managed package review](drawing-typography-plan.md#managed-package-review) for the
drawing and font decisions. [Plotly.NET](https://plotly.net/) remains a useful language API
reference. A host can translate prepared data without a new dependency in Plot.

Ship SVG first and add bitmap output in the next increment. The first release writes labels as glyph
outlines, so a figure looks the same in every viewer and in the later PNG. Use SVG for scalable
figures and PNG for dense plots at a known display or print size. In a [size comparison](plotting-rendering.md#bitmap-and-vector-export)
the smaller format changed with point count and compression. Let the caller choose once both exist.
Follow with mixed output that rasterizes selected layers within an SVG. Keep a raster prototype
running from the second end-to-end change, so the recorded picture is tested against pixels before
its contract is published.

## Feature priorities

Each column adds to the one before it. The last column lists candidates requiring a use case and
a separate cost review. These are portable capabilities. Native coverage has its own tests.

| Area | First portable release | Next increments | Later candidates |
| --- | --- | --- | --- |
| Inputs | C# and F# arrays, spans, typed series, frame columns, options and masks, measured F# limits | Records, measured projections, temporal axes, grouping and explicit wide input | Live sources with bounded retention and backpressure |
| Composition | One Cartesian panel, layered points, straight lines, rules, category bars and interval rectangles | Area, step, range, ribbon, error bars, text, grouped and stacked bars, shared-scale grids and facets | Insets, secondary axes with explicit transforms, custom coordinates |
| Scales and guides | Linear, category and ordinal positions, fixed domains, axis titles, ticks, light and dark themes, legend, names and descriptions | UTC instants, calendar labels, log, continuous color and size, color bars, manual ticks and annotations | Symmetric log, broken axes, polar and sector marks |
| Statistics | Category counts, explicit-edge histograms, fitted lines from existing regressions | ECDF, box plots and outliers, Q–Q, distribution and function curves, uncertainty bands, residual plots | Density estimation, violin, smoothers and bootstrap displays after numerical review |
| Matrices and models | Rank-one tensor inputs and mixed-type columns | Rank-two heat maps, correlation matrices, dendrograms with matching leaf order | Contour, vector field, posterior diagnostics and prediction displays |
| Hosts and output | SVG stream with outlined labels, a default face for the short path, exact data table and summary, separate experimental native trial | In-memory bitmap and PNG stream, then SVG with selected bitmap layers, optional SVG text elements, PDF, notebook display, pan, zoom, hover, keyboard selection | Linked brushing, streaming, HTML adapter, animation |
| Specialist plots | Reuse points and intervals where possible | Evaluate demand for financial and timeline charts | Maps, networks, 3D surfaces and volume rendering each need a separate design |

## Parallel workstreams

Agree the two input examples, the histogram boundary case, the
[prepared data contract](plotting-rendering.md#what-crosses-each-boundary)
and the [paired calls](plotting-api.md#one-fit-in-two-languages) together. Freeze only a small test
fixture for each boundary. Keep the production types internal until two consumers have exercised them.
The portable layout and a [test-only table emitter](plotting-rendering.md#a-second-consumer-for-tests)
are those two. WinUI Chart is a third, and it accepts only the categorical cases.

| Owner | Can start independently | First hand-off and acceptance test |
| --- | --- | --- |
| **API and composition** | Sketch public signatures and minimal in-memory layer descriptions. Own identifiers and diagnostics. | Supply a dummy prepared panel and a reader for tests. A convenience call and explicit composition agree. |
| **F# and cross-language testing** | Compile the same scenarios against draft signatures. Try arrays, records, optional values, measures and pipelines. | Return a core figure to C# and edit a C# figure in F#. Compare prepared columns, diagnostics and source keys. Review each public change together with the C# owner. |
| **Columns and alignment** | Snapshot series, tensors and frame selections. Test mutation, order, masks and provenance independently. | Deliver labeled columns and one common row selection to statistics and scales. No padding or placeholder reaches a kernel. |
| **Statistical layers** | Start from arrays. Verify counts, uneven bins and regression using the executable examples. | Return ordinary layers, derived tables and provenance to composition. No renderer fits or bins. Propose reusable kernels in Numerics separately. |
| **Scales and layout** | Work against fixed panels and a fake text measurer. Check inverse transforms, domains and tick stability. | Supply projected coordinates, clips and label positions to the picture builder. Check the 30-unit offset and distinct decimal labels. |
| **Typography integration** | Measure the scientific tick set and report label through Typography with the default face. | Test rotated bounds, fallback and missing glyph diagnostics with no installed fonts. |
| **Drawing integration** | Record an unlabeled scatter plot against the Drawing builder. | Compare the fit and bars with the exported SVG. Replay the same pictures through the raster prototype at two scales. Keep the dense plot for the bitmap increment. |
| **Windows host** | Build the stage chart directly against a pinned experimental SDK. Probe dates, gaps, automation and updates. | Bind a prepared panel. Pass the native bar case, decline the irregular fit and missing area, and demonstrate the explicit alternate path. |
| **Accessibility, performance and examples** | Prepare expected tables, descriptions, keyboard scenarios and benchmark inputs. | Run the same cases through both APIs and available hosts. Publish limitations and measured results with each increment. |

The [drawing and typography workstreams](drawing-typography-plan.md#parallel-work) own the
font engine, SVG writer, pixel coverage and compression. Plot exercises those libraries as
a consumer. The data and statistical work can proceed against prepared tables while the other
families develop. A Windows application can exercise the same tables independently.

```mermaid
flowchart LR
    Cases["Shared examples"] --> API["C# and F# calls"]
    Cases --> Columns["Typed columns"]
    Cases --> Metrics["Typography lines"]
    Cases --> Drawing["Drawing picture and exporters"]
    Cases --> Native["WinUI trial"]
    Columns --> Stats["Counts, fit and bins"]
    API --> Prepared["Prepared panels"]
    Stats --> Prepared
    Prepared --> Layout["Scales and layout"]
    Metrics --> Layout
    Layout --> SVG["SVG and table checks"]
    Layout --> Pixels["Pixel buffer and PNG checks"]
    Drawing --> SVG
    Drawing --> Pixels
    Prepared --> Windows["Native binding checks"]
    Native --> Windows
    SVG --> Portable["Portable release"]
    Pixels --> Bitmap["Bitmap increment"]
    Windows --> Trial["Separate Windows preview decision"]
```

### Critical path and estimates

One chain decides when the first figure ships. This table orders the work of all three families.
The workstream tables here, in [Drawing and Typography](drawing-typography-plan.md#parallel-work)
and in [typography delivery](typography-production-plan.md#parallel-delivery) give the detail
behind each stage.

| Stage | Work | Needs | Engineer-weeks |
| --- | --- | --- | ---: |
| 1. Contracts | Coordinate fixture, prepared panel sketch, paired API examples and fixture policy | Nothing | 1–2 |
| 2. Text line | Face reader, forked shaper, Unicode provider, source ranges and a single line with fallback | Stage 1 | 7–14 |
| 3. Picture and SVG | Geometry, paths, picture builder, bounds, rectangular clips and the SVG writer | Stage 1 | 3–5 |
| 4. Text bridge | Glyph outlines recorded in a picture, and the default face package | Stages 2 and 3 | 1–2 |
| 5. Figures | Columns, layers, statistics, scales, ticks, layout, legend, themes, tables, diagnostics and the F# module | Stage 1, then stage 4 for real labels | 8–14 |
| 6. Release | Gallery, package checks, trimmed and AOT clients, the platform matrix and notices | Stages 2 to 5 | 2–4 |
| Next increment | Coverage, strokes, compositing, pixel buffers and PNG | Stage 3 | 4–8 |

Run the [reader trial](typography-shaping-comparison.md#a-reader-trial-before-the-first-change) beside
stage 1. It takes one engineer a week and is not in the table. If it ends with our own reader, add the
2 to 4 weeks estimated for that reader to stage 2.

The figures assume an engineer familiar with the area. The typography figure comes from the
[shaping comparison](typography-shaping-comparison.md#what-we-would-have-to-build) and is the only
one with a prototype behind it. The rest are planning figures with no measurement. Re-estimate
all of them after the first end-to-end change.

* **Three people.** Stages 2, 3 and 5 run side by side. Stage 5 works against a fixed-metric
  measurer until stage 4 lands. The text chain of stages 1, 2, 4 and 6 is the longest at 11 to 22
  weeks, with the figures chain close behind at 11 to 20. Typography decides the date.
* **Two people.** One takes text. The other takes the picture and then the figures. Stages 1, 3, 5 and
  6 are then the longest chain, at 14 to 25 weeks, so the figures decide the date.
* **One person.** Follow stages 1, 3, 2, 4, 5 and 6. That is 22 to 41 weeks, or
  23 to 42 with the reader trial, and gives an unlabeled SVG first.

Moving bitmaps to the next increment takes 4 to 8 weeks out of the first release.

### Integration order

1. **Design review.** Compare the paired calls, a raw table and a recorded picture for both figures.
   Decide the public names, snapshot point and failure behavior. Test the font path and the default
   face before committing to a release scope. Record the Windows SDK separately.
2. **First end-to-end change.** Put the two APIs, typed arrays, one linear scale implementation and a
   single SVG panel together. Draw the irregular observations and fit. Assert the prepared data,
   positions, labels and exact table. Keep the trial API unreleased.
3. **Second end-to-end change.** Render the fit and ordinal bars to SVG. Replay both pictures through
   the raster prototype and compare positions. Bind the bars to native Chart. Add unequal-width bins
   to the SVG output and run the table emitter over every figure.
   Exercise missing values, tensor strides and a resize. Use any discrepancies to refine the contract.
4. **First portable release.** Finish the first release column of the feature table. Require the paired
   gallery, portability checks, benchmark report and [verification criteria](plotting-rendering.md#verification).
   A Windows failure blocks the corresponding adapter capability. It need not block the portable release.
5. **Next releases.** Bitmap and PNG output come first, with the dense scatter case as their
   workload. Time and update support can proceed alongside statistical recipes. Grids need
   shared domain resolution and text measurement. Add interactive selection once inverse transforms
   and provenance agree. Reuse the bitmap renderer for dense layers in SVG. Prioritize further
   script support and compression improvements using the gallery and measurements.

### Decisions to take at the first review

| Decision | Starting choice | Evidence that would change it |
| --- | --- | --- |
| How much should the core depend on Numerics? | Reference it directly for typed series and statistics. | Compare the size and start-up of a trimmed array-only example with a separate Numerics adapter. Split if the cost is substantial and both languages keep the same calls. |
| How should we measure text? | Use the same Typography line for placement and recording. | If labels collide under rotation, compare the transformed ink bounds and revisit tick selection. |
| Can the native control cover a release scenario? | Begin with ordered bars and snapshot replacement. | If empty levels, order, automation or updates fail, narrow the advertised support to the verified cases and keep the experiment separate. |
| Is another public extension point needed? | Compose built-in marks and pass precomputed columns. | Try a box plot, confidence ribbon and dendrogram. Add an extension point only for a demonstrated gap shared by several recipes. |
| Where does the font come from? | Ship one redistributable face in its own package, `Axiotypic.Typography.Fonts.DejaVuSans`. Plot references it, and the calls that take no style use it. [DejaVu Sans](typography.md#a-default-face) is the candidate. | A license review that rules out redistribution. Or a trimmed array-only client in which the embedded face dominates the size. Then move the style-free calls into a separate defaults package. |
| How does SVG carry labels? | As [glyph outlines](drawing.md#svg), with the original string as title and description. | A consumer that needs selectable text and accepts the viewer's own shaping. Add SVG text elements as an option with its limits stated. |
| What happens to a label in a script the text engine declines? | Layout fails with a [typed diagnostic](plotting-api.md#errors-rendering-and-updates) naming the label, its range and the script. No partial figure is written. A caller can opt into a visible replacement. | Demand for figures in those scripts before Typography qualifies them. |
| Fully managed, or a native graphics library? | Fully managed, with the runtime's own native components allowed. | The [recorded triggers](drawing-typography-plan.md#when-to-reconsider-native-libraries), judged separately for shaping and for rasterizing. |

## Packaging and release

Follow the [family layout](../README.md#layout-of-a-family). `Axiotypic.Plot` references
`Axiotypic.Numerics`, `Axiotypic.Drawing`, `Axiotypic.Typography`, `Axiotypic.Drawing.Text` and the
default face package.
`Axiotypic.Plot.FSharp` references Plot. C# callers need no F# runtime. From the next
increment, applications add `Axiotypic.Drawing.Raster` for bitmap and PNG export. The same picture
works with both writers.
A later `Axiotypic.Plot.Measurements` can reference Plot and Measurements.Numerics.
Keep future Bayesian and Learning integrations downstream.

Use `plot/plot.slnf`, `src/`, matching `test/*.Tests/` projects in both languages and optional
`benchmarks/*.Benchmarks/`. Add a `plot/Directory.Build.props` only if the family needs settings of
its own. Include the portable projects in `Axiotypic.slnx`. Inherit `$(LibraryTargetFrameworks)`
(currently `net11.0`), central package versions, XML documentation and the repository's analyzer and AOT
checks.

Every Axiotypic package shares [one version](versioning.md#one-version), and a release publishes them all.
Plot has no version or tag of its own.

* **Until it is ready.** Set `IsPackable` to `false` in each new library, including Typography and Drawing.
  Development can then merge to `main` without shipping.
* **First portable release.** This is the first shared version in which Typography, Drawing and Plot are
  all packable. Make them packable in that order, which follows the dependencies, or together.
* **Public API.** Add the two [API baseline files](../README.md#public-api-baselines) to each C# library
  before it ships, and record its API. An F# library declares its API in signature files.
* **Dependencies without a package.** Modelling, Regression and Bayesian are not published yet. A Plot
  package cannot depend on one until it is.

The [publish workflow](../.github/workflows/publish.yml) packs every packable project in the solution.
Keep the WinUI demonstration in a Windows application outside the published projects
and the portable build. Provide mapping examples for existing hosts. No Plot package references
the Windows App SDK. Apply the [dependency checks](plotting-rendering.md#verification) to every package.

# How Axiotypic.Plot compares with Matplotlib

Plot can draw observations, a fitted line, an uncertainty band and residuals. Its tables show which observations
contributed to each result. Matplotlib also lets authors label an unusual point and put a correlation matrix beside the
fit.

Plot directly supports eight of the 16 entries in Matplotlib's first two [plot groups][catalog]. Callers can build five
more by combining existing layers. One of those five also uses the Statistics library. The three gaps are a
two-dimensional histogram, a plot that groups points in hexagons and a pie chart. The remaining 21 entries cover grids,
fields and 3D. Plot directly supports two of them, lines of equal value and surfaces. The other 19 need capabilities
outside Plot.

## What the counts mean

This review compares the December 29, 2026 checkout at `4c8750e6c` with Matplotlib 3.11.2. It includes features that had
yet to ship at that date, such as `Axis.WithMargin`. It also counts `Mark.Contours` and `Plots.Surface`, which came
later. For the current choices of major ticks, see [numeric ticks](plotting-api.md#numeric-ticks) and [UTC
axes](plotting-api.md#utc-axes). The sources for Axiotypic are the [public Plot API][api], [changes since
release][changes], [F# functions][fsharp], [raster package][raster] and [paired examples][gallery]. For Matplotlib it
uses the [plot catalog][catalog] and the [Axes reference][axes]. The catalog lists common commands. It omits some
everyday tasks, such as adding text and setting ticks.

- **Direct** means a public Plot method draws the defining feature. The table gives limits on the options.
- **Combine** means a caller can make a basic version by arranging layers, reshaping values, doing simple arithmetic
  or using an existing statistic. The caller takes responsibility for those choices.
- **Gap** means the caller needs another calculation, a new way to map data to a visual property, or a different
  coordinate system. Drawing every shape by hand does not count.

| Matplotlib group | Direct | Combine | Gap | Total |
| --- | ---: | ---: | ---: | ---: |
| Pairs of values | 4 | 3 | 0 | 7 |
| Statistical distributions | 4 | 2 | 3 | 9 |
| Gridded data | 1 | 0 | 6 | 7 |
| Irregular grids | 0 | 0 | 4 | 4 |
| 3D and volumes | 1 | 0 | 9 | 10 |
| **Total** | **10** | **5** | **22** | **37** |

Each entry counts once, including separate 2D and 3D versions of a command. These counts say little about how often
people can finish a figure. The ability to label a point or bar matters across many charts. Ten 3D commands may
make no difference to a team that produces regression reports.

## What a caller can draw

A layer is one set of shapes in a panel. For example, points and a fitted line are two layers. The
[Plot guide][guide] shows how to combine them in C# and F#.

| Matplotlib | Match | How to do it in Plot and where the result differs |
| --- | --- | --- |
| `plot` | Direct | `Plots.Line` joins rows in order and leaves gaps at missing pairs. Add a point layer to show markers too. |
| `scatter` | Direct | `Plots.Points` draws pairs. Matplotlib can also read marker areas and colors from two more columns in [one call][scatter]. Plot takes [color values][color-values] in a second call. It sets one marker size per layer and assigns marker shapes by series. |
| `bar` | Direct | `Plots.Bars` draws vertical category bars. `BarLayout` groups or stacks series. Matplotlib also supports numeric positions, variable widths, per-bar baselines and horizontal bars. |
| `stem` | Combine | Draw uncapped `RangeY` intervals from zero to the values, points at the values and a zero rule. For negatives, put the value at the lower end. |
| `fill_between` | Direct | `Mark.Area` fills to a baseline. `Mark.Band` takes ordered bounds at increasing positions. Matplotlib can [fill selected regions][fill] and interpolate where curves cross. |
| `stackplot` | Combine | For nonnegative series, keep a running total at each x position. Fill between the total before and after adding each series. Plot stacks bars automatically. |
| `stairs` | Combine | For heights 1 and 4 between edges 0, 1 and 4, pass heights 1, 4, 4 to `Mark.Step` with `StepPosition.End`. Add two end ranges to zero. [Matplotlib][stairs] takes the original edges and heights. |
| `hist` | Direct | `Plots.Histogram` takes explicit edges. The prepared table gives counts and densities. [Matplotlib][hist] also accepts bin rules and weights and can calculate cumulative counts. |
| `boxplot` | Direct | `Plots.BoxPlot` draws vertical boxes by group, with whiskers and outliers. [Matplotlib][box] offers horizontal boxes, notches and a choice of whisker rules. |
| `errorbar` | Direct | `Mark.RangeX` and `Mark.RangeY` take endpoints and optional caps. Add points for estimates. [Matplotlib][errors] takes distances from estimates and also handles one-sided limits. |
| `violinplot` | Combine | Estimate a [density curve][density], scale the heights, then fill between their negatives and positives with `Mark.Band`. This draws a horizontal violin. Choose the smoothing and width explicitly before comparing shapes with [Matplotlib][violin]. |
| `eventplot` | Combine | Draw one short uncapped vertical range per event. Choose a row center and a length for each group. |
| `hist2d`, `hexbin` | Gap | Group points into rectangular or hexagonal cells and map the count or another statistic to color. Transparent points cannot report a count per cell. |
| `pie` | Gap | Plot has no sector mark or angular axis. |
| `ecdf` | Direct | `Plots.Ecdf` draws the fraction at or below each distinct observation. [Matplotlib][ecdf] also draws weighted and complementary curves. [Statistics][shape] can calculate weighted probabilities for a custom step plot. |

### Grids, fields and 3D

`Mark.Contours` [draws the lines][contours] of `contour` from a grid or a function. It labels them with their levels, as
`clabel` does, but the text stays level. All levels share one color. `Plots.Surface` [draws the surface][surface] of
`plot_surface` in one color, with no other layer in its box. Plot has nothing for the rest of this group.

| Matplotlib | What Plot would need |
| --- | --- |
| `imshow`, `pcolormesh` | A matrix or mesh layer with cell positions, missing cells and a scale that maps values to colors. A bitmap export renders a finished figure. It cannot take an image as a data layer. |
| `contourf` | Fill the regions between levels, with a scale that maps values to colors. |
| `barbs`, `quiver`, `streamplot` | Draw vectors with direction and magnitude or trace paths through a field. |
| `triplot`, `tripcolor`, `tricontour`, `tricontourf` | Build or accept a triangular mesh and use its connectivity. Plot can draw edges the caller already knows. [Matplotlib][tri] can find the triangles from points alone. |
| 3D `plot`, `scatter`, `bar3d`, `stem`, `fill_between`, `quiver` | Project three coordinates onto a page and handle the viewing angle and depth. |
| 3D `plot_trisurf`, `plot_wireframe`, `voxels` | Represent triangular meshes, lines alone or occupied cells in space and decide what is visible from the chosen view. |

## What the same data showed

The [gallery tests][tests] compare the C# and F# figures. For the checks below, we also used Matplotlib 3.11.2
and NumPy 2.6.0 from the [locked environment][lock], with the Agg renderer and bundled fonts. We compared numbers,
row membership and coordinates. We did not measure speed or score appearance.

### Unequal bins and an observation on the last edge

Use observations `[0, 1, 1, 2, 4]` and edges `[0, 1, 4]`. Plot and [Matplotlib][hist] both count one observation in
the first bin and four in the second. Both include 4 in the last bin. The second bin is three units wide. Its height
must be 4/15 for its area to be 4/5 of the total.

| What the caller reads | Plot | Matplotlib |
| --- | --- | --- |
| Heights | `ExactValues("density")` gives `0.2` and `4/15` | `ax.hist(x, bins=edges, density=True)` returns heights of 0.2 and about 0.266667, the edges and the drawn objects |
| Original rows, numbered from zero | `SourceRows` gives `[0]` and `[1, 2, 3, 4]` | The caller must keep or reconstruct the membership separately |

The difference matters when a reader asks which records make up a bar. Plot also distinguishes missing observations
from values below or above all the bins. See the [histogram example][histogram-example].

**Automatic bin counts differ.** On `[2, 3, 4, 5, 14]`, [`SampleShape.BinEdges`][shape] chose 13 bins of
width one, centered on the integers 2 through 14. Matplotlib chose 10 bins by default and 5 with `bins="auto"`.
To compare two distributions across libraries, give both the same edges.

### Two distinct observations at one screen position

The [precision example][precision] plots 2⁵³ and 2⁵³ + 1 against decimal values 1 and 1.0000000000000001.
At 2⁵³ the spacing between successive 64-bit floating-point numbers reaches two. Converting both integers to that
format rounds them to the same number. The two decimal values also round to the same number.

| Check | Plot | Matplotlib |
| --- | --- | --- |
| Original values | The line kept both typed pairs through preparation. This layer has no public table. | The line kept both pairs as original data. |
| Positions with a reversed x-axis | `PlotScale.ToPosition` gave x positions of about 565 and 178 in page units. The y positions also differed. | The line path contained the same pair twice. Both points landed at the same display position. |

To reproduce the Matplotlib check, use Python integers and `decimal.Decimal` values built from strings. Compare
`line.get_xdata()` with `line.get_xydata()` after `ax.plot`. Subtracting the first value in each column before
conversion and rescaling the differences to 0 and 1 separated the points. Label the offsets with their units.
Plot's [linear scale][scale] preserves these differences in this example. Finite page resolution can still make points
coincide. Logarithms and square roots use double precision.

### Other checks

| Input | What agreed | What the caller must know |
| --- | --- | --- |
| [Tied observations][ecdf-example] `[4, 1, 2, 2, 4, 4]` | The cumulative shares at 1, 2 and 4 were 1/6, 1/2 and 1. | Plot groups ties and lists the source rows at each jump. Matplotlib keeps duplicate positions by default. |
| [Waits by route][box-example] | The medians were 4 and 6. Both marked 14 as the only outlier. | Plot identifies the outlier as row 8 of the original interleaved data. Matplotlib received the two groups separately. |
| [Ordered counts][count-example] | Stage order 40, 10, 70 gave heights 1, 0, 2. | Plot kept the unused category from the series. In Python we counted each declared level before calling `bar`. |
| [Stock levels][step-example] | The first level stayed at 8 until hour 2. | Use `StepPosition.End` and `step(where="post")`. The Matplotlib default changes at the earlier position. |
| Estimate 4 with limits 2 and 7 | Both drew endpoints at 2 and 7. | Give Plot the endpoints. Give Matplotlib the distances `yerr=[[2], [3]]`. |

We also drew the five combinations above in C# and read each resulting SVG as XML. All five layouts returned no
diagnostics. We rendered the corresponding Matplotlib commands. These checks establish that the examples draw.
They do not establish identical defaults, statistical estimates or behavior on every input.

## Making a complete figure

| Task | Axiotypic.Plot | Matplotlib |
| --- | --- | --- |
| Change one series | A figure is immutable. Replace a layer by key and keep the original figure. | Edit the [objects in the figure][artists], such as a line, its data or its style. |
| Read data | Typed columns from arrays, series, records, frames and one-dimensional tensors. F# can [check the units of limits][units] at compile time. | Array inputs, named data through `data=`, unit conversion and direct support for two-dimensional arrays in image and mesh commands. |
| Handle missing values | A missing coordinate removes a pair and breaks a line. Several statistics reject missing rows unless the caller selects `MissingValues.Omit`. Tables record omissions. | Masks and NaNs can break lines. Rules vary by command. For example, [`ecdf`][ecdf] rejects both and accepts infinities. Plot rejects infinite readings. |
| Choose a scale | Linear, category, UTC, base-10 log and square root. Set limits, reverse direction or adjust the automatic margin. | [Scales][scales] include configurable logs, symmetric log, log odds and custom functions. A function and its inverse can give a square-root scale. [Date labels][dates] can use a chosen time zone. |
| Help the reader locate a value | Automatic ticks respond to space and culture. Category labels come from the data. Rules mark thresholds. | Set major and minor [tick locations and formats][ticks], grid lines, axis aspect, additional axes and tick label rotation. |
| Label a point or bar | Figure and axis titles, series names and a figure description. A layer title is a legend entry. The caller must add other labels with a separate tool such as [Drawing][drawing]. | [Annotations][annotations] can follow a data point, keep a fixed offset on the page and draw an arrow. `bar_label` labels bars. [Mathtext][math] lays out formulas. |
| Compare panels | Equal cells, blanks, independent axes or sharing by row, column or grid, and a shared legend. | [Layouts][layouts] can also span cells, nest panels and use unequal widths. [Constrained layout][constrained] allows space for legends and color bars. |
| Distinguish series | Light and dark themes, layer color, opacity and selected line widths. Six automatic combinations of shapes, dashes and patterns. Layout can warn about indistinguishable series. | Choose markers, colors, dashes, hatching, legend positions and reusable [style sheets][styles]. |
| Show a third variable | Color points by a number, with a [color bar][color-values] for a panel or a grid. Split the observations across layers for a few groups. No numeric scale for size. | Map numbers to color using a [normalization rule][norms], show the scale with a [color bar][colorbars] and vary the area of each point. |
| Change the coordinate system | Cartesian panels. `PlotScale` maps numeric values and instants to and from page positions. | [Transforms][transforms] can mix data and page coordinates. [Projections][projections] include polar and several geographic views. |
| Explain a figure in text | `Prepare` supplies a summary. SVG includes a title and description. The caller can override the description. [Content][content] can embed the figure in a report. | The [SVG writer][svg] accepts a title and description as metadata. The author supplies the explanation. |
| Export for print or screen | SVG with outlined labels. [Plot.Raster][raster] adds pixels and PNG from the same layout, subject to size and work limits. It can also draw chosen layers as images inside SVG. | [File writers][backends] include PNG, SVG, PDF and PostScript. A dense layer can be [rasterized][mixed] inside a vector file so text stays sharp. |
| Explore a figure | A host application can use the scales and replace layers. Plot supplies no navigation window, mouse events or animation loop. | [Interactive windows][interactive] support pan, zoom and input events. [Widgets][widgets] and [animation][animation] support changing the view or the data. |

One concrete test used the [fitted line example][fit]. We passed the three residuals, 9, −10 and 1, to Matplotlib
as point colors, set three marker areas, added a color bar and labeled the middle point. Plot can color the points by
the same numbers and add a [color bar][color-values]. All points of a layer have one size.

## What the catalog misses about statistical work

Matplotlib can draw the shapes in the following examples. Its [Axes methods][axes] generally expect the caller
or a statistical library to supply the results. These comparisons concern Matplotlib itself. They exclude Python
packages such as SciPy, Seaborn and ArviZ.

- **Fit and check a model.** `Mark.FittedLine` uses an existing regression. `Plots.Residuals` takes a least-squares
  result or paired values and adds a zero line. `Plots.QqPlot` compares sorted observations with a distribution's
  theoretical quantiles. Its [table][qq] preserves the original row for each observation, including ties.
- **Say what a band means.** Both libraries can shade between supplied limits. Plot's [interval record][interval]
  also says whether the limits concern a mean, a prediction or a posterior quantity. It records the level and whether
  it applies to each position separately or to all positions together. The caller computes the bounds in either case.
- **Carry model results into figures.** The separate [Bayesian library][bayes] draws chain traces, rank checks,
  forest plots, predictive checks and score comparisons. [Causal.Plot][causal] plots effect estimates and draws graph
  diagrams with Drawing. The [draft explanation project][shap] draws contribution waterfalls and distributions.
  These are separate from the core count. The draft project does not produce a package.

## Where to invest

The [plotting plan][plan] covers statistical graphics and application charts. If the main output is a report,
these two examples would test improvements that apply to many plots. We have no usage data to rank demand.

1. **Label the largest absolute residual.** Give a label a data position and an offset in page units. Make the label
   follow the point when the page changes size. Allow text in the margin and report a label that leaves the page.
   The [implementation plan](plotting-feature-plan.md) pairs this example with controls for ticks and grid lines.
2. **Compare two matrices on one color scale.** Reuse the [scale and color bar for points][color-values] for a heat map.
   In two panels with different ranges, the same value should have the same color. A missing cell should look different
   from zero. A reader should be able to recover the row, column and value from the prepared table. The same design can
   support counts in two-dimensional bins.

If authors need to compare a large main panel with small diagnostics, unequal panels and a shared color bar matter next.
For dense printed figures, try a [bitmap layer inside SVG][bitmap-layers] and test the need for PDF. If users mostly
explore live data, test pan, zoom and selection in a host application first. A request for those features changes the
order more than another count of chart types would.

[api]: ../plot/src/Axiotypic.Plot/PublicAPI.Shipped.txt
[changes]: ../plot/src/Axiotypic.Plot/PublicAPI.Unshipped.txt
[guide]: ../plot/src/Axiotypic.Plot/README.md
[fsharp]: ../plot/src/Axiotypic.Plot.FSharp/README.md
[units]: ../plot/src/Axiotypic.Plot.FSharp/README.md#check-the-units-of-the-limits
[raster]: ../plot/src/Axiotypic.Plot.Raster/README.md
[bitmap-layers]: ../plot/samples/BitmapLayers/README.md
[scale]: ../plot/src/Axiotypic.Plot/PlotScale.cs
[interval]: ../plot/src/Axiotypic.Plot/README.md#label-an-uncertainty-band
[content]: ../plot/src/Axiotypic.Plot/README.md#put-a-figure-in-a-page
[drawing]: ../drawing/src/Axiotypic.Drawing/README.md
[shape]: ../numerics/src/Axiotypic.Statistics/README.md#shape-of-a-sample
[density]: ../numerics/src/Axiotypic.Statistics/README.md#density-curves
[gallery]: ../plot/README.md
[tests]: ../plot/test/Axiotypic.Plot.Tests/GalleryTests.cs
[histogram-example]: ../plot/samples/Histogram/
[precision]: ../plot/samples/DecimalSecondsAndLargeIntegers/
[contours]: ../plot/src/Axiotypic.Plot/README.md#draw-lines-of-equal-value
[surface]: ../plot/src/Axiotypic.Plot/README.md#draw-a-surface
[ecdf-example]: ../plot/samples/Ecdf/
[box-example]: ../plot/samples/BoxPlots/
[count-example]: ../plot/samples/OrderedCounts/
[step-example]: ../plot/samples/StepLine/
[fit]: ../plot/samples/FittedLine/
[qq]: ../plot/test/Axiotypic.Plot.Tests/ExpectedText/quantiles.txt
[bayes]: ../bayesian/src/Axiotypic.Statistics.Bayesian.Plot/README.md
[causal]: ../causal/src/Axiotypic.Causal.Plot/README.md
[shap]: ../learning/src/Axiotypic.MachineLearning.Explainability.Plot/README.md
[lock]: ../bayesian/arviz-export/uv.lock
[plan]: plotting-plan.md#feature-priorities
[catalog]: https://matplotlib.org/3.11.2/plot_types/index.html
[axes]: https://matplotlib.org/stable/api/axes_api.html
[artists]: https://matplotlib.org/stable/users/explain/quick_start.html
[scatter]: https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.scatter.html
[fill]: https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.fill_between.html
[stairs]: https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.stairs.html
[hist]: https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.hist.html
[box]: https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.boxplot.html
[errors]: https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.errorbar.html
[violin]: https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.violinplot.html
[ecdf]: https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.ecdf.html
[tri]: https://matplotlib.org/stable/api/_as_gen/matplotlib.axes.Axes.triplot.html
[scales]: https://matplotlib.org/stable/api/scale_api.html
[dates]: https://matplotlib.org/stable/api/dates_api.html
[ticks]: https://matplotlib.org/stable/api/ticker_api.html
[annotations]: https://matplotlib.org/stable/users/explain/text/annotations.html
[math]: https://matplotlib.org/stable/users/explain/text/mathtext.html
[layouts]: https://matplotlib.org/stable/users/explain/axes/arranging_axes.html
[constrained]: https://matplotlib.org/stable/users/explain/axes/constrainedlayout_guide.html
[styles]: https://matplotlib.org/stable/users/explain/customizing.html
[norms]: https://matplotlib.org/stable/users/explain/colors/colormapnorms.html
[colorbars]: https://matplotlib.org/stable/users/explain/axes/colorbar_placement.html
[color-values]: ../plot/src/Axiotypic.Plot/README.md#color-points-by-a-number
[transforms]: https://matplotlib.org/stable/users/explain/artists/transforms_tutorial.html
[projections]: https://matplotlib.org/stable/api/projections_api.html
[svg]: https://matplotlib.org/stable/api/backend_svg_api.html
[backends]: https://matplotlib.org/stable/users/explain/figure/backends.html
[mixed]: https://matplotlib.org/stable/gallery/misc/rasterization_demo.html
[interactive]: https://matplotlib.org/stable/users/explain/figure/interactive.html
[widgets]: https://matplotlib.org/stable/api/widgets_api.html
[animation]: https://matplotlib.org/stable/users/explain/animations/animations.html

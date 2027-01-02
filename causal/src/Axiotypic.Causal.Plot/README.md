# Draw a causal graph and plot estimates

`Axiotypic.Causal.Plot` turns a [causal graph][graph] into a [Drawing picture][drawing] and a plain text summary. It
also draws [estimates of the same comparison](#plot-the-estimates) in one [figure][figure].

```shell
dotnet add package Axiotypic.Causal.Plot
```

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide][browser] shows how.

[Run the Diagram sample][diagram-sample] in C# or F# to write these views as SVG files.

## Follow a common cause

Suppose interest affects both study time and the result of an exam. We cannot measure interest. Its node has a
dashed outline. The two observed variables have solid outlines.

The trail from study time to the result runs backward along the first arrow. Highlighting makes both arrows thicker
and leaves their tips at the effects. The summary gives the same information in text.

### C#

```csharp
using Axiotypic.Causal;
using Axiotypic.Causal.Plot;
using Axiotypic.Drawing;
using Axiotypic.Plot;

var builder = new DagBuilder();
var interest = builder.Latent("interest");
var study = builder.Observed("study");
var result = builder.Observed("result");
var graph = builder.Arrow(interest, study).Arrow(interest, result).Build();

var layout = DagLayout.Layered(graph).Pin(interest, x: 160, y: 40);
var diagram = CausalPlot.Diagram(graph).WithLayout(layout).WithLabel(study, "Study time");
if (!graph.IsDSeparated(study, result, [], out var trail))
{
    diagram = diagram.Highlight(trail);
}

var view = diagram.Layout(new SizeD(320, 180), Figure.DefaultTextStyle(14));
Console.Write(view.Summary);
using var file = File.Create("interest.svg");
SvgWriter.Write(view.Picture, file);
```

### F\#

```fsharp
open System.IO
open Axiotypic.Causal
open Axiotypic.Causal.Plot
open Axiotypic.Drawing
open Axiotypic.Plot

let builder = DagBuilder()
let interest = builder.Latent "interest"
let study = builder.Observed "study"
let result = builder.Observed "result"
let graph = builder.Arrow(interest, study).Arrow(interest, result).Build()

let layout = DagLayout.Layered(graph).Pin(interest, x = 160., y = 40.)
let diagram = CausalPlot.Diagram(graph).WithLayout(layout).WithLabel(study, "Study time")
let mutable trail: OpenTrail | null = null

let highlighted =
    if graph.IsDSeparated(study, result, [||], &trail) then
        diagram
    else
        diagram.Highlight(nonNull trail)

let view = highlighted.Layout(SizeD(320., 180.), Figure.DefaultTextStyle 14.)
printf "%s" view.Summary

let save () =
    use file = File.Create "interest.svg"
    SvgWriter.Write(view.Picture, file)

save ()
```

Both programs print the same summary.

```text
Variables
interest [latent]
study (Study time) [observed]
result [observed]
Arrows
interest -> study
interest -> result
Highlighted trail
study <- interest -> result
```

The summary includes IDs even when you use other labels. Both `view.ToContent` and `effects.WriteSvg` include the
summary in the SVG, so remove sensitive IDs before sharing it. In summaries, layout errors and effect plot labels,
a backslash appears as `\\`. Control characters, line separators, direction controls and characters forbidden in XML
appear as Unicode escapes, such as `\u000A` for a line feed. The original IDs still key `view.Positions`.

## Compare adjustment with intervention

Prior knowledge affects both the choice of tutoring and the chance of passing. The unadjusted check finds the
open path `tutoring <- prior -> passed`. Adjusting for prior knowledge blocks it. The second outline marks the
variable we adjusted for. The labels inside the other nodes identify the treatment and outcome.

### C\# example

```csharp
var exam = new DagBuilder();
var prior = exam.Observed("prior");
var tutoring = exam.Observed("tutoring");
var passed = exam.Observed("passed");
var dag = exam.Arrow(prior, tutoring).Arrow(prior, passed).Arrow(tutoring, passed).Build();
var question = dag.TotalEffect(tutoring, passed);
var original = CausalPlot.Diagram(dag);
var problem = original.Highlight(question.CheckAdjustment());
var adjusted = original.Highlight(question.CheckAdjustment(prior));
var check = adjusted.CreateAdjustmentView();
var intervention = adjusted.Intervene(tutoring, value: 1);
```

### F\# example

```fsharp
let exam = DagBuilder()
let prior = exam.Observed "prior"
let tutoring = exam.Observed "tutoring"
let passed = exam.Observed "passed"
let dag = exam.Arrow(prior, tutoring).Arrow(prior, passed).Arrow(tutoring, passed).Build()
let question = dag.TotalEffect(tutoring, passed)
let original = CausalPlot.Diagram dag
let problem = original.Highlight(question.CheckAdjustment [||])
let adjusted = original.Highlight(question.CheckAdjustment [| prior |])
let check = adjusted.CreateAdjustmentView()
let intervention = adjusted.Intervene(tutoring, value = 1.)
```

Call `Layout` with the same page size and text style on each diagram. The centers and arrow routes stay fixed.
The adjustment check hides the first arrow of each causal path, here `tutoring -> passed`. The intervention
sets tutoring to 1 and hides the arrows into tutoring, here `prior -> tutoring`. Each picture carries its own
caption. The layout lists the visible `Arrows` and the omitted `HiddenArrows` separately. To see the adjustment
view without a report, use `original.CreateAdjustmentView(question)`.

`Intervene` takes a `double`. Use `InterveneAt` for a category, a date or an integer that a `double` cannot hold exactly.

```csharp
var offered = adjusted.InterveneAt(tutoring, "yes");
var started = adjusted.InterveneAt(tutoring, new DateOnly(2026, 9, 1));
```

```fsharp
let offered = adjusted.InterveneAt(tutoring, "yes")
let started = adjusted.InterveneAt(tutoring, System.DateOnly(2026, 9, 1))
```

The caption writes the value as the labels of an [`OutcomeComparison`][modeling] do, so the diagram and the estimates
agree. Times keep fractions of a second, and the text does not depend on the culture. Special characters are escaped as
in the summary. To show an instant, pass a UTC `DateTime` or a `DateTimeOffset`. A local `DateTime` keeps its clock time
but is labeled as UTC.

The diagram has no data, so it accepts a value that nobody observed. If a category has several spellings, pass
`comparison.Treated` or `comparison.Control` to show the one that the comparison uses. `InterveneAt` rejects a missing
value, a null string and a number that is not finite.

Pass the whole adjustment check to `Highlight` so it has the endpoints and candidate set, even when the check fails. You
can also pass the result of [`CheckOutcome`][modeling]. The second outlines then mark the mapped adjustment predictors
in the model. The summary gives the decision and findings. By default the diagram highlights the first reported open
trail, or the first directed path if there is no open trail. Use `Highlight(report, diagnostic)` to select one finding
from that report. If a check found [no optimal set to test][formula], the summary says that the set is unavailable.

A highlight and a view combine in either order.

- **A new highlight replaces the earlier one.** This includes its path, decision and adjusted variables. The hidden arrows
  and the caption stay. A trail or the report of a mechanism also keeps the treatment and outcome of the diagram.
- **A new view replaces the earlier one.** The diagram shows either an adjustment view or an intervention. The highlight
  stays, unless it is the report of a question that the new view is not about.
- **A report must fit the view.** An intervention accepts a report about the same treatment, and an adjustment view needs
  the same outcome too. `Highlight` throws an `ArgumentException` for any other question.
- **A path can use a hidden arrow.** The summary keeps the entire path and says that it belongs to the original graph. The
  path need not be open once the arrow is gone.

In version 0.27.0 and earlier, highlighting a trail removed the view, and so did a report about another question. To show
either without the view, call `Highlight` on the diagram from before you added the view.

### Update calls from version 0.28.0

After version 0.28.0, `AdjustmentView` is `CreateAdjustmentView`, because each call makes a new diagram and leaves the
original as it was. The arguments, results and exceptions are the same. Update every Axiotypic package that you use to
the same version, rename each call and rebuild your code. Code compiled with an old name fails with the new package.

| Up to 0.28.0, in C# and F# | Now |
| --- | --- |
| `adjusted.AdjustmentView()` | `adjusted.CreateAdjustmentView()` |
| `original.AdjustmentView(question)` | `original.CreateAdjustmentView(question)` |

## Choose the page, the direction and the line breaks

The diagrams above go on a page of a given size. Call `Layout` with only a text style to let the layout choose a
page that fits. The size is then in `view.Picture.Size`. A diagram of a long chain of causes is easier to read
from left to right. Long labels take less width on several lines.

### Choose them in C\#

```csharp
var across = original
    .WithLayout(DagLayout.Layered(dag).WithDirection(DiagramDirection.LeftToRight))
    .WithLabel(tutoring, "Weekly\ntutoring")
    .WithLabel(prior, "Prior attainment in mathematics")
    .WithMaximumLabelWidth(110)
    .Layout(Figure.DefaultTextStyle(14));
```

### Choose them in F\#

```fsharp
let across =
    original
        .WithLayout(DagLayout.Layered(dag).WithDirection DiagramDirection.LeftToRight)
        .WithLabel(tutoring, "Weekly\ntutoring")
        .WithLabel(prior, "Prior attainment in mathematics")
        .WithMaximumLabelWidth(110.)
        .Layout(Figure.DefaultTextStyle 14.)
```

- The chosen page has whole dimensions and includes the pinned nodes. The layout limits how many ways it tries to
  fit nodes between pins, so a smaller page may also work.
- The caption sits above or below the visible nodes and arrows. It keeps its normal size on a page the layout chooses
  and can shrink to fit a page you supply.
- Captions differ between views, so the chosen pages can differ too. To compare views, pass one size to all of them.
- If a page that you give is too small, the error gives a size that works when the layout can find one. If the
  page cannot grow to fit the caption, move distant pins closer together.
- Each line break in a label starts a new line. A carriage return followed by a line feed counts as one break.
  Two consecutive breaks leave an empty line.
- `WithMaximumLabelWidth` wraps lines wider than the given width in page units. It splits those lines at spaces and
  leaves one space between words on the same line. A longer word keeps its full width. The outline is a little wider
  than the text.
- `DiagramNode.Label` keeps the original label. The summary escapes its line breaks, such as `\u000A` for a line feed.
  Neither includes the breaks added by wrapping.

## Place the nodes

- Each variable starts with its ID as the label. Use `WithLabel` to supply another. The diagram measures the glyphs in
  your `TextStyle`, including overhangs. The picture contains their outlines, so readers need no font files. The SVG
  also includes the labels as text in its titles and description.
- Causes go above their effects. A node goes just below its lowest cause, or further down if this makes the arrows
  shorter in total and the page has room. In a diagram from left to right, the layers are columns, and causes go to the
  left of their effects.
- For graphs from outside your program, limit the number of nodes and arrows before drawing. A long arrow needs
  space in memory for each layer it skips. The limit on the search for fewer crossings does not bound that space.
- The layout orders the nodes in each layer to reduce the crossings between arrows. It prefers declaration order where
  this adds no crossing. An arrow that skips a layer can pass between the nodes there. If the layers are too wide
  or have too many arrows for a single search pass, the layout keeps the first order that fits. This can leave
  crossings that another order would avoid.
- `Pin` fixes a center in page units from the top left, in both directions. Free nodes can sit higher or lower than a
  pin in the same row to fit a tall label. The same applies to wide labels in a column. Leave space between the nodes
  in a layer and more space between layers for the arrows. If the pins conflict or the page is too small, `Layout`
  throws an `InvalidOperationException`. Move a pin, enlarge the page or shorten a label.
- Save `view.Positions` to reuse the centers. Pass `DagLayout.Layered(graph).WithPositions(view.Positions)` to
  `WithLayout`. The layout copies the positions and matches IDs exactly, including case. Keep the same direction,
  because these positions rarely suit the layers of the other one. An arrow can bend in other places when you reuse the
  centers.
- The same graph, labels, direction, pins, page and text style give the same centers and routes every time. A new
  version of the library can place free nodes differently. Save the positions if the nodes must stay where they are.
- `view.Nodes` gives the outlines in variable declaration order. Each entry in `view.Arrows` gives the route from the
  lower edge of the cause to the upper edge of the effect, or from the right edge to the left edge in a diagram from
  left to right. Display `view.Summary` alongside the picture.

## Plot the estimates

[Run the Effects sample][effects-sample] in C# or F# to write the estimates as SVG files
with and without the causal graph.

Use the same 200 students and `comparison` as in the [Bayesian example][bayesian]. Fit the [regression][regression] to
that comparison too. Once both fits succeed, pass their summaries to `Effects` in the order you want them to appear.

### Plot in C\#

```csharp
using Axiotypic.Causal.Plot;
using Axiotypic.Causal.Regression;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

var fit = comparison.FitLogistic();
var effects = CausalPlot.Effects(fit.Summary, result.Summary);
using var estimates = File.Create("estimates.svg");
effects.Figure.WriteSvg(estimates);

var style = new TextStyle(DejaVuSans.Regular, 14);
var diagram = CausalPlot.Diagram(plan.Report.Graph).Highlight(plan.Report).Layout(new SizeD(340, 400), style);
using var combined = File.Create("tutoring.svg");
effects.WriteSvg(combined, diagram, new SizeD(840, 400), style);
```

### Plot in F\#

```fsharp
open System.IO
open Axiotypic.Causal.Plot
open Axiotypic.Causal.Regression
open Axiotypic.Drawing
open Axiotypic.Typography
open Axiotypic.Typography.Fonts

let fit = comparison.FitLogistic()
let effects = CausalPlot.Effects(fit.Summary, result.Summary)
let style = TextStyle(DejaVuSans.Regular, 14.)
let diagram = CausalPlot.Diagram(plan.Report.Graph).Highlight(plan.Report).Layout(SizeD(340., 400.), style)

let saveEstimates () =
    use estimates = File.Create "estimates.svg"
    effects.Figure.WriteSvg(estimates)
    use combined = File.Create "tutoring.svg"
    effects.WriteSvg(combined, diagram, SizeD(840., 400.), style)

saveEstimates ()
```

The left panel shows the probability of passing under each intervention, averaged over the same students. Discs show the
probabilities without tutoring and squares those with it. For the regression they are 0.45 and 0.60. The right panel
shows the difference, tutoring minus no tutoring. The estimate of 0.15 means 15 percentage points. The horizontal line at
zero marks no difference.

The regression bar gives a 95% confidence interval. The Bayesian bar gives a 95% credible interval from the posterior
draws of the difference. Each label takes its level from the row. If a row does not record the level, the label leaves
it out and the description says that it is unknown. A point estimate without bounds has no bar. `effects.Rows` keeps the
original control, treated and difference rows for each fit, including the unrounded values and bounds. The plot compares
the target and intervention labels exactly, including case and order. Check that the fits use the same population,
outcome and units, since the labels alone cannot establish that. An empty summary cannot be plotted.

### Plot an estimate from another program

The plot needs only rows, and no estimator. Name the labels and the limits, so that none of them change places. Supply
the control, treated and difference rows in that order.

```csharp
using Axiotypic.Causal;
using Axiotypic.Causal.Plot;

var labels = new EffectLabels { Treated = "tutoring = 1", Control = "tutoring = 0", Target = "All 200 students" };
var published = CausalPlot.Effects([
    new EffectRow(EffectMeasure.ControlProbability, 0.45, labels),
    new EffectRow(EffectMeasure.TreatedProbability, 0.60, labels),
    new EffectRow(EffectMeasure.ProbabilityDifference, 0.15, labels,
        UncertaintyInterval.Confidence(level: 0.9, lower: 0.0291, upper: 0.2709))
]);
```

```fsharp
open Axiotypic.Causal
open Axiotypic.Causal.Plot

let labels =
    EffectLabels(Treated = "tutoring = 1", Control = "tutoring = 0", Target = "All 200 students")

let interval = UncertaintyInterval.Confidence(level = 0.9, lower = 0.0291, upper = 0.2709)

let published =
    CausalPlot.Effects(
        [| EffectRow(EffectMeasure.ControlProbability, 0.45, labels)
           EffectRow(EffectMeasure.TreatedProbability, 0.60, labels)
           EffectRow(EffectMeasure.ProbabilityDifference, 0.15, labels, interval) |]
    )
```

Use `UncertaintyInterval.Credible` for a credible interval. If the source does not give the level, use
`UncertaintyInterval.WithUnknownLevel`. The `EffectRow` constructor that takes the kind and limits as separate arguments
also leaves the level unknown.

### Add your own points to a panel

You can put a panel of the figure in a grid with a shared legend. To add your own points to one of its two series, use
the same key, `control` or `treated`, the same title and the same marker. Without the marker, the figure fails with
`InvalidData`. Earlier versions did not need it. This grid adds a probability of 0.52 for a subgroup with tutoring.

```csharp
using Axiotypic.Plot;

var points = Mark.Points(Column.Copy(["Subgroup"]), Column.Copy([0.52]))
    .WithKey("treated").WithTitle("tutoring = 1").WithMarker(MarkerShape.Square);
var subgroup = Panel.Create(points).WithX(Axis.Category());
var grid = Figure.Grid(1, 2, subgroup, effects.Figure.Panels[0]).WithSharedLegend();
```

```fsharp
open System
open Axiotypic.Plot

let points =
    Mark
        .Points(Column.Copy [| "Subgroup" |], Column.Copy [| 0.52 |])
        .WithKey("treated")
        .WithTitle("tutoring = 1")
        .WithMarker(MarkerShape.Square)

let subgroup = Panel.Create(ReadOnlySpan [| points |]).WithX(Axis.Category())
let grid = Figure.Grid(1, 2, ReadOnlySpan [| subgroup; effects.Figure.Panels[0] |]).WithSharedLegend()
```

Print the title and description of either picture or put its SVG in an HTML page. The diagram keeps its size and
caption. The effect plot uses the default layout of its figure. Printing text draws no new picture.

```csharp
Console.Write(effects);
var html = Axiotypic.Content.HtmlContentWriter.Render(diagram);
```

```fsharp
System.Console.Write(effects)
let html = Axiotypic.Content.HtmlContentWriter.Render(diagram)
```

Use `effects.Summary` for just the description. To draw the two pictures on another surface, call
`effects.Compose(diagram, plotSize, style)`. The size applies to the figure alone. The diagram keeps its own size on the
left. The [F# test program][effects-script] runs both fits and writes both SVGs to a stream.

For a [Gaussian outcome][scores], pass `result.Summary` from `FitGaussian` to `CausalPlot.Effects`. The panels show the
two means and their difference in outcome units, such as exam points. The vertical range follows the means. Use the same
units for all estimates in one plot. Combining mean rows and probability rows raises an argument error.

### Change how a report shows an effect plot

A [formatter][formatters] for `Figure` also applies to an effect plot. It can return any content, such as text or
several blocks. This one puts a note above each figure:

```csharp
using Axiotypic.Content;
using Axiotypic.Plot;

var notes = ContentFormatters.Empty.With<Figure>((figure, inner) => RichContent.Create(
    [new ParagraphBlock("From the tutoring study."), .. inner.GetContent(figure).Blocks]));
var page = HtmlContentWriter.Render(effects, new ContentOptions { Formatters = notes });
```

```fsharp
open Axiotypic.Content
open Axiotypic.Plot

let notes =
    ContentFormatters.Empty.With<Figure>(fun figure inner ->
        let note = ParagraphBlock "From the tutoring study."
        RichContent.Create [| note :> Block; yield! inner.GetContent(figure).Blocks |])

let page = HtmlContentWriter.Render(effects, ContentOptions(Formatters = notes))
```

To treat effect plots differently from other figures, add a formatter for `EffectPlot`. It comes before one for `Figure`,
whatever the order you add them in. This one keeps the original content of the plot:

```csharp
var original = notes.With<EffectPlot>((chart, _) => chart.ToContent(ContentOptions.Default));
```

```fsharp
let original = notes.With<EffectPlot>(fun chart _ -> chart.ToContent ContentOptions.Default)
```

`ContentOptions.Default` has no formatters, the invariant culture and a limit of 20 rows. For another culture or limit,
pass your own options, without a formatter for `Figure`.

[bayesian]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Bayesian/README.md
[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[diagram-sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/samples/Diagram/README.md
[drawing]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing/README.md
[effects-sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/samples/Effects/README.md
[effects-script]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/test/Axiotypic.Causal.Plot.Tests/Effects.fsx
[figure]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md
[formatters]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#describe-a-type-that-you-do-not-own
[formula]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal/README.md#test-for-a-formula
[graph]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal/README.md
[modeling]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Modeling/README.md
[regression]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Regression/README.md
[scores]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Regression/README.md#estimate-a-difference-in-exam-scores

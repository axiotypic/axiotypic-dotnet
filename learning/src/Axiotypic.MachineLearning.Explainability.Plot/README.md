# Plot contributions to a prediction

A model predicts a 70% chance of success for a 12-year-old in group B. Its average prediction across nine reference
rows is 46.67%. How much of the difference comes from age and how much from group?

Use `Axiotypic.MachineLearning.Explainability.Plot` to draw two views of the same explanation. A **waterfall** shows
how the contributions add up for one prediction. A **distribution plot** compares each input's contributions across
all the rows you asked to explain (the queries). Both charts use a completed result and make no further model calls.

Install the package in a C# or F# project. Version 0.27.0 and earlier do not include it.

```shell
dotnet add package Axiotypic.MachineLearning.Explainability.Plot
```

It brings in Axiotypic.Plot and its fonts, but not the Bayesian packages. Code that only calculates contributions can
keep its existing references, and then restores nothing that draws. Give every Axiotypic package in a program the same
version. For a .NET 11 browser app, [set `UseMonoRuntime` to `false`][browser].

Start with the result that describes the predictions you want to plot.

| Result | Method | Input names |
| --- | --- | --- |
| `FormulaShapResult` | `ShapPlot.FromFormula` | [Use the names from the formula](#draw-both-figures-in-c-and-f) |
| `ShapResult` | `ShapPlot.FromDense` | [Supply one name per input](#plot-a-matrix-model-and-combine-small-changes) |

## Read the numbers

### Follow one prediction

![The waterfall starts at 46.67%. Age adds 18.28 percentage points and group adds 5.05 to reach 70%.][waterfall]

Read from top to bottom. Each bar starts where the previous step ended. A positive contribution moves to the right
and a negative one to the left. With the rounded labels here, `46.67 + 18.28 + 5.05 = 70.00`. The levels are
percentages. The changes are **percentage points**, so a change of +5 takes 40% to 45%. That same increase
as a fraction of the starting probability is `5 / 40 = 0.125`, or 12.5%.

Why does age get 18.28 points? The model lets the effect of age vary by group. Start with the nine training rows
as the reference. Copy the query's values into them one input at a time. After each replacement, average the nine
predictions with equal weight. There are two possible orders.

| Order | Starting mean | After the first replacement | Final mean | Change due to age |
| --- | ---: | ---: | ---: | ---: |
| Set age to 12, then group to B | 46.6667% | 63.2341% | 70.0000% | +16.5674 points |
| Set group to B, then age to 12 | 46.6667% | 50.0000% | 70.0000% | +20.0000 points |

The [Shapley value][explain] for age is its average change across the two orders. Using the [means above][worked],
`(16.5674 + 20) / 2 = 18.2837` points. The rest of the change goes to group, about 5.05 points. These contributions
describe the model's predictions relative to the chosen reference rows. They cannot establish cause and effect.

The waterfall shows the largest contributions by magnitude first. Its first bar ends at 64.95% because it adds the
average contribution of age to the starting value. The 63.2341% in the table is the mean prediction when only age has
been replaced. Intermediate levels are running sums and can even fall outside the range from 0% to 100%. The final
marker shows the model's prediction. Adding rounded labels may give a slightly different total.

### Compare predictions

![Age and group each have a point on either side of zero. Age has the larger mean absolute contribution.][distribution]

Each dot shows one query's signed contribution for the input on that line. Here the two dots on the right are for
age 12 in group B. Those on the left are for age 8 in group A. Points can overlap. The spread shows differences
between the queries and gives no measure of uncertainty about any one prediction.

| Input | Age 12 in B | Age 8 in A | Mean absolute contribution |
| --- | ---: | ---: | ---: |
| Age | +18.2837 | −13.2185 | 15.75 |
| Group | +5.0496 | −13.1193 | 9.08 |

All entries are in percentage points. The number beside each name in the chart averages the sizes of the changes,
giving each query equal weight. For age, `(18.2837 + 13.2185) / 2 ≈ 15.75`. Taking absolute values keeps increases and
decreases from canceling. The largest mean comes first. Both charts break ties in the original input order.
The ranking depends on the queries. Repeating a query gives it more weight here, even if its dots overlap.

For sampled explanations, each dot is an estimate. Call `result.GetStandardErrors(row)` on the original
`ShapResult` to see how much the estimates might vary across repeated samples of input orders. With only one
pair of orders, the span is empty. Otherwise, use the series' `Input` index to read its standard error. It uses the
same scale as the series' `Values`. For probabilities, multiply both by 100 to compare them with the axis.

[waterfall]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/ShapPlots/images/waterfall.png?raw=true
[distribution]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/ShapPlots/images/distribution.png?raw=true
[explain]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Explainability/README.md#calculate-a-contribution-by-hand
[formatters]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#describe-a-type-that-you-do-not-own
[png]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#write-figures-as-png-images
[worked]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/shap-plan.md#a-prediction-we-can-check-by-hand

## Draw both figures in C# and F#

[Run the ShapPlots sample][sample] from a checkout or install the package in a .NET 11 console application. Each example
below fits the model once and writes two SVG files to the working directory. It replaces any existing files with the
same names.

Each training row records the number of successes (`hits`) in ten trials. The binomial regression estimates the
probability of success in one trial. The `age * group` term includes both inputs and their interaction, allowing
a different age slope on the log odds scale in each group. The explanation uses the original two inputs.
When either changes, the formula updates the interaction too. The interaction has no separate bar.

[sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/ShapPlots/README.md
[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app

```csharp
using System;
using System.IO;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability.Plot;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

ReadOnlyDataFrame reference =
[
    ReadOnlySeries.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age"),
    ReadOnlySeries.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
    ReadOnlySeries.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits"),
];
var age = Formula.Continuous<double>("age", Center.Mean);
var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
var spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(reference);
var fit = GeneralizedLinearModel.FitBinomial(spec, tolerance: 1e-13).GetFitOrThrow();

ReadOnlyDataFrame rows =
[
    ReadOnlySeries.Create(["B", "A"], name: "group"),
    ReadOnlySeries.Create([12d, 8], name: "age"),
];
var result = FormulaShap.Exact(fit, reference, rows, PredictionScale.Probability);
var plots = ShapPlot.FromFormula(result, "Training rows");
var waterfall = plots.CreateWaterfall(0);
var distribution = plots.CreateDistribution();

static void Save(string path, ShapChart chart)
{
    using var stream = File.Create(path);
    chart.Layout().WriteSvg(stream);
}

Save("waterfall.svg", waterfall);
Save("distribution.svg", distribution);
```

```fsharp
open System.IO
open Axiotypic.DataFrames
open Axiotypic.MachineLearning.Explainability.Plot
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

let reference = DataFrame()
reference.Add(Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age"))
reference.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
reference.Add(Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits"))
let age = Formula.Continuous<float>("age", Center.Mean)
let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
let spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(reference)
let fit = GeneralizedLinearModel.FitBinomial(spec, tolerance = 1e-13).GetFitOrThrow()

let rows = DataFrame()
rows.Add(Series.Create([| "B"; "A" |], name = "group"))
rows.Add(Series.Create([| 12.; 8. |], name = "age"))
let result = FormulaShap.Exact(fit, reference, rows, PredictionScale.Probability)
let plots = ShapPlot.FromFormula(result, "Training rows")
let waterfall = plots.CreateWaterfall(0)
let distribution = plots.CreateDistribution()

let save path (chart: ShapChart) =
    use stream = File.Create(path)
    chart.Layout().WriteSvg(stream)

save "waterfall.svg" waterfall
save "distribution.svg" distribution
```

### Inspect the charts and include them in a report

Continue the example in your language. Indices start at zero. The steps and series keep the values of the
explanation, without conversion or rounding. Only the drawing shows percentages, so a level of 0.65 in the steps is
a probability. Multiply by 100 where you print it. The chart sorts the inputs but keeps the original query order. Use
the series' `Input` index to look up the same point in the explanation. Here the second query is age 8 in group A.

```csharp
var level = waterfall.Steps[0].End; // About 0.6495, drawn as 64.95%
var top = distribution.Inputs[0]; // Age has the largest mean absolute contribution.
var other = top.Values[1]; // About -0.1322, drawn as -13.22 percentage points
var source = result.GetValues(1)[top.Input]; // The same number
Console.WriteLine($"{top.Name} changes the probability by {100 * other:F2} percentage points.");
Console.Write(waterfall);
var html = Axiotypic.Content.HtmlContentWriter.Render(distribution);
```

```fsharp
let level = waterfall.Steps[0].End // About 0.6495, drawn as 64.95%
let top = distribution.Inputs[0] // Age has the largest mean absolute contribution.
let other = top.Values[1] // About -0.1322, drawn as -13.22 percentage points
let source = result.GetValues(1)[top.Input] // The same number
printfn "%s changes the probability by %.2f percentage points." top.Name (100. * other)
System.Console.Write(waterfall)
let html = Axiotypic.Content.HtmlContentWriter.Render(distribution)
```

Plain text gives the title and description without drawing the figure. The HTML writer embeds the SVG produced
by `Layout()`. The chart measures its labels in the default Plot fonts and sizes the page for them. The SVG
contains the glyph outlines. Use the chart's `Figure` for a custom page size or text style. Its positions match the drawn
axis, so they are percentages for probabilities.

The image of a waterfall also holds a table of its increases and a table of its decreases, if it has any, in
`ImageBlock.Data`. The tables also match the drawn axis. `ContentOptions.MaxRows` limits each of them, and the chart
still includes every step. A distribution has no tables. The HTML writer does not show the tables. The page that
`ConsoleContentWriter` saves for a figure does. To put them in an HTML report, write `Data` yourself:

```csharp
var content = waterfall.ToContent(Axiotypic.Content.ContentOptions.Default);
var image = (Axiotypic.Content.ImageBlock)content.Blocks[0];
var tables = Axiotypic.Content.HtmlContentWriter.Render(image.Data);
```

```fsharp
let content = waterfall.ToContent Axiotypic.Content.ContentOptions.Default
let image = content.Blocks[0] :?> Axiotypic.Content.ImageBlock
let tables = Axiotypic.Content.HtmlContentWriter.Render image.Data
```

#### Change how a report shows these charts

A [formatter][formatters] for `Figure` also applies to these charts. It can return any content, such as text or
several blocks. This one puts a note above each figure:

```csharp
using Axiotypic.Content;
using Axiotypic.Plot;

var notes = ContentFormatters.Empty.With<Figure>((figure, inner) => RichContent.Create(
    [new ParagraphBlock("Made from the training rows."), .. inner.GetContent(figure).Blocks]));
var page = HtmlContentWriter.Render(distribution, new ContentOptions { Formatters = notes });
```

```fsharp
open Axiotypic.Content
open Axiotypic.Plot

let notes =
    ContentFormatters.Empty.With<Figure>(fun figure inner ->
        let note = ParagraphBlock "Made from the training rows."
        RichContent.Create [| note :> Block; yield! inner.GetContent(figure).Blocks |])

let page = HtmlContentWriter.Render(distribution, ContentOptions(Formatters = notes))
```

`inner.GetContent(figure)` asks the other formatters that apply to the figure, such as an earlier one for `Figure`. If
none of them replaces the content, it gives the usual image, on a page that fits the chart's labels. Do not assume that
the result is an `ImageBlock`. Pass the same figure, and do not use `figure.ToContent(inner)` or `figure.Layout()`.
Those two draw the default page of 640 by 480, and so does `inner.GetContent` for a changed copy, such as
`figure.WithTitle("Figure 1")`. That page can be too small for long names or many inputs, and the writer then throws a
`PlotException`.

To treat these charts differently from other figures, add a formatter for `ShapChart`. It comes before one for `Figure`,
whatever the order you add them in. This one keeps the original content of the chart:

```csharp
var original = notes.With<ShapChart>((chart, _) => chart.ToContent(ContentOptions.Default));
```

```fsharp
let original = notes.With<ShapChart>(fun chart _ -> chart.ToContent ContentOptions.Default)
```

`ContentOptions.Default` has no formatters, the invariant culture and a limit of 20 rows. For another culture or limit,
pass your own options, without a formatter for `Figure`.

The formatter that [writes figures as PNG images][png] calls `figure.Layout()`, so give these charts a formatter of their
own beside it. `chart.Layout()` chooses a page that fits the labels. This example needs the `Axiotypic.Drawing.Raster`
package:

```csharp
using Axiotypic.Drawing.Raster;

var images = ContentFormatters.Empty.With<ShapChart>((chart, _) =>
{
    var image = (ImageBlock)chart.ToContent(ContentOptions.Default).Blocks[0];
    var png = ImageSource.Png(stream => PngWriter.Write(chart.Layout().Picture, stream, scale: 2));
    return RichContent.Create(new ImageBlock(image.Description, png) { Title = image.Title, Data = image.Data });
});
```

```fsharp
open Axiotypic.Drawing.Raster

let images =
    ContentFormatters.Empty.With<ShapChart>(fun chart _ ->
        let image = chart.ToContent(ContentOptions.Default).Blocks[0] :?> ImageBlock
        let png = ImageSource.Png(fun stream -> PngWriter.Write(chart.Layout().Picture, stream, scale = 2.0))
        RichContent.Create(ImageBlock(image.Description, png, Title = image.Title, Data = image.Data)))
```

To change the figure itself, lay out the copy at the size of the chart. The image of a layout has no tables:

```csharp
var retitled = ContentFormatters.Empty.With<ShapChart>((chart, inner) =>
{
    var size = chart.Layout().Picture.Size;
    return inner.GetContent(chart.Figure.WithTitle("Figure 1").Layout(size, Figure.DefaultTextStyle(14)));
});
```

```fsharp
let retitled =
    ContentFormatters.Empty.With<ShapChart>(fun chart inner ->
        let size = chart.Layout().Picture.Size
        inner.GetContent(chart.Figure.WithTitle("Figure 1").Layout(size, Figure.DefaultTextStyle 14.)))
```

### Choose the comparison and units

- `population` labels the reference rows in the title. To compare against a different population, calculate a new
  explanation with those reference rows.
- A [formula explanation][formula] uses each query's trial count, exposure or offset where applicable, even for
  the reference rows. Rates use one unit of exposure.
- For probabilities, both drawings show levels as percentages and changes in percentage points. `BaseValue`,
  `Prediction`, the steps and the series keep the result's own values, which are 100 times smaller. Leave `units` unset.
  Earlier source builds returned these properties already multiplied by 100. If your code divides them by 100, remove
  the division. It still compiles, but turns 0.55 into 0.0055.
- For other outputs, the drawing shows the same numbers as the result, and `units` only labels the axis. For example,
  adding `ln(2)` to the log odds doubles the odds. The corresponding probability change depends on the starting odds.
- For a formula with only an intercept, the waterfall has a starting value and a prediction with no steps.
  `CreateDistribution()` throws `InvalidOperationException` because there are no inputs to rank.

### Change from probabilities to expected counts

Keep the fitted model and the two queries. Suppose the first query represents 25 trials and the second represents
10. Ask for a new explanation on the expected successes scale, supplying the counts in query order.

```csharp
var counts = FormulaShap.Exact(fit, reference, rows, PredictionScale.ExpectedSuccesses, trials: [25, 10]);
var expected = ShapPlot.FromFormula(counts, "Training rows");
var first = expected.CreateWaterfall(0);
var second = expected.CreateWaterfall(1);
Console.WriteLine($"{first.BaseValue:F2} to {first.Prediction:F2} expected successes");
Console.WriteLine($"{second.BaseValue:F2} to {second.Prediction:F2} expected successes");
```

```fsharp
let counts = FormulaShap.Exact(fit, reference, rows, PredictionScale.ExpectedSuccesses, trials = [| 25; 10 |])
let expected = ShapPlot.FromFormula(counts, "Training rows")
let first = expected.CreateWaterfall(0)
let second = expected.CreateWaterfall(1)
printfn "%.2f to %.2f expected successes" first.BaseValue first.Prediction
printfn "%.2f to %.2f expected successes" second.BaseValue second.Prediction
```

Both rows start from the same mean probability of about 0.4667. Multiplying by the trial count gives different
starting values, about 11.67 and 4.67. The first prediction is `25 × 0.70 = 17.5` expected successes. An expected
count can be fractional because it describes an average over repetitions. The second prediction is about 2.03.

The second waterfall illustrates rounding. Adding its labels gives `4.67 − 1.32 − 1.31 = 2.04`. Before rounding,
the sum is about `4.66667 − 1.32185 − 1.31193 = 2.03289`. Use `second.Prediction` for the model's score and
`second.Steps` for the individual changes.

The contributions scale with the trial count too. For the first query, age adds `25 × 0.182837 ≈ 4.57`
expected successes. To compare changes in the chance of success per trial, use the probability chart.

[formula]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Modeling/README.md#choose-what-to-explain

## Plot a matrix model and combine small changes

Start a new program for this example. Use `ShapPlot.FromDense` with a `ShapResult`. Give each explained input a
distinct, nonblank name in result order. A group of columns takes one name. For binary classifiers, the title
identifies the positive class, even when the predicted label is the other class.

The example fits `5 + 3x - 2y` to four rows. Both columns have a mean of 1. Moving from those means
to `(2, 2)` increases each input by one. The slopes give contributions of +3 kg and −2 kg, taking the prediction
from 6 kg to 7 kg. A limit of one step combines the changes into a net gain of 1 kg. The step keeps both members.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.MachineLearning.Explainability.Plot;

var training = Tensor.Create<double>([0, 0, 0, 2, 2, 0, 2, 2], [4, 2]);
var queries = Tensor.Create<double>([2, 2, 1, 0], [2, 2]);
var model = Regressors.OrdinaryLeastSquares().Fit(training, [5, 1, 11, 7]);
var result = Shap.Linear(model, training, queries);
var plots = ShapPlot.FromDense(result, ["x", "y"], "Training rows", units: "kg");
var chart = plots.CreateWaterfall(0, maxInputs: 1);
var net = chart.Steps[0].Change; // +1 kg
var first = chart.Steps[0].Members[0].Value; // +3 kg
var second = chart.Steps[0].Members[1].Value; // -2 kg
var leading = plots.CreateDistribution().Inputs[0]; // y, original input 1
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Explainability
open Axiotypic.MachineLearning.Explainability.Plot

let training = Tensor.Create([| 0.; 0.; 0.; 2.; 2.; 0.; 2.; 2. |], ReadOnlySpan [| 4n; 2n |])
let queries = Tensor.Create([| 2.; 2.; 1.; 0. |], ReadOnlySpan [| 2n; 2n |])
let model = Regressors.OrdinaryLeastSquares().Fit(training, [| 5.; 1.; 11.; 7. |])
let result = Shap.Linear(model, training, queries)
let plots = ShapPlot.FromDense(result, [| "x"; "y" |], "Training rows", units = "kg")
let chart = plots.CreateWaterfall(0, maxInputs = Nullable 1)
let net = chart.Steps[0].Change // +1 kg
let first = chart.Steps[0].Members[0].Value // +3 kg
let second = chart.Steps[0].Members[1].Value // -2 kg
let leading = plots.CreateDistribution().Inputs[0] // y, original input 1
```

By default, `CreateWaterfall` shows every input. If there are more inputs than the positive limit `maxInputs`, the last
step sums the remaining signed changes. With a limit of five, the first four appear separately. The combined
step can be zero even when its members are large. The limit leaves the explanation and distribution plot unchanged.

Why does the distribution show y first? In the second query, `(1, 0)`, x is at its mean and y is one unit below
its mean. Their contributions are 0 kg and +2 kg. Across both queries, the mean absolute contributions are
`(3 + 0) / 2 = 1.5` kg for x and `(2 + 2) / 2 = 2` kg for y. The signed changes for y cancel in the average,
but they matter for both predictions. Use `leading.Values[0]` and `leading.Values[1]` to see them separately.

### Combine steps or group inputs

The chart combines steps after calculating the contributions. To change several columns together during the
calculation, pass `groups` to `Shap.Linear`. Grouping x and y here gives the same net change of +1 kg for the
first query. The grouped result has only one input and no separate contributions for x and y.

```csharp
var grouped = Shap.Linear(model, training, queries, groups: [[0, 1]]);
var joint = ShapPlot.FromDense(grouped, ["x and y"], "Training rows", units: "kg");
var members = joint.CreateWaterfall(0).Steps[0].Members.Length; // 1, compared with 2 in chart
```

```fsharp
let grouped = Shap.Linear(model, training, queries, groups = [| [| 0; 1 |] |])
let joint = ShapPlot.FromDense(grouped, [| "x and y" |], "Training rows", units = "kg")
let members = joint.CreateWaterfall(0).Steps[0].Members.Length // 1, compared with 2 in chart
```

Grouping can also change the numbers when inputs interact. For example, consider the product of three inputs.
Moving from `(0, 0, 0)` to `(1, 1, 1)` changes the product only when the last input enters. Each input comes last
in one third of the orders and contributes 1/3. Combining two steps shows 2/3. Group those inputs before the
calculation and there are only two possible orders. The group comes last once, so its contribution is 1/2.

## Update calls from version 0.28.0

After version 0.28.0, the methods that make a chart start with `Create`. The arguments, defaults, results and exceptions
are the same. Update every Axiotypic package that you use to the same version, rename each call and rebuild your code.
Code compiled with an old name fails with the new package.

| In 0.28.0, in C# and F# | Now |
| --- | --- |
| `plots.Waterfall(0)` | `plots.CreateWaterfall(0)` |
| `plots.Distribution()` | `plots.CreateDistribution()` |

# Plot contributions to a prediction

A model predicts a 70% chance of success for a 12-year-old in group B. Its average prediction across nine reference
rows is 46.67%. How much of the difference comes from age and how much from group?

Use `Axiotypic.MachineLearning.Explainability.Plot` to draw two views of the same explanation. A **waterfall** shows
how the contributions add up for one prediction. A **distribution plot** compares each input's contributions across
all the rows you asked to explain (the queries). Both charts use a completed result and make no further model calls.

Install the package in a C# or F# project. Version 0.25.0 and earlier do not include it.

```shell
dotnet add package Axiotypic.MachineLearning.Explainability.Plot
```

It brings in Axiotypic.Plot and its fonts, but not the Bayesian packages. Code that only calculates contributions can
keep its existing references, and then restores nothing that draws. Give every Axiotypic package in a program the same
version. For a .NET 11 browser app, [set `UseMonoRuntime` to `false`][browser].

Use `ShapPlot.FromFormula` for [a fitted formula](#draw-both-figures-in-c-and-f) or `ShapPlot.FromDense` for
[a model fitted to a matrix](#plot-a-matrix-model-and-combine-small-changes).

## Read the numbers

### Follow one prediction

![The waterfall starts at 46.67%. Age adds 18.28 percentage points and group adds 5.05 to reach 70%.][waterfall]

Read from top to bottom. Each bar starts where the previous step ended. A positive contribution moves to the right
and a negative one to the left. With the rounded labels here, `46.67 + 18.28 + 5.05 = 70.00`. The levels are
percentages. The changes are **percentage points**, so a change of +5 takes 40% to 45%.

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

The waterfall shows the largest contributions by magnitude first. Its first bar ends at 64.95% because it adds the average
contribution of age to the starting value. The 63.2341% in the table is the mean prediction when only age
has been replaced.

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
For sampled explanations, the dots show the estimates. Check `ShapResult.StandardErrors` separately for the
uncertainty from sampling input orders.

[waterfall]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/ShapPlots/images/waterfall.png?raw=true
[distribution]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/ShapPlots/images/distribution.png?raw=true
[explain]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Explainability/README.md#calculate-a-contribution-by-hand
[worked]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/shap-plan.md#a-prediction-we-can-check-by-hand

## Draw both figures in C# and F#

[Run the ShapPlots sample][sample] from a checkout or install the package in a .NET 11 console application. Each example
below fits the model once and writes two SVG files to the working directory.

Each training row records the number of successes (`hits`) in ten trials. The binomial regression estimates the
probability of success in one trial. The `age * group` term includes both inputs and their interaction, allowing
a different age slope in each group. The explanation uses the original two inputs, even though fitting the model
requires several coefficients.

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
var waterfall = plots.Waterfall(0);
var distribution = plots.Distribution();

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
let waterfall = plots.Waterfall(0)
let distribution = plots.Distribution()

let save path (chart: ShapChart) =
    use stream = File.Create(path)
    chart.Layout().WriteSvg(stream)

save "waterfall.svg" waterfall
save "distribution.svg" distribution
```

### Inspect the charts and include them in a report

Continue the example in your language. Indices start at zero. The steps and series keep the values before the
labels are rounded. `Inputs[0]` identifies the highest ranked series. Its `Input` property gives the original input
index and its `Values` follow query order.

```csharp
var level = waterfall.Steps[0].End; // About 64.95 percent
var other = distribution.Inputs[0].Values[1]; // About -13.22 percentage points for age
Console.Write(waterfall);
var html = Axiotypic.Content.HtmlContentWriter.Render(distribution);
```

```fsharp
let level = waterfall.Steps[0].End // About 64.95 percent
let other = distribution.Inputs[0].Values[1] // About -13.22 percentage points for age
System.Console.Write(waterfall)
let html = Axiotypic.Content.HtmlContentWriter.Render(distribution)
```

Plain text gives the title and description without drawing the figure. The HTML writer embeds the SVG produced
by `Layout()`. The chart measures its labels in the default Plot fonts and sizes the page for them. The SVG
contains the glyph outlines. Use the chart's `Figure` for a custom page size or text style.

### Choose the comparison and units

- `population` labels the reference rows in the title. To compare against a different population, calculate a new
  explanation with those reference rows.
- A [formula explanation][formula] can have a different starting value for each query. For example, a mean probability
  of 0.4 gives 4 expected successes in 10 trials and 10 in 25 trials. Use `PredictionScale.Probability` to compare
  probabilities across different trial counts.
- For probabilities, both chart types multiply the result's values by 100. Leave `units` unset. For other outputs
  it labels the axis without converting the numbers. For example, adding `ln(2)` to the log odds doubles the odds.
  The corresponding probability change depends on the starting odds.
- For a formula with only an intercept, the waterfall has a starting value and a prediction with no steps.
  `Distribution()` throws `InvalidOperationException` because there are no inputs to rank.

[formula]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Modeling/README.md#choose-what-to-explain

## Plot a matrix model and combine small changes

For a `ShapResult` from a model fitted to a matrix, use `ShapPlot.FromDense`. Give each explained input a distinct,
nonblank name in result order. A group of columns takes one name. For binary classifiers, the title identifies the
positive class.

This separate example fits `5 + 3x - 2y` to four rows. Both columns have a mean of 1. Moving from those means
to `(2, 2)` increases each input by one. The slopes give contributions of +3 kg and −2 kg, taking the prediction
from 6 kg to 7 kg. A limit of one step combines the changes into a net gain of 1 kg. The step keeps both members.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.MachineLearning.Explainability.Plot;

var training = Tensor.Create<double>([0, 0, 0, 2, 2, 0, 2, 2], [4, 2]);
var queries = Tensor.Create<double>([2, 2, 0, 0], [2, 2]);
var model = Regressors.OrdinaryLeastSquares().Fit(training, [5, 1, 11, 7]);
var result = Shap.Linear(model, training, queries);
var plots = ShapPlot.FromDense(result, ["x", "y"], "Training rows", units: "kg");
var chart = plots.Waterfall(0, maxInputs: 1);
var net = chart.Steps[0].Change; // +1 kg
var first = chart.Steps[0].Members[0].Value; // +3 kg
var second = chart.Steps[0].Members[1].Value; // -2 kg
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Explainability
open Axiotypic.MachineLearning.Explainability.Plot

let training = Tensor.Create([| 0.; 0.; 0.; 2.; 2.; 0.; 2.; 2. |], ReadOnlySpan [| 4n; 2n |])
let queries = Tensor.Create([| 2.; 2.; 0.; 0. |], ReadOnlySpan [| 2n; 2n |])
let model = Regressors.OrdinaryLeastSquares().Fit(training, [| 5.; 1.; 11.; 7. |])
let result = Shap.Linear(model, training, queries)
let plots = ShapPlot.FromDense(result, [| "x"; "y" |], "Training rows", units = "kg")
let chart = plots.Waterfall(0, maxInputs = Nullable 1)
let net = chart.Steps[0].Change // +1 kg
let first = chart.Steps[0].Members[0].Value // +3 kg
let second = chart.Steps[0].Members[1].Value // -2 kg
```

By default, `Waterfall` shows every input. If there are more inputs than the positive limit `maxInputs`, the last
step sums the remaining signed changes. With a limit of five, the first four appear separately. The combined
step can be zero even when its members are large. The limit leaves the explanation and distribution plot unchanged.
To make several columns act as one input in the calculation itself, group them when calling `Shap`.

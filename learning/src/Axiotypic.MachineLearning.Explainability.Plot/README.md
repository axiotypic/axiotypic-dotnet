# Plot contributions to a prediction

At age 12 in group B, the model predicts a 70.00% chance of success. The mean across the nine training rows
is 46.67%. The waterfall shows how the model gets from one to the other. Age adds 18.28 percentage points.
Group adds 5.05. For an 8-year-old in group A, both inputs reduce the prediction. The distribution plot
puts these two rows on the same scale so you can see the change in direction.

Install the package in a C# or F# project to draw the figures. Version 0.25.0 and earlier do not include it.

```shell
dotnet add package Axiotypic.MachineLearning.Explainability.Plot
```

It takes a completed explanation and makes no model calls. It brings in Axiotypic.Plot and its fonts, but not the
Bayesian packages. Code that only calculates contributions can keep its existing references, and then restores nothing
that draws. Give every Axiotypic package in a program the same version. For a .NET 11 browser app,
[set `UseMonoRuntime` to `false`][browser].

## Draw both figures in C# and F#

[Run the ShapPlots sample][sample] to write both SVG files from a checkout.

Use `fit` and `reference` from the [binomial example][binomial]. Keep the imports there and add the ones below. Explain
both rows once. Give the reference population a name that tells readers which rows supplied the comparison.

```csharp
using System.IO;
using Axiotypic.MachineLearning.Explainability.Plot;

ReadOnlyDataFrame rows =
[
    ReadOnlySeries.Create(["B", "A"], name: "group"),
    ReadOnlySeries.Create([12d, 8], name: "age"),
];
var result = FormulaShap.Exact(fit, reference, rows, PredictionScale.Probability);
var plots = ShapPlot.FromFormula(result, "Training rows");
var waterfall = plots.Waterfall(0);
var distribution = plots.Distribution();

using var single = File.Create("waterfall.svg");
waterfall.Layout().WriteSvg(single);
using var many = File.Create("distribution.svg");
distribution.Layout().WriteSvg(many);
```

```fsharp
open System.IO
open Axiotypic.MachineLearning.Explainability.Plot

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

`Layout()` measures the labels with the default fonts of Plot. The SVG contains the glyph outlines.
You can also use each chart's `Figure` to choose a page size and text style in Plot.

Both charts can print their title and description without drawing the picture. The HTML writer embeds the same SVG
that `Layout()` produces, at the size that fits the labels.

```csharp
Console.Write(waterfall);
var html = Axiotypic.Content.HtmlContentWriter.Render(distribution);
```

```fsharp
System.Console.Write(waterfall)
let html = Axiotypic.Content.HtmlContentWriter.Render(distribution)
```

## Read the numbers

- `waterfall.BaseValue` is the starting value for the requested row. `waterfall.Prediction` is the fitted value.
  Each step in `waterfall.Steps` gives its `Start`, signed `Change` and `End`. Only the printed labels use rounded values.
- The waterfall shows the largest changes by magnitude first. To limit it to five steps, call
  `plots.Waterfall(0, maxInputs: 5)` in C#. If there are more than five inputs, the fifth step sums all changes
  after the first four. Its label gives the number of inputs. Inspect `Members` to see each name and signed change.
  Two changes of +3 and -3 sum to zero.
- Each series in `distribution.Inputs` gives the signed `Values` in query order. Each dot represents one value.
  Dots can overlap. The number beside the name is the mean absolute contribution. For +3 and -3 it is 3.
  Larger means come first. Both figures break ties in the original input order.

For a dense `ShapResult`, call `ShapPlot.FromDense(result, names, population)`. Supply one name per explained
input. A group of columns takes one name. For binary classifiers the title identifies the positive class.
Probabilities appear as percentages and their changes as percentage points. Log odds stay on the log odds scale.
For other outputs, use the optional `units` argument to name the scale, for example `"kg"` or `"events per year"`.
It labels the values without converting them.

[binomial]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Modeling/README.md#fit-and-explain-the-same-rows-in-c-and-f
[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/ShapPlots/README.md

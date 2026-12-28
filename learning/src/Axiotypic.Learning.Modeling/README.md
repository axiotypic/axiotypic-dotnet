# Explain a fitted formula with Shapley values

For a 12-year-old in group B, a binomial model predicts a 70% chance of success. Across the nine reference
rows the average is 46.67%. How much of the difference goes to age and how much to group?

The formula includes an interaction. Changing age can have a different effect in each group.
`FormulaShap.Exact` changes the original inputs and calls the fitted schema to rebuild the centered age,
group indicators and their products together. It averages the change from adding each input in each
possible order. The result has one contribution per original input.

## Fit and explain the same rows in C# and F#

Reference the draft `Axiotypic.Learning.Modeling` project. Both examples fit the nine rows from the
[worked example](../../../docs/shap-plan.md#a-prediction-we-can-check-by-hand). Each row records the
number of successes in ten trials. The query needs only the two predictors.

```csharp
using Axiotypic.Learning.Modeling;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Regression;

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

ReadOnlyDataFrame query =
[
    ReadOnlySeries.Create(["B"], name: "group"),
    ReadOnlySeries.Create([12d], name: "age"),
];
var result = FormulaShap.Exact(fit, reference, query, FormulaShapOutput.Probability);
var values = result.GetValues(0);
for (var i = 0; i < values.Length; i++)
{
    Console.WriteLine($"{result.InputNames[i]} {100 * values[i]:F2} percentage points");
}
```

```fsharp
open Axiotypic.Learning.Modeling
open Axiotypic.Modeling
open Axiotypic.Numerics
open Axiotypic.Numerics.Regression

let reference = DataFrame()
reference.Add(Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age"))
reference.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
reference.Add(Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits"))
let age = Formula.Continuous<float>("age", Center.Mean)
let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
let spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(reference)
let fit = GeneralizedLinearModel.FitBinomial(spec, tolerance = 1e-13).GetFitOrThrow()

let query = DataFrame()
query.Add(Series.Create([| "B" |], name = "group"))
query.Add(Series.Create([| 12. |], name = "age"))
let result = FormulaShap.Exact(fit, reference, query, FormulaShapOutput.Probability)
for i in 0 .. result.InputNames.Length - 1 do
    printfn "%s %.2f percentage points" result.InputNames[i] (100. * result.GetValues(0)[i])
```

Both examples give the following results.

| Original input | Contribution in percentage points |
| --- | ---: |
| age | +18.28 |
| group | +5.05 |

For each query, add the contributions to `BaseValues` to recover `Predictions` up to rounding.
If you use only the three rows in group B as the reference, the starting probability is 50%.
The group never changes in that comparison, so its contribution is zero. The choice of reference
defines the comparison. The contributions describe the model and do not establish cause and effect.

## Choose what to explain

| Fit | Output | What the prediction measures |
| --- | --- | --- |
| Gaussian | `Mean` | Mean response |
| Binomial | `Probability` | Probability of success in one trial |
| Binomial | `ExpectedSuccesses` | Probability times the query's number of trials |
| Poisson | `ExpectedCount` | Expected count at the query's exposure or offset, if any |
| Poisson with log exposure | `Rate` | Expected count per unit of exposure |
| Any | `LinearPredictor` | Gaussian mean, log odds or log expected count, including any offset |

Supply one value per query in `offsets` or `exposure` if the fit used that kind of offset. Give exposure
in the original positive units. For `ExpectedSuccesses`, also supply one nonnegative integer in `trials`
per query. Each comparison uses that query's values, including when computing the starting value.
For a rate the model predicts directly at one unit of exposure. A binomial or Poisson fit loaded without
training rows supports the response scales. Its linear predictor requires the original specification.

Use complete rows with the names, types and levels the fitted schema accepts. Each comparison takes all
remaining inputs from the same reference row. The method gives each reference row equal weight.
It evaluates all subsets, so adding an input doubles the number of subsets. Use `ShapLimits` from
`Axiotypic.Learning.Explainability` to bound the batch size, total predictions and storage.

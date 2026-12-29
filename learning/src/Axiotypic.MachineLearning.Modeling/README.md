# Axiotypic.MachineLearning.Modeling

Use this package from C# or F# to prepare named columns, fit and validate ridge regression, save the fitted predictor
or explain a fitted regression formula.

```shell
dotnet add package Axiotypic.MachineLearning.Modeling
```

The examples build their frames in memory, so they need no import or CSV package. Give every Axiotypic package in a
program the same version.

For a .NET 11 browser app, [set `UseMonoRuntime` to `false`][browser]. The MachineLearning packages require CoreCLR
in the browser.

[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app

## Fit a feature plan

The [attendance example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/data-frames.md)
has five training visits and two new ones. Use `Features.Combine` to choose predictors and their order.
`Fit` learns the rules. `Transform` applies them to new visits, even if the columns change order.

### C#

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

ReadOnlyDataFrame train =
[
    ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
    ReadOnlySeries.Create([0d, 2, 0, 2, double.NaN], "hours")
];
ReadOnlyDataFrame visits =
[
    ReadOnlySeries.Create([double.NaN, 2d], "hours"),
    ReadOnlySeries.Create([" A ", "B"], "site")
];

var hours = Col.Named<double>("hours");
var site = Col.Named<string>("site");
var features = Features.Combine(
    hours.ImputeMean().Standardize(),
    site.Trim().Treatment(reference: "A", levels: ["A", "B"]));

var encoder = features.Fit(train);
var matrix = encoder.Transform(visits);
var name = matrix.Schema.Columns[1].DisplayName; // site[B]
var indicator = matrix[1, 1]; // 1

var buffer = new double[4];
encoder.TransformInto(visits, new TensorSpan<double>(buffer, [2, 2]));
```

### F#

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics

let train =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create([| 0.; 2.; 0.; 2.; nan |], "hours")
    )

let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| nan; 2. |], "hours"),
        ReadOnlySeries.Create([| " A "; "B" |], "site")
    )

let hours = Col.Named<float>("hours")
let site = Col.Named<string>("site")

let features =
    Features.Combine(
        hours.ImputeMean().Standardize(),
        site.Trim().Treatment(reference = "A", levels = [| "A"; "B" |])
    )

let encoder = features.Fit(train)
let matrix = encoder.Transform(visits)
let name = matrix.Schema.Columns[1].DisplayName // site[B]
let indicator = matrix[1, 1] // 1.

let buffer = Array.zeroCreate<float> 4
encoder.TransformInto(visits, TensorSpan<float>(buffer, ReadOnlySpan<nativeint>([| 2n; 2n |])))
```

### Check the rows

The four recorded durations average 1 hour. Filling the gap with 1 gives five values. Their squared distances
from 1 sum to 4, so the population standard deviation is `sqrt(4/5)`. The first new visit has no recorded
duration. It gets the training mean, which becomes zero after centering. Site A is the reference.

| New visit | `hours` | `site[B]` |
| --- | ---: | ---: |
| A, missing duration | 0 | 0 |
| B, 2 hours | 1.11803398875 | 1 |

Both calls produce the same values. `Transform` returns a dense matrix that owns its data. `TransformInto`
checks the shape of your destination before it reads the values. It still uses temporary storage for the
prepared columns. The matrix has no intercept. Supply one in the model if needed.

### Reuse the training rules

- Split the rows first. Fit a new encoder on each training split. Each fit keeps the rules and layout without
  retaining the frame. `Fit` accepts an optional finite double `target` and a `splitKey` to check that roles
  use distinct columns. It performs no split or regression. New rows need only the predictors. Both training
  and transformation require at least one row.
- `ImputeMean` accepts doubles. It fills NaN and rejects infinities, categorical codes and an entirely missing
  training column. `Standardize` uses the filled training rows. A constant column has scale one. For example,
  after training on 3 and 3, a new 5 becomes 2.
- `Treatment` follows `Trim` on a string column. It trims supplied keys too. Declare the levels to keep an
  indicator for a site absent from a training split. The keys must match any declared categories, including
  their order for ordered categories. Without explicit levels, the encoder uses the declared categories
  (ordinal key order for unordered sets) or first occurrence among training rows. Treatment needs at least
  two levels including the reference and any reserved key.
- Null strings fail. Unseen keys fail unless you supply a new key such as `unknownLevel: "Other"` in C#
  or `unknownLevel = "Other"` in F#. This reserves a final indicator at fit time. Use the same key comparer
  on new data. If a sorted set uses the default string order, the encoder keeps the training culture.
  A change of culture then requires an explicit comparer that matches the original culture. Custom comparers
  must keep the same behavior throughout the encoder's lifetime.

Use `encoder.Features` to inspect each branch. `FittedNumericFeature` exposes the fill value and optional
standardizer. `FittedTreatmentFeature` exposes the keys and any reserved key. A column's `TermId` indexes
the branch. The corresponding `CategoricalInput<string>` in `encoder.Schema.Inputs` gives the reference
index. Use the encoder on raw rows. Calling the design schema directly skips all preparation.

## Fit and validate ridge regression

Run the [attendance sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/Attendance)
as a C# file-based app or an F# script. Both hold out case 005, whose hours are missing. The first four visits
give a mean of 1 hour and a population scale of 1 hour. After filling and scaling, case 005 has a value of
zero for hours. It belongs to the reference site, so the prediction equals the intercept, 6.25.

To predict the two new visits above, add the scores to the five training visits. Then join the feature plan to a
ridge regressor.

```csharp
using Axiotypic.MachineLearning;

ReadOnlyDataFrame scored =
[
    ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
    ReadOnlySeries.Create([0d, 2, 0, 2, double.NaN], "hours"),
    ReadOnlySeries.Create([5d, 8, 6, 7, 6], "score")
];
var plan = features.Then(Regressors.Ridge(penalty: 1));
var fitted = plan.Fit(scored, Col.Named<double>("score"));
var predictions = fitted.Predict(visits); // about 6.18 and 7.56
```

```fsharp
open Axiotypic.MachineLearning

let scored =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create([| 0.; 2.; 0.; 2.; nan |], "hours"),
        ReadOnlySeries.Create([| 5.; 8.; 6.; 7.; 6. |], "score")
    )

let plan = features.Then(Regressors.Ridge(penalty = 1.))
let fitted = plan.Fit(scored, Col.Named<float>("score"))
let predictions = fitted.Predict visits // about 6.18 and 7.56
```

The plan supports unweighted regression on dense columns.

- `plan.Fit` learns the encoder and fits the coefficients. The frame must include the finite double response.
  Inspect `fitted.Encoder.Schema.Columns` in the order of `fitted.Model.Slopes`. Ridge fits its own intercept. The
  default penalty applies to the slopes alone.
- `fitted.Predict(visits)` returns one prediction per row. Only the predictors are required. An empty frame
  with the right columns gives an empty result. Each prediction is independent of the other rows in the batch.
- `PredictInto` takes a destination with one element per row. Keep it separate from the predictor columns.
  The method leaves the destination unchanged if a check or prediction fails.
- `FrameValidation.CrossValidate` learns a fresh encoder and fits a fresh model per fold. It returns held-out
  predictions in source order. Rows used only for training have a prediction of NaN and do not enter the score.
  `CrossValidateWithModels` also keeps the fitted plans. For a tested row, use its `FoldAssignments` entry to
  index `FoldModels`.
- `FrameValidation.CrossValidateRepeated` accepts `Splits.Repeat` and `Splits.FromRows`. For a forward split, give
  `RowSplit` earlier training rows and later test rows. Omit rows from both lists to leave a gap. Each prediction
  records the repetition, split and source row. Set `ValidationScores.KeepModels` to inspect each fit.

The target and optional `splitKey` must have distinct names and cannot be predictors. A split key only
reserves a column. Use `Splits.GroupKFold` with participant labels to keep visits together. Check targets
before validation, including rows omitted from every split. One failed fit or prediction stops the run.
Use the same `FitOptions.Seed` to reproduce MachineLearning's tensor splits. With multiple workers, any custom
metric or key comparer must support concurrent calls.

For a large input, fit on the training rows once. Call `fitted.Predict(batch)` for each frame that the
importer yields. The [C# and F# batch examples](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/ScoreBatches)
show why the training mean matters when the last batch has no recorded hours.

## Save a fitted predictor

The [saved attendance sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/SavedAttendance)
fits on all five visits and passes the predictor between C# and F#. Both languages can write and read the same
stream. The caller owns the stream. Start reading at the first byte of the file.

This example uses `fitted` and `visits` from above. The new predictions have the same bits as the original ones.

```csharp
using var stream = new System.IO.MemoryStream();
fitted.Save(stream);
stream.Position = 0;
var scores = FittedFrameRidge.Load(stream).Predict(visits);
```

```fsharp
let predictAgain (fitted: FittedFrameRidge) =
    use stream = new System.IO.MemoryStream()
    fitted.Save(stream)
    stream.Position <- 0L
    FittedFrameRidge.Load(stream).Predict(visits)
```

`FittedFrameRidge` implements `IFramePredictor` from Axiotypic.Statistics.Modeling, as a
[saved regression](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Modeling/README.md#predict-from-a-saved-regression)
does. A service can hold either and call `Predict`. `fitted.Inputs` gives the name and type of each column that it needs.

The file keeps the preparation rules, design schema and ridge model. It omits the rows and the target name.
Check `fitted.TrainingData` before sharing. Category keys and sums derived from a few observations can reveal
personal information. Use ordinal text comparisons, with or without case. Saving an unsupported comparer or
duplicate encoded column names throws `NotSupportedException` before writing any bytes.

Both calls accept `SavedFileLimits` from `Axiotypic.Numerics.Serialization`. Set `MaxColumns` for the number of
encoded columns, including each indicator. A corrupt file, unknown version or limit violation during loading
throws `FormatException`. See the [file format](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#the-fields-of-a-frame-predictor).

## Explain a fitted formula with Shapley values

[Run the FormulaShap sample][formula-shap] in C# or F# to compare two predictions.

[formula-shap]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/FormulaShap/README.md

For a 12-year-old in group B, a binomial model predicts a 70% chance of success. Across the nine reference
rows the average is 46.67%. How much of the difference goes to age and how much to group?

The formula includes an interaction. Changing age can have a different effect in each group.
`FormulaShap.Exact` changes the original inputs and calls the fitted schema to rebuild the centered age,
group indicators and their products together. It averages the change from adding each input in each
possible order. The result has one contribution per original input.

### Fit and explain the same rows in C# and F#

Both examples fit the nine rows from the [worked example][worked-example]. Each row records the number of successes in
ten trials. The query needs only the two predictors.

[worked-example]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/shap-plan.md#a-prediction-we-can-check-by-hand

```csharp
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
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

ReadOnlyDataFrame query =
[
    ReadOnlySeries.Create(["B"], name: "group"),
    ReadOnlySeries.Create([12d], name: "age"),
];
var result = FormulaShap.Exact(fit, reference, query, PredictionScale.Probability);
var values = result.GetValues(0);
for (var i = 0; i < values.Length; i++)
{
    Console.WriteLine($"{result.InputNames[i]} {100 * values[i]:F2} percentage points");
}
```

```fsharp
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Regression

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
let result = FormulaShap.Exact(fit, reference, query, PredictionScale.Probability)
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

### Choose what to explain

| Fit | Scale | What the prediction measures |
| --- | --- | --- |
| Gaussian | `Mean` | Mean response |
| Binomial | `Probability` | Probability of success in one trial |
| Binomial | `ExpectedSuccesses` | Probability times the query's number of trials |
| Poisson | `ExpectedCount` | Expected count at the query's exposure or offset, if any |
| Poisson with log exposure | `Rate` | Expected count per unit of exposure |
| Any | `LinearPredictor` | Gaussian mean, log odds or log expected count, including any offset |

Supply one value per query in `offsets` or `exposure` if the fit used that kind of offset. Give exposure in the
original positive units. For `ExpectedSuccesses`, also supply one nonnegative integer in `trials` per query. Each
comparison uses that query's values, including the starting value. Rates use unit exposure, so the model scores
the reference only once across queries. A binomial or Poisson fit loaded without training rows supports the response
scales. Its linear predictor requires the original specification.

Use complete rows with the names, types and levels the fitted schema accepts. Each comparison takes all
remaining inputs from the same reference row. The method gives each reference row equal weight.
It evaluates all subsets, so adding an input doubles the number of subsets. Use `ShapLimits` from
`Axiotypic.MachineLearning.Explainability` to bound the batch size, total predictions and storage.

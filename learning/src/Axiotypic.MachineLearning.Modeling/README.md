# Axiotypic.MachineLearning.Modeling

Use this package from C# or F# to prepare named columns, then fit and validate a ridge regression or a binary
logistic classifier. You can also save a ridge predictor or explain a fitted regression formula.

```shell
dotnet add package Axiotypic.MachineLearning.Modeling
```

The examples build their frames in memory, so they need no import or CSV package. Give every Axiotypic package in a
program the same version. Follow the attendance examples in order in one C# program or F# script.
You can [save a binary classifier](#save-a-binary-classifier) in one language and load it in the other.
The final example about explaining a formula stands alone.

For a .NET 11 browser app, [set `UseMonoRuntime` to `false`][browser]. The MachineLearning packages require CoreCLR
in the browser.

[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app

## Fit a feature plan

The [attendance example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/data-frames.md)
has five training visits and two new ones. Use `Features.Combine` to choose predictors and their order.
A predictor is an input used to predict a response. Here the inputs are the duration and site of a visit.
`Fit` learns how to turn them into numbers. `Transform` applies those rules to new visits, even if the
columns change order. The resulting table of numbers is called a design matrix.

### C#

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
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
open Axiotypic.MachineLearning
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
duration. It gets the training mean, which becomes zero after centering. A two-hour visit gets
`(2 − 1) / sqrt(4/5)`, about 1.118. Site A is the reference. The indicator `site[B]` is 1 for B and 0 for A.

| New visit | `hours` | `site[B]` |
| --- | ---: | ---: |
| A, missing duration | 0 | 0 |
| B, 2 hours | 1.11803398875 | 1 |

Both calls produce the same values. `Transform` returns a dense matrix that owns its data. `TransformInto`
expects one row per visit and `encoder.Schema.ColumnCount` columns. It checks the shape before preparing
values and uses temporary storage for prepared columns. The matrix has no intercept column.

### Reuse the training rules

- Split the rows first. Fit a new encoder on each training split. Each fit keeps the rules and layout without
  retaining the frame. `Fit` accepts an optional finite double `target` and a `splitKey` to check that roles
  use distinct columns. It performs no split or regression. New rows need only the predictors. Both training
  and transformation require at least one row.
- `ImputeMean` accepts doubles. It fills NaN and rejects infinities, categorical codes and an entirely missing
  training column. `Standardize` uses the filled training rows. A constant column has scale one. For example,
  after training on 3 and 3, a new 5 becomes 2.
- `Treatment` follows `Trim` on a string column. It trims supplied keys too. It needs at least two levels
  including the reference and any reserved key. With sites A, B and C and reference A, the two indicators
  are `site[B]` and `site[C]`. Both are zero for A.
- Supply `levels` to keep an indicator for a site absent from a training split. The keys must match any declared
  categories, including their order for ordered categories. Without explicit levels, the encoder uses the declared
  categories (ordinal key order for unordered sets) or first occurrence among training rows.
- Null strings fail. Unseen keys fail unless you supply a new key such as `unknownLevel: "Other"` in C#
  or `unknownLevel = "Other"` in F#. This reserves a final indicator for new rows. Training values still
  have to match the known levels.
- Use the same key comparer on new data. If a sorted set uses the default string order, the encoder keeps
  the training culture. A change of culture then requires an explicit comparer that matches the original
  culture. Custom comparers must keep the same behavior throughout the encoder's lifetime.

Use `encoder.Features` to inspect each branch. `FittedNumericFeature` exposes the fill value and optional
standardizer. `FittedTreatmentFeature` exposes the keys and any reserved key. A column's `TermId` indexes
the branch. The corresponding `CategoricalInput<string>` in `encoder.Schema.Inputs` gives the reference
index. Use the encoder on raw rows. The schema alone skips filling, scaling, trimming and handling unseen keys.

## Predict a yes-or-no outcome

Suppose four visits have a recorded outcome. A value of 1 means the person returned for a follow-up visit.
Use the `hours` and `site` column references from the first example. Fit on these four rows alone. The new
visit has no outcome column and lists the predictors in the opposite order.

```csharp
ReadOnlyDataFrame labeled =
[
    ReadOnlySeries.Create([0d, 2, double.NaN, 2], "hours"),
    ReadOnlySeries.Create(["A", "B", "A", "B"], "site"),
    ReadOnlySeries.Create([0d, 1, 1, 0], "returned")
];
var inputs = Features.Combine(
    hours.ImputeMean().Standardize(),
    site.Trim().Treatment(reference: "A", unknownLevel: "Other"));
var classifier = inputs.Then(Classifiers.Logistic(penalty: 1));
var fit = classifier.Fit(labeled, Col.Named<double>("returned"));

ReadOnlyDataFrame next =
[
    ReadOnlySeries.Create(["C"], "site"),
    ReadOnlySeries.Create([double.NaN], "hours")
];
var logOdds = fit.PredictLogOdds(next);
var probability = fit.PredictProbabilities(next); // about 0.516550
var label = fit.PredictLabels(next); // 1
```

```fsharp
let labeled =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 0.; 2.; nan; 2. |], "hours"),
        ReadOnlySeries.Create([| "A"; "B"; "A"; "B" |], "site"),
        ReadOnlySeries.Create([| 0.; 1.; 1.; 0. |], "returned")
    )

let inputs =
    Features.Combine(
        hours.ImputeMean().Standardize(),
        site.Trim().Treatment(reference = "A", unknownLevel = "Other")
    )

let classifier = inputs.Then(Classifiers.Logistic(penalty = 1.))
let fit = classifier.Fit(labeled, Col.Named<float>("returned"))

let next =
    ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "C" |], "site"), ReadOnlySeries.Create([| nan |], "hours"))

let logOdds = fit.PredictLogOdds(next)
let probability = fit.PredictProbabilities(next) // about 0.516550
let label = fit.PredictLabels(next) // 1
```

The three observed durations average 4/3 hours. The encoder fills the missing duration with that mean, so
the standardized value is zero. Site C did not occur in training. Reserving `Other` gives the new visit the
row `[0, 0, 1]` in the order hours, B, Other. Without that setting the encoder rejects C. The training rows
give no information about a separate effect for Other, so its fitted slope is zero.

The classifier fits a slope for each encoded column and an intercept. The penalty shrinks the slopes and
leaves the intercept unpenalized. For a probability `p` of returning, the log odds are `log(p / (1 - p))`.
By default a probability of at least 0.5 gives label 1. Supply a `LabelRule` to `Classifiers.Logistic` to
change the labels, threshold or decision at a tie. Both labels must occur in training.

Inspect `fit.Encoder` for the learned rules and `fit.Model` for the coefficients. Each prediction call returns
one value per input row. The corresponding `Into` methods write to a buffer of that length. Frame preparation
does not support row weights. A fit that requests them throws `NotSupportedException` before learning any rules.

## Predict visits for a person left out of training

Suppose the first two visits in `labeled` belong to one person and the last two to another. To test how well
the classifier predicts for a new person, keep both visits from each person together. Pass the plan to
`FrameValidation`. Each fold learns the fill value, scale, site levels and coefficients from the other person.
Both outcomes must occur in every training set.

```csharp
int[] people = [10, 10, 20, 20];
var grouped = Splits.GroupKFold(2, people, shuffle: false);
var outcome = Col.Named<double>("returned");
var measures = new ValidationScores(ValidationScore.BrierScore, ValidationScore.Accuracy(classifier.LabelRule))
{
    KeepModels = true
};
var heldOut = FrameValidation.CrossValidate(measures, classifier, labeled, outcome, grouped);
var firstProbability = heldOut.Predictions[0];
var firstModel = heldOut.FoldModels[heldOut.FoldAssignments[0]];
var firstLabel = firstModel.PredictLabels(labeled.SliceRows(0, 1))[0];
```

```fsharp
let people = [| 10; 10; 20; 20 |]
let grouped = Splits.GroupKFold(2, people, shuffle = false)
let outcome = Col.Named<float>("returned")

let measures =
    ValidationScores(ValidationScore.BrierScore, ValidationScore.Accuracy(classifier.LabelRule), KeepModels = true)

let heldOut = FrameValidation.CrossValidate(measures, classifier, labeled, outcome, grouped)
let firstProbability = heldOut.Predictions[0]
let firstModel = heldOut.FoldModels[heldOut.FoldAssignments[0]]
let firstLabel = firstModel.PredictLabels(labeled.SliceRows(0, 1))[0]
```

`Predictions` gives the probability of the positive label in the original row order. The first measure sets
`PooledScore`. Here it is the Brier score, the mean squared difference between each probability and the
observed outcome (1 for the positive label and 0 otherwise). The second measure, `Metrics[1].PooledScore.Value`,
is the fraction of correct decisions under the classifier's label rule.

For the first visit the model gives a probability of about 0.555 and predicts 1. The observed outcome was 0.
In fact, the model gets all four decisions wrong. The Brier score is about 0.345. Two people illustrate how
to keep visits together, but they give little evidence about how well the classifier will predict for others.

Use `measures.WithWeights(weights, WeightUse.ScoreOnly)` to change how much each visit counts in the scores.
Supply one weight per source row. The probabilities stay the same. The encoder cannot fit with weights, so
validation rejects `FitOnly` and `FitAndScore` requests. Validation checks every training set before the first fit.

For repeated validation, pass the measures first and a sequence of splits in place of `grouped`. With only
two people and two folds, the training sets stay the same. With more people, each draw can group them
differently. The seed lets you reproduce the draws.

```csharp
var draws = Splits.Repeat(Splits.GroupKFold(2, people), 5);
var repeated = FrameValidation.CrossValidateRepeated(
    measures, classifier, labeled, outcome, draws, new FitOptions { Seed = 1729 });
```

```fsharp
let draws = Splits.Repeat(Splits.GroupKFold(2, people), 5)

let repeated =
    FrameValidation.CrossValidateRepeated(measures, classifier, labeled, outcome, draws, FitOptions(Seed = 1729UL))
```

Each entry in `repeated.Predictions` records its `Repetition`, `Split`, source `Row` and probability (`Value`).
Look up the training rows in `repeated.Repetitions[repetition].Splits[split].TrainingRows`. If explicit splits
test a row several times in a repetition, the pooled score uses its mean probability. Rows with no test
prediction have a zero entry in `repeated.TestCounts`.

## Fit ridge regression on all five visits

Add the score to predict, called the target, and join the feature plan to a ridge regressor. The model predicts
`intercept + hours slope × standardized hours + site slope × site[B]`. The intercept is the prediction for a visit
of average duration at site A. The site slope is the predicted difference between B and A at the same duration.

For each training visit, the residual is the observed score minus the prediction. Ridge chooses the coefficients
to minimize the sum of squared residuals plus a penalty. Here the penalty is `1 × (hours slope² + site slope²)`.
Increasing the multiplier favors smaller slopes and can reduce overfitting. The units matter because changing a
predictor's scale changes the slope needed for the same prediction.

```csharp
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

The fitted intercept is about 6.182. The slopes are about 0.745 for hours and 0.545 for site B.
The first new visit has two zeros in the matrix, so its prediction is the intercept. The second gets
`6.182 + 0.745 × 1.118 + 0.545`, about 7.56. The plan supports unweighted regression on dense columns.

- `plan.Fit` learns the encoder and fits the coefficients. The frame must include the finite double response.
  Inspect `fitted.Encoder.Schema.Columns` in the order of `fitted.Model.Slopes`. Ridge fits its own intercept. The
  default penalty applies to the slopes alone.
- `fitted.Predict(visits)` returns one prediction per row. Only the predictors are required. An empty frame
  with the right columns gives an empty result. Each prediction is independent of the other rows in the batch.
- `PredictInto` takes a destination with one element per row. Keep it separate from the predictor columns.
  The method leaves the destination unchanged if a check or prediction fails.

For a large input, fit on the training rows once. Call `fitted.Predict(batch)` for each frame that the
importer yields. The [C# and F# batch examples](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/ScoreBatches)
show why the training mean matters when the last batch has no recorded hours.

## Hold out the fifth visit to check the prediction

To see how well the plan predicts a visit it has never seen, repeat the split in the
[attendance sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/Attendance).
An assignment of `-1` keeps a row for training only. The last row belongs to test fold 0. Pass the
unfitted `plan` so the fifth visit has no influence on the learned fill value, scale or coefficients.

```csharp
var split = Splits.FromAssignments([-1, -1, -1, -1, 0]);
var report = FrameValidation.CrossValidateWithModels(
    plan, scored, Col.Named<double>("score"), split, Metrics.RootMeanSquaredError);
var intercept = report.FoldModels[0].Model.Intercept; // 6.25
var prediction = report.Predictions[4]; // 6.25
var error = report.PooledScore; // 0.25
```

```fsharp
let split = Splits.FromAssignments([| -1; -1; -1; -1; 0 |])
let rmse = RegressionMetric(fun y p -> Metrics.RootMeanSquaredError(y, p))
let report = FrameValidation.CrossValidateWithModels(plan, scored, Col.Named<float>("score"), split, rmse)
let intercept = report.FoldModels[0].Model.Intercept // 6.25
let prediction = report.Predictions[4] // 6.25
let error = report.PooledScore // 0.25
```

The four training durations have mean 1 and population standard deviation 1. The fifth visit has
missing hours and site A, so both encoded values are zero. Training on just four visits gives a new
intercept of 6.25. The observed score is 6. Root mean squared error (RMSE) is the square root of the
average squared residual on test rows. With just one test row, it is `sqrt((6 − 6.25)²) = 0.25`.
One visit illustrates the calculation but gives little evidence about performance on future visits.

- `CrossValidate` fits a fresh encoder and regression for each fold. Predictions follow source order.
  Training-only rows get NaN and do not enter the score. `CrossValidateWithModels` also keeps the fitted
  plans. For a tested row, its `FoldAssignments` entry indexes `FoldModels`.
- `PooledScore` applies the metric once to all held-out predictions. `MeanFoldScore` averages the scores
  of the folds, giving a small fold as much weight as a large one.
- `CrossValidateRepeated` accepts `Splits.Repeat` and `Splits.FromRows`. For a forward split, give
  `RowSplit` earlier training rows and later test rows. Omit rows from both lists to leave a gap. Each prediction
  records the repetition, split and source row. Set `ValidationScores.KeepModels` to inspect each fit.

The target and optional `splitKey` must have distinct names and cannot be predictors. A split key only reserves
a column. Use `Splits.GroupKFold` with participant labels to keep visits together. All target values must be finite,
even on omitted rows. A failed fit or prediction stops the run. Set `FitOptions.Seed` to repeat a random split.
With multiple workers, custom metrics and key comparers must support concurrent calls.

## Save a fitted predictor

The [saved attendance sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/SavedAttendance)
fits on all five visits and passes the predictor between C# and F#. Both languages can write and read the same
stream. The caller owns the stream. Start reading at the first byte of the file.

This example saves `fitted`, the model trained on all five visits. The predictions for `visits`
have the same bits after loading.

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

let scores = predictAgain fitted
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

## Save a binary classifier

Use the classifier `fit` and the new visit `next` from the [yes-or-no example](#predict-a-yes-or-no-outcome).
The writer saves the feature order, fill values, scales, site mapping, coefficients and label rule together.
The reader needs only `site` and `hours`. It matches them by name, so either column can come first.

```csharp
using var classifierFile = new System.IO.MemoryStream();
fit.Save(classifierFile);
classifierFile.Position = 0;
var loaded = FittedFrameLogistic.Load(classifierFile);
var logOddsAgain = loaded.PredictLogOdds(next);
var probabilityAgain = loaded.PredictProbabilities(next); // about 0.516550
var labelAgain = loaded.PredictLabels(next); // 1
```

```fsharp
let loadAgain (model: FittedFrameLogistic) =
    use file = new System.IO.MemoryStream()
    model.Save(file)
    file.Position <- 0L
    FittedFrameLogistic.Load(file)

let loaded = loadAgain fit
let logOddsAgain = loaded.PredictLogOdds next
let probabilityAgain = loaded.PredictProbabilities next // about 0.516550
let labelAgain = loaded.PredictLabels next // 1
```

The reader uses the training mean for missing hours and maps C to the reserved level `Other`. If the writer
fitted the classifier without a reserved level, the reader still rejects an unseen site. `loaded.LabelRule`
gives the positive and negative labels, the threshold and which label wins a tie.

Through `IFramePredictor`, `Predict` and `PredictInto` give the positive label's probability. Use
`PredictLabels` for decisions. `loaded.Inputs` lists the required columns. The same stream and size limits
apply as for ridge. Each reader rejects the other model's file. The classifier reports `SavedTrainingData.None`
because the file holds only fitted results. Check category keys for identifying information before sharing it.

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
using System;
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

### Check the contributions by hand

Start with the mean predicted probability across all nine reference rows, 46.667%. Replace one
input at a time with the query value, keeping the remaining values from each reference row.
Average the nine probabilities after each change. With two inputs there are two possible orders.

| Order | After the first change | After both changes |
| --- | ---: | ---: |
| Set age to 12, then group to B | 63.234% | 70% |
| Set group to B, then age to 12 | 50% | 70% |

Age adds about 16.567 percentage points if it enters first and 20 if it enters second. Its Shapley
value is the average, about 18.28 points. Group adds about 3.333 points first or 6.766 second.
Both examples print the contributions in percentage points.

| Original input | Contribution in percentage points |
| --- | ---: |
| age | +18.28 |
| group | +5.05 |

For each query, add the contributions to `BaseValues` to recover `Predictions` up to rounding.
Here `46.67 + 18.28 + 5.05 = 70`. The comparison can combine inputs rarely seen together in real data.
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

If the fit used `offsets` or `exposure`, supply one corresponding value per query. Give exposure in its original
positive units. For `ExpectedSuccesses`, supply a nonnegative integer in `trials` per query. At a probability of 0.70,
25 trials give 17.5 expected successes, the average over many such experiments.

The query's trial count, offset or exposure applies even to the starting value. Rates use unit exposure, so the
method can reuse the base value across queries. A binomial or Poisson fit loaded without training rows supports
the response scales. Its linear predictor requires the original specification.

Use complete rows with the names, types and levels the fitted schema accepts. Each comparison takes all
remaining inputs from the same reference row. The method gives each reference row equal weight.

For `p` original inputs the method evaluates all `2^p` subsets. It keeps `p²` running totals, one per input and
position in an order. Each subset mean contributes its rounding remainder, so even means that round to the same
`double` can give a nonzero change. This example scores 28 rows in total. There are nine reference rows, nine with
only age replaced, nine with only group replaced and one complete query.

`result.EvaluationCount` counts rows scored and `result.BatchCount` counts prediction calls. Use `ShapLimits` from
`Axiotypic.MachineLearning.Explainability` to bound the batch size, total predictions and storage.

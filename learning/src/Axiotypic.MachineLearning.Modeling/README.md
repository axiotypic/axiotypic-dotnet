# Axiotypic.MachineLearning.Modeling

A data frame is a table with named columns. Each row is an observation, such as a visit to a site.
The **response** is the value you want to predict, such as the visitor's score. The **predictors** are the
inputs available when you make the prediction, such as the site and the duration of the visit.

Use this package from C# or F# to fit, validate and save a model or explain a prediction.

- To **predict a yes-or-no outcome**, fit a [logistic classifier](#predict-a-yes-or-no-outcome). It estimates
  the probability of one outcome and uses a threshold to choose a label. If one kind of mistake costs more than the
  other, [choose the threshold](#choose-a-penalty-and-a-decision-threshold) from held-out probabilities.
- To **predict one of several outcomes**, declare the classes and fit a
  [classifier that estimates one probability for each](#predict-one-of-several-outcomes).
- To **predict a numeric response**, choose the input columns, fit a ridge regression and check it on rows
  left out of training. Save the fitted predictor to apply the same rules to new data.
- To **explain a prediction**, use [Shapley values](#explain-a-fitted-formula-with-shapley-values) with a
  Gaussian, binomial or Poisson regression formula fitted by `Axiotypic.Statistics.Regression`.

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
Each rule for preparing a predictor is called a branch.

1. `Features.Combine` creates a plan. It specifies how to fill gaps in the durations and how to code the sites.
2. `Fit` learns the values those rules need from the training visits. The result is called an encoder.
3. `Transform` uses that encoder to turn new visits into a table of numbers called a design matrix.
   It finds the predictors by name, even if the new frame lists them in a different order.

### C#

```csharp
using System.Linq;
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
expects one row per visit and `encoder.Columns.Count` columns. Here the four elements of `buffer`
hold the first row followed by the second. The method checks the shape before preparing values and uses
temporary storage for prepared columns. The matrix has no intercept column.

Filling gaps with the mean is called **mean imputation**. It gives the same result for a missing duration
as for a recorded duration of one hour. It also affects the scale. The four measured durations have a
population standard deviation of 1 hour. Adding the filled value leaves the sum of squared distances unchanged
but divides it by five instead of four. The new standard deviation is about 0.894 hours.

### Reuse the training rules

- Split the rows first. Fit a new encoder on each training split. Each fit keeps the rules and layout without
  retaining the frame. `Fit` accepts an optional finite double `target` and a `splitKey` to check that roles
  use distinct columns. It performs no split or regression. New rows need only the predictors. Both training
  and transformation require at least one row.
- `ImputeMean` accepts doubles. It fills NaN and rejects infinities, categorical codes and an entirely missing
  training column. `Standardize` uses the filled training rows. A constant column has scale one. For example,
  after training on 3 and 3, a new 5 becomes 2. `ImputeMedian` and the
  [other scaling rules](#prepare-a-column-with-a-few-extreme-values) follow the same checks.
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

### Trace an encoded column to its input

A single input can supply several indicators. To find the branch that produced a column, use the column's
zero-based `TermId` as an index into `encoder.Features`. The first branch in this plan handles hours.
The second handles site names.

```csharp
var duration = (FittedNumericFeature)encoder.Features[0];
double fill = duration.FillValue; // 1 hour
double scale = duration.Standardizer!.Scales[0]; // about 0.894 hours

var columnNames = encoder.Columns.Select(column => column.DisplayName).ToArray(); // hours, site[B]
var siteColumn = encoder.Columns[1];
var location = (FittedTreatmentFeature)encoder.Features[siteColumn.TermId];
var keys = location.Levels.Keys; // A, B
var reference = location.ReferenceLevel; // A

// Pass the raw visits. The encoder fills, scales and trims them.
var encodedVisits = encoder.Transform(visits);
var siteB = encodedVisits[1, siteColumn.Index]; // 1, because the second visit is at site B
```

```fsharp
let duration = encoder.Features[0] :?> FittedNumericFeature
let fill = duration.FillValue // 1 hour
let scale = (nonNull duration.Standardizer).Scales[0] // about 0.894 hours

let columnNames = [| for column in encoder.Columns -> column.DisplayName |] // hours, site[B]
let siteColumn = encoder.Columns[1]
let location = encoder.Features[siteColumn.TermId] :?> FittedTreatmentFeature
let keys = location.Levels.Keys // A, B
let reference = location.ReferenceLevel // A

// Pass the raw visits. The encoder fills, scales and trims them.
let encodedVisits = encoder.Transform visits
let siteB = encodedVisits[1, siteColumn.Index] // 1., because the second visit is at site B
```

Only a branch fitted with `Standardize` exposes a `Standardizer`. It covers one column, so its scale is at index 0.
Use `duration.Center` and `duration.Scale` with any scaling rule. Without scaling they are 0 and 1.

- **Columns.** `encoder.Columns` lists the encoded columns in the order of a fitted model's slopes. Ridge and binary
  logistic regression have one slope for each column, at `fitted.Model.Slopes[column.Index]`. Multinomial logistic
  regression has one row of slopes for each class, so the slope for class `k` is `fitted.Model.Slopes[k, column.Index]`.
  Intercepts are separate.
- **Reference level.** `ReferenceLevel` is the site that the indicators are compared with. The site keys include it, even
  though it has no indicator. In ridge regression, the slope of `site[B]` is the prediction at site B minus the prediction
  at site A for the same hours.
- **Unknown level.** `UnknownLevel` is the fallback for keys outside the fitted levels, or null if there is none. It is
  never the reference, and it has an indicator of its own. A site that you declare in `levels` keeps its own indicator
  even if no training row has it. With levels A and B, reference A and fallback `Other`, training on site A alone still
  encodes B as `[1, 0]`. Only an undeclared site such as C becomes `[0, 1]`.
- **Raw rows.** Pass them to `encoder.Transform`. `encoder.Schema.Transform` expects values that are already prepared. It
  skips filling, scaling, trimming and handling unseen keys, and can give wrong numbers without an error. For example,
  train `Standardize` on 0 and 2, whose mean and population standard deviation are both 1. The encoder turns a new 3
  into `(3 − 1) / 1`, which is 2. The schema returns 3.

### Prepare a column with a few extreme values

Suppose four visits lasted 1, 3, 5 and 7 hours and a fifth lasted 90. The mean is 21.2 hours, longer than four of the
five visits. The **median** is the middle value in sorted order. Here it is 5 hours. `ImputeMedian` fills gaps with it.

`ScaleByInterquartileRange` then describes each duration by its distance from the median. It divides by the distance
between the **quartiles**, the values a quarter and three quarters of the way through the sorted column. Here they are 3
and 7, so the scale is 4 hours.

```csharp
ReadOnlyDataFrame skewed = [ReadOnlySeries.Create([1d, 3, 5, 7, 90], "hours")];
ReadOnlyDataFrame later = [ReadOnlySeries.Create([double.NaN, 9d, 90], "hours")];
var typical = Features.Combine(hours.ImputeMedian().ScaleByInterquartileRange()).Fit(skewed);
var byQuartiles = typical.Transform(later); // 0, 1 and 21.25

var hoursRule = (FittedNumericFeature)typical.Features[0];
var numbers = (hoursRule.FillValue, hoursRule.Center, hoursRule.Scale); // 5, 5 and 4 hours
var byRange = Features.Combine(hours.ImputeMedian().ScaleByRange()).Fit(skewed).Transform(later);
// About 0.045, 0.090 and 1
```

```fsharp
let skewed = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 1.; 3.; 5.; 7.; 90. |], "hours"))
let later = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| nan; 9.; 90. |], "hours"))
let typical = Features.Combine(hours.ImputeMedian().ScaleByInterquartileRange()).Fit(skewed)
let byQuartiles = typical.Transform later // 0, 1 and 21.25

let hoursRule = typical.Features[0] :?> FittedNumericFeature
let numbers = hoursRule.FillValue, hoursRule.Center, hoursRule.Scale // 5, 5 and 4 hours
let byRange = Features.Combine(hours.ImputeMedian().ScaleByRange()).Fit(skewed).Transform later
// About 0.045, 0.090 and 1
```

Choose one way to fill gaps and at most one way to scale. Every scaling rule computes `(filled value − Center) / Scale`.
The encoder can retain more precision than the reported `Center` and `Scale`, for example when the median lies between
two adjacent doubles. Use `Transform` to apply the fitted rule.

| Rule | `Center` | `Scale` | These five visits |
| --- | --- | --- | --- |
| `Standardize` | Mean | Population standard deviation | 21.2 and about 34.5 |
| `ScaleByRange` | Minimum | Maximum minus minimum | 1 and 89 |
| `ScaleByInterquartileRange` | Median | Upper quartile minus lower quartile | 5 and 4 |

- **The order is fixed.** Fitting finds the fill value from the recorded training values, fills the gaps, then finds the
  center and scale from all the filled rows. If a sixth visit had no recorded duration, `ImputeMedian` would fill it
  with 5. The column would be 1, 3, 5, 5, 7 and 90, its quartiles 3.5 and 6.5, and the scale 3. Filling with the median
  never moves the quartiles apart. Filling with the mean can move them either way.
- **Quartiles can fall between two values.** Count positions in the sorted column from zero. The lower quartile of `n`
  values is at position `(n − 1) / 4` and the upper quartile at `3(n − 1) / 4`. For six values these are 1.25 and 3.75.
  Position 1.25 is a quarter of the way from 3 to 5, which gives 3.5. This is `QuantileMethod.Linear` in
  `Axiotypic.Statistics` and the default in NumPy and R.
- **A constant column has scale one** under every rule.
- **Equal quartiles in a column that varies cause an error.** `ScaleByInterquartileRange` throws `ArgumentException` and
  names the column. Choose another rule for it. The quartiles are equal when one value fills every sorted position from
  the lower quartile to the upper one. More than half the rows must then share that value, but that alone is not enough.
  Durations of 0, 0, 0, 0 and 100 have equal quartiles. Add a gap that `ImputeMean` fills with 20, and the quartiles
  become 0 and 15.
- **Nothing limits a new value.** `ScaleByRange` maps the training minimum to 0 and the maximum to 1. A new visit of 179
  hours would become 2.

**Median or mean?** Think about why values are missing. If short visits often go unrecorded and long ones never do, the
median is closer to the missing durations. If every visit is equally likely to lack a record, some of the gaps stand for
long visits. The mean allows for those and can predict better.

**What scaling cannot do.** The 90-hour visit stays in the data and can still pull a regression line toward it. In ridge
and logistic regression, dividing by a larger number makes the penalty shrink the slope more. With one column, a
different penalty has the same effect. With several columns and one penalty, the rule also decides which slopes shrink
most. Extreme values raise the standard deviation and the range, but hardly change the distance between the quartiles.
So `ScaleByInterquartileRange` shrinks the slope of such a column less, which helps if the column matters and does harm
if it does not. Choose the penalty again after you change the scaling rule, and compare plans on [held-out
rows](#hold-out-the-fifth-visit-to-check-the-prediction).

## Predict a yes-or-no outcome

Suppose four visits have a recorded outcome. A value of 1 means the person returned for a follow-up visit.
This is the positive label, the event whose probability the classifier estimates. A value of 0 means no return.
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

### Read the three outputs

Logistic regression fits an intercept and one slope per encoded column. It favors a high probability for the outcome
recorded in each training row. The penalty shrinks the slopes and leaves the intercept unpenalized. For the new visit,
both known predictors contribute zero and the slope for Other is zero. That leaves the intercept.

1. **Log odds.** The intercept is about 0.06622. This is the natural logarithm of the odds of returning.
   The odds are `exp(0.06622) ≈ 1.06846`, about 107 visits followed by a return for every 100 without one.
2. **Probability.** Divide the odds by one plus the odds. Here `1.06846 / (1 + 1.06846) ≈ 0.51655`,
   so the model estimates a 52% chance of returning.
3. **Label.** By default a probability of at least 0.5 gives label 1. A threshold of 0.6 would give label 0
   for this visit. Choosing a different threshold leaves the probability unchanged.

Pass a `LabelRule` to `Classifiers.Logistic` to choose the labels, threshold and decision at a tie.
Both labels must occur in training. For example, to estimate the probability of no return, choose 0 as
the positive label and 1 as the negative label before fitting.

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

For the first visit the classifier trains on visits 3 and 4. Only visit 4 has a recorded duration, so the
fill value for this fold is 2 hours. The first visit gets a return probability of about 0.555. The observed
outcome was 0, so this visit contributes `(0.555 − 0)² ≈ 0.308` to the sum of squared errors.

| Visit | Person | Observed outcome | Predicted probability | Predicted label | Squared error |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 10 | 0 | 0.555 | 1 | 0.308 |
| 2 | 10 | 1 | 0.445 | 0 | 0.308 |
| 3 | 20 | 1 | 0.461 | 0 | 0.291 |
| 4 | 20 | 0 | 0.686 | 1 | 0.471 |

The Brier score averages the four squared errors. It is about 0.345. Lower is better, with zero for perfect
probabilities. Accuracy is zero because the classifier gets all four decisions wrong at the default threshold. Two
people illustrate the calculation but tell us little about how well the classifier will predict for others.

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

## Choose a penalty and a decision threshold

Suppose a clinic phones the people it expects to miss their next visit. An unneeded call, a false alarm, costs one
unit. A missed visit that nobody expected costs four. The clinic must choose a penalty for the classifier and a
threshold that turns its probabilities into calls.

Choosing both on the rows used to score them makes the cost look too low. Pass a list of plans and a cost to
`FrameValidation.EvaluateThreshold`. The outer split sets some people aside in turn. For each group set aside:

1. An inner split of the other people gives held-out probabilities for every plan.
2. The search tries each of those probabilities as the threshold. It also tries calling nobody and calling everybody.
   It keeps the plan and rule with the lowest cost.
3. The winning plan learns again from all the other people.
4. The chosen rule makes one decision for each visit by the people set aside.

Every fit, inner or outer, learns its fill value, scale and site levels from its own training rows. Trying another
threshold needs no new fit. These twelve invented visits by six people show the calculation.

```csharp
int[] visitor = [1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6];
double[] missedNext = [0, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 1];
ReadOnlyDataFrame history =
[
    ReadOnlySeries.Create(visitor, "person"),
    ReadOnlySeries.Create([3, 1.5, 0.5, 2, 2.5, 3.5, 4, 2.5, 3.5, 4, 4, double.NaN], "hours"),
    ReadOnlySeries.Create(["B", "A", "B", "A", "B", "A", "B", "A", "A", "B", "A", "A"], "site"),
    ReadOnlySeries.Create(missedNext, "missed")
];
var missed = Col.Named<double>("missed");
var person = Col.Named<int>("person");
FrameLogisticPlan[] candidates =
[
    inputs.Then(Classifiers.Logistic(penalty: 0.1)),
    inputs.Then(Classifiers.Logistic(penalty: 1))
];
var rule = new LabelRule();
var search = new ThresholdSearch(ValidationScore.TotalCost(rule, falsePositiveCost: 1, falseNegativeCost: 4));
var byPerson = Splits.GroupKFold(3, visitor, shuffle: false);
var nested = FrameValidation.EvaluateThreshold(
    candidates, history, missed, byPerson,
    rows => Splits.GroupKFold(2, rows.Select(row => visitor[row]).ToArray(), shuffle: false),
    search, splitKey: person);
var counts = Metrics.DecisionsFromLabels(missedNext, nested.Decisions.ToArray(), rule);
var cost = nested.Outer.PooledScore; // 5, from counts.FalsePositives = 1 and counts.FalseNegatives = 1
```

```fsharp
let visitor = [| 1; 1; 2; 2; 3; 3; 4; 4; 5; 5; 6; 6 |]
let missedNext = [| 0.; 1.; 1.; 1.; 0.; 0.; 0.; 0.; 0.; 0.; 0.; 1. |]

let history =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create(visitor, "person"),
        ReadOnlySeries.Create([| 3.; 1.5; 0.5; 2.; 2.5; 3.5; 4.; 2.5; 3.5; 4.; 4.; nan |], "hours"),
        ReadOnlySeries.Create([| "B"; "A"; "B"; "A"; "B"; "A"; "B"; "A"; "A"; "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create(missedNext, "missed")
    )

let missed = Col.Named<float>("missed")
let person = Col.Named<int>("person")

let candidates =
    [ inputs.Then(Classifiers.Logistic(penalty = 0.1)); inputs.Then(Classifiers.Logistic(penalty = 1.)) ]

let rule = LabelRule()
let search = ThresholdSearch(ValidationScore.TotalCost(rule, falsePositiveCost = 1., falseNegativeCost = 4.))
let byPerson = Splits.GroupKFold(3, visitor, shuffle = false)

let inner (rows: System.Collections.Generic.IReadOnlyList<int>) =
    let groups = [| for row in rows -> visitor[row] |]
    Splits.GroupKFold(2, groups, shuffle = false) :> ValidationSplit

let nested =
    FrameValidation.EvaluateThreshold(candidates, history, missed, byPerson, inner, search, splitKey = person)

let decisions = Seq.toArray nested.Decisions
let counts = Metrics.DecisionsFromLabels(ReadOnlySpan missedNext, ReadOnlySpan decisions, rule)
let cost = nested.Outer.PooledScore // 5, from counts.FalsePositives = 1 and counts.FalseNegatives = 1
```

The inner function receives the source rows of the outer training set. Use them to look up each person. Return a split
that numbers those rows from zero.

| People set aside | Chosen penalty | Chosen threshold | False alarms | Misses | Cost |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1 and 4 | 0.1 | 0.596 | 1 | 0 | 1 |
| 2 and 5 | 1 | 0.237 | 0 | 0 | 0 |
| 3 and 6 | 0.1 | 0.471 | 0 | 1 | 4 |

The costs add up to 5. A threshold of 0.5 on the same held-out probabilities gives one false alarm and two misses, at a
cost of 9. Twelve visits are too few to show how much a chosen threshold would save in practice.

`nested.Selections[i]` holds the choice of outer fold `i` and every cost it compared. `nested.ProbabilityModels[i]` is
the classifier fitted to that fold's training rows. Both `nested.Outer.Predictions` and `nested.Decisions` follow the
order of the source rows. They hold NaN for a row used only for training.

Folds can choose different plans and thresholds. The total estimates the cost of the whole procedure, including the
choice. To get one classifier to use, call `SelectThreshold` on all the visits.

```csharp
var chosen = FrameValidation.SelectThreshold(candidates, history, missed, byPerson, search, splitKey: person);
double[] chance = chosen.PredictProbabilities(next); // about 0.343
double[] call = chosen.PredictLabels(next); // 1

using var chosenFile = new System.IO.MemoryStream();
chosen.Save(chosenFile);
chosenFile.Position = 0;
var loadedChoice = FittedFrameLogistic.Load(chosenFile);
double[] laterChance = loadedChoice.PredictProbabilities(next); // the same probability
double[] laterCall = loadedChoice.PredictLabels(next); // 1
```

```fsharp
let chosen = FrameValidation.SelectThreshold(candidates, history, missed, byPerson, search, splitKey = person)
let chance = chosen.PredictProbabilities next // about 0.343
let call = chosen.PredictLabels next // 1

let loadedChoice =
    use file = new System.IO.MemoryStream()
    chosen.Save file
    file.Position <- 0L
    FittedFrameLogistic.Load file

let laterChance = loadedChoice.PredictProbabilities next // the same probability
let laterCall = loadedChoice.PredictLabels next // 1
```

Both penalties reach a cost of 1 on the pooled probabilities, so the first in the list wins. Its threshold is about
0.268. The cost of 1 is lower than the 5 above because these same visits chose the rule. Report the 5.

`next` is the visit from the [yes-or-no example](#predict-a-yes-or-no-outcome), with a new site and no duration. Its
probability of a missed visit is about 0.343. That is above 0.268, so the chosen rule gives label 1 and the clinic
phones. Call `PredictProbabilities`, `PredictLabels` and `Save` on `chosen`, so that the labels and the saved file use the
chosen rule. `FittedFrameLogistic.Load` reads the file and restores that rule.

To inspect the fitted classifier, read `chosen.ProbabilityModel`. It gives the same probabilities but keeps the rule of
its plan. Its own `PredictLabels` uses 0.5 and gives label 0, and a file from its own `Save` does the same.

List the plans in order of preference, because the first one wins a tie. They can differ in their columns as well as
their penalty, but must share both labels. Use `search.WithWeights(weights, WeightUse.ScoreOnly)` to weight the decisions.

## Predict one of several outcomes

Suppose the clinic wants to know if a person will arrive on time, arrive late or miss the visit. Each visit has one
text label. Declare the labels, which are the classes, in the order you want for the results. The classifier never
collects them from the rows, so no fold can lose or move a class. The match is exact, including case and spaces.

This example adds the labels to the twelve visits above, and compares three penalties on people left out of training.

```csharp
string[] arrivals =
[
    "late", "missed", "missed", "missed", "late", "on time",
    "on time", "late", "on time", "on time", "on time", "missed"
];
var arrivalHistory = history.WithColumn(ReadOnlySeries.Create(arrivals, "arrival"));
var arrival = Col.Named<string>("arrival");
var classes = new ClassLabels("on time", "late", "missed");
FrameMultinomialLogisticPlan[] arrivalPlans =
[
    inputs.Then(Classifiers.MultinomialLogistic(classes, penalty: 1)),
    inputs.Then(Classifiers.MultinomialLogistic(classes, penalty: 0.1)),
    inputs.Then(Classifiers.MultinomialLogistic(classes, penalty: 0.01))
];
var logLoss = new ValidationScores(ValidationScore.LogLoss);
var best = FrameValidation.SelectBest(
    logLoss, arrivalPlans, arrivalHistory, arrival, byPerson, splitKey: person);
var chosenPenalty = arrivalPlans[best.BestIndex].Classifier.Penalty; // 0.1
var firstLate = best.Best.Probabilities[0, 1]; // about 0.559

var chances = best.Model.PredictProbabilities(next); // about 0.198, 0.377 and 0.424
var likeliest = best.Model.PredictLabels(next)[0]; // "missed"
```

```fsharp
let arrivals =
    [| "late"; "missed"; "missed"; "missed"; "late"; "on time"
       "on time"; "late"; "on time"; "on time"; "on time"; "missed" |]

let arrivalHistory = history.WithColumn(ReadOnlySeries.Create(arrivals, "arrival"))
let arrival = Col.Named<string>("arrival")
let classes = ClassLabels("on time", "late", "missed")

let arrivalPlans =
    [ for penalty in [ 1.; 0.1; 0.01 ] -> inputs.Then(Classifiers.MultinomialLogistic(classes, penalty = penalty)) ]

let logLoss = ValidationScores ValidationScore.LogLoss

let best =
    FrameValidation.SelectBest(logLoss, arrivalPlans, arrivalHistory, arrival, byPerson, splitKey = person)

let chosenPenalty = arrivalPlans[best.BestIndex].Classifier.Penalty // 0.1
let firstLate = best.Best.Probabilities[ReadOnlySpan<nativeint> [| 0n; 1n |]] // about 0.559

let chances = best.Model.PredictProbabilities next // about 0.198, 0.377 and 0.424
let likeliest = best.Model.PredictLabels(next)[0] // "missed"
```

The log loss of a visit is minus the natural logarithm of the probability that the classifier gave to what happened. A
probability of 1 costs nothing and one of 0.059 costs about 2.8. The score of a plan is the mean over the visits.

| Penalty | Mean log loss |
| ---: | ---: |
| 1 | 0.780 |
| 0.1 | 0.631 |
| 0.01 | 0.937 |

The plan with penalty 0.1 has the lowest score, so `SelectBest` fits it again to all twelve visits. For comparison, a
probability of 1/3 for every class would score `ln(3) ≈ 1.099`. The first plan wins a tie, so put the one you prefer
first. The score of the winner is a little too good, because the same visits chose it. To estimate how well it predicts,
keep some people out of the search and score their visits with `best.Model`.

Each row of `best.Best.Probabilities` belongs to one visit, and its columns follow the declared classes. A probability
comes from the fold whose training rows did not include that person. These are three of the twelve visits:

| Visit | Person | Observed | On time | Late | Missed | Predicted |
| ---: | ---: | --- | ---: | ---: | ---: | --- |
| 1 | 1 | late | 0.351 | 0.559 | 0.090 | late |
| 3 | 2 | missed | 0.000 | 0.788 | 0.212 | late |
| 8 | 4 | late | 0.066 | 0.059 | 0.875 | missed |

The label is the class with the largest probability. In an exact tie, the class declared first wins. Nine of the twelve
labels in `best.Best.PredictedLabels` are right. `best.Best.CountDecisions()` counts each pair of an observed and a
predicted class.

People 2 and 5 are tested together and neither was ever late. The classifier still gives each of their visits a
probability of being late, because the other four people were late three times. A training set must contain every class.
If one does not, validation names the fold and the class before the first fit.

To fit a single plan, call `Fit` with the text column. To score one, call `FrameValidation.CrossValidate`. It gives the
same kind of result as `best.Best`. Repeated validation does not take a plan for several classes.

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

The fitted intercept is about 6.182. The first new visit has two zeros in the matrix, so its prediction
is the intercept. The second gets `6.182 + 0.745 × 1.118 + 0.545`, about 7.56.

| Encoded column | Fitted slope | Interpretation with the other predictor fixed |
| --- | ---: | --- |
| `hours` | 0.745 | An extra training standard deviation of duration adds about 0.745 points. |
| `site[B]` | 0.545 | The model predicts about 0.545 points more at B than at A. |

To express the hours slope per hour, divide by the training scale. One extra hour corresponds to
`0.745 / 0.894 ≈ 0.83` points. These differences describe predictions from this model. They do not show
that staying longer or changing sites would cause a score to rise.

The plan supports unweighted regression on dense columns.

- `plan.Fit` learns the encoder and fits the coefficients. The frame must include the finite double response.
  Inspect `fitted.Encoder.Columns` in the order of `fitted.Model.Slopes`. Ridge fits its own intercept. The
  default penalty applies to the slopes alone.
- `fitted.Predict(visits)` returns one prediction per row. Only the predictors are required. An empty frame
  with the right columns gives an empty result. Each prediction is independent of the other rows in the batch.
- `PredictInto` takes a destination with one element per row. Keep it separate from the predictor columns.
  The method leaves the destination unchanged if a check or prediction fails.

### Predict at a new site

The original plan rejects site C. To allow new sites, reserve a key when building the plan and fit it
on the same five visits. The new indicator `site[Other]` is zero in every training row. Its slope cannot
improve any training prediction, and any nonzero slope would add a penalty. Ridge therefore sets it to zero.

```csharp
var openPlan = Features.Combine(
    hours.ImputeMean().Standardize(),
    site.Trim().Treatment("A", ["A", "B"], unknownLevel: "Other"));
var openFit = openPlan.Then(Regressors.Ridge(1)).Fit(scored, Col.Named<double>("score"));
ReadOnlyDataFrame newSite =
[
    ReadOnlySeries.Create([1d], "hours"),
    ReadOnlySeries.Create(["C"], "site")
];
double[] output = new double[1];
openFit.PredictInto(newSite, output); // about 6.182
```

```fsharp
let openPlan =
    Features.Combine(
        hours.ImputeMean().Standardize(),
        site.Trim().Treatment("A", [| "A"; "B" |], unknownLevel = "Other")
    )

let openFit = openPlan.Then(Regressors.Ridge(1.)).Fit(scored, Col.Named<float>("score"))

let newSite =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 1. |], "hours"),
        ReadOnlySeries.Create([| "C" |], "site")
    )

let output = Array.zeroCreate<float> 1
openFit.PredictInto(newSite, output) // about 6.182
```

For a one-hour visit the encoder writes `[0, 0, 1]` for site C and `[0, 0, 0]` for site A. Both
predictions equal the intercept. The data give us no evidence about a difference between C and A.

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
  of the folds, giving a small fold as much weight as a large one. Even equally sized folds can give
  different summaries. Consider two folds with one test row each and errors of 0 and 4. The mean fold
  score is `(0 + 4) / 2 = 2`. Pooling first gives `sqrt((0² + 4²) / 2) ≈ 2.83`.

For this plan, `CrossValidate` and `CrossValidateWithModels` take a function, so the report calls the score `Score`. To
name one or more measures, use `CrossValidateRepeated` with one repetition. It holds out the same rows here, because the
split fixes them. For a split that shuffles, also pass the seed of the first run: `new FitOptions { Seed = report.Seed }`.

```csharp
var measures = new ValidationScores(ValidationScore.RootMeanSquaredError, ValidationScore.MeanAbsoluteError)
{
    KeepModels = true
};
var once = FrameValidation.CrossValidateRepeated(
    plan, scored, Col.Named<double>("score"), Splits.Repeat(split, 1), measures);
var run = once.Repetitions[0];
var absoluteError = run.Metrics[1].PooledScore.Value; // 0.25
var sameIntercept = run.FoldModels[0].Model.Intercept; // 6.25
```

```fsharp
let measures =
    ValidationScores(ValidationScore.RootMeanSquaredError, ValidationScore.MeanAbsoluteError, KeepModels = true)

let once =
    FrameValidation.CrossValidateRepeated(
        plan,
        scored,
        Col.Named<float>("score"),
        Splits.Repeat(split, 1),
        measures
    )

let run = once.Repetitions[0]
let absoluteError = run.Metrics[1].PooledScore.Value // 0.25
let sameIntercept = run.FoldModels[0].Model.Intercept // 6.25
```

The target and optional `splitKey` must have distinct names and cannot be predictors. A split key only reserves
a column. Use `Splits.GroupKFold` with participant labels to keep visits together. All target values must be finite,
even on omitted rows. A failed fit or prediction stops the run. Set `FitOptions.Seed` to repeat a random split.
With multiple workers, custom metrics and key comparers must support concurrent calls.

### Test on later visits

Suppose the five visits occurred on five consecutive days and you want to predict the next two visits.
`Splits.Forward` uses earlier days for training. Give it one time per row in increasing order, allowing
ties. The sizes and step count distinct time points, so visits on the same day stay together.

```csharp
int[] days = [1, 2, 3, 4, 5];
var windows = Splits.Forward(days, initialTrainingSize: 2, testSize: 2, step: 1);
var forward = FrameValidation.CrossValidateRepeated(plan, scored, Col.Named<double>("score"), windows);
int count = forward.TestCounts[3]; // 2
double pooled = forward.MeanPooledScore; // about 0.122
```

```fsharp
let days = [| 1; 2; 3; 4; 5 |]
let windows = Splits.Forward(days, initialTrainingSize = 2, testSize = 2, step = 1)
let forward = FrameValidation.CrossValidateRepeated(plan, scored, Col.Named<float>("score"), windows)
let count = forward.TestCounts[3] // 2
let pooled = forward.MeanPooledScore // about 0.122
```

The one-day step makes the test sets overlap. The second fit uses one more day of training data, so
the same visit on day 4 has two predictions. The later fit can use the score from day 3.

| Split | Training days | Test days | Predictions in test order |
| ---: | --- | --- | --- |
| 0 | 1, 2 | 3, 4 | 5.857, 7.143 |
| 1 | 1, 2, 3 | 4, 5 | 7.162, 6.027 |

`forward.Predictions` has four entries. Each records the repetition, split, zero-based source row and
predicted value. Day 4 is row 3. Each split scores its own prediction for that day. To compute the pooled
score for this repetition, the method first averages the two predictions for day 4, giving about 7.153.
Each tested visit then counts once. Using the three predictions before rounding gives a pooled RMSE of
about 0.122. Repeated predictions of the same visit are dependent.

These splits assume that each score is available the next day. If scores take longer to arrive, use the `gap`
argument of `Splits.Forward` to omit time points between training and testing. With a gap of one day, the first
fit still uses days 1 and 2 but now predicts days 4 and 5.

Use `Splits.FromRows` to choose the exact training and test rows. When rows are independent and order does
not matter, `Splits.Repeat(Splits.KFold(2), 10)` shuffles the rows ten times. Each time, the two folds take
turns as the test set. Each repetition contributes equally to `MeanPooledScore`. Set `ValidationScores.KeepModels`
to inspect the fits in each repetition.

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

`FittedFrameRidge` and a [saved regression][saved-regression] both implement `IFramePredictor` from
`Axiotypic.Statistics.Modeling`. A service can call `Predict` on either one. `fitted.Inputs` gives the name
and type of each column it needs.

[saved-regression]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/predict-from-a-saved-regression.html

The file keeps the preparation rules, design schema and ridge model. It omits the rows and the target name.
Check `fitted.TrainingData` before sharing. `Derived` means the file also keeps information such as sums of
products. Even with `None`, fitted results such as category names and fill values can reveal information about
individuals. Use ordinal text comparisons, with or without case. Saving an unsupported comparer or duplicate
encoded column names throws `NotSupportedException` before writing any bytes.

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
gives the positive and negative labels, the threshold and which label wins a tie. A classifier saved from a
[chosen threshold](#choose-a-penalty-and-a-decision-threshold) loads with that threshold.

Through `IFramePredictor`, `Predict` and `PredictInto` give the positive label's probability. Use
`PredictLabels` for decisions. `loaded.Inputs` lists the required columns. The same stream and size limits
apply as for ridge. Each reader rejects the other model's file. The classifier reports `SavedTrainingData.None`
because the file holds only fitted results. Check category keys for identifying information before sharing it.

## Save a classifier for several classes

`best.Model` from the [example with three outcomes](#predict-one-of-several-outcomes) saves in the same way. The file
holds the preparation rules, the classes in the declared order and the scores for each class.

```csharp
using var arrivalFile = new System.IO.MemoryStream();
best.Model.Save(arrivalFile);
arrivalFile.Position = 0;
var arrivalModel = FittedFrameMultinomialLogistic.Load(arrivalFile);
var lateColumn = arrivalModel.Classes.IndexOf("late"); // 1
var chancesAgain = arrivalModel.PredictProbabilities(next); // about 0.198, 0.377 and 0.424
var likeliestAgain = arrivalModel.PredictLabels(next)[0]; // "missed"
```

```fsharp
let loadArrivals (model: FittedFrameMultinomialLogistic) =
    use file = new System.IO.MemoryStream()
    model.Save(file)
    file.Position <- 0L
    FittedFrameMultinomialLogistic.Load(file)

let arrivalModel = loadArrivals best.Model
let lateColumn = arrivalModel.Classes.IndexOf "late" // 1
let chancesAgain = arrivalModel.PredictProbabilities next // about 0.198, 0.377 and 0.424
let likeliestAgain = arrivalModel.PredictLabels(next)[0] // "missed"
```

The columns of the probabilities keep their order, and the class declared first still wins an exact tie. The loaded
classifier predicts from exactly the same numbers. The last digits of a probability can still depend on the processor,
the version of .NET and the other rows in the call.

The reader rejects repeated classes, a class count that disagrees with the scores, and files saved by
`FittedFrameLogistic`. A multinomial classifier can have as few as two classes. The file stores class labels as text,
so check that they do not identify anyone before you share it.

## Explain a fitted formula with Shapley values

[Run the FormulaShap sample][formula-shap] in C# or F# to compare two predictions.

[formula-shap]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/FormulaShap/README.md

For a 12-year-old in group B, a binomial model predicts a 70% chance of success. Across the nine reference
rows the average is 46.67%. How much of the difference goes to age and how much to group?

Start a new program for this example. `FormulaShap.Exact` takes a fitted regression formula. The earlier
`FittedFrameRidge` uses a different API.

The formula includes an **interaction**. The difference in predictions between ages 10 and 12 can vary by group. In the
formula, `age * group` includes age, group and their interaction. The fitted model uses age minus the training mean of
10, indicators for B and C, and the products of centered age with those indicators. Replacing the original group value
updates all its indicators and products together. There are only two inputs to explain, age and group.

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
Here `46.67 + 18.28 + 5.05 = 70`. Each contribution is a change in probability. For example, adding
0.05 to a probability of 0.40 gives 0.45, an increase of five percentage points.

Use `result.GetValues(i)` to inspect the signs for query row `i` in `result.InputNames` order. Printing
`result` instead ranks the inputs by their mean absolute contribution across all the queries. Opposite
signs count toward the ranking without canceling each other.

To read a number from the ranking before it is rounded, call `GetMeanAbsoluteContribution` with the position of the
input in `InputNames`. `Scale` says what it measures. Here it is a probability, so multiply by 100 for percentage
points. With one query, the value is the size of that query's contribution.

```csharp
var ageSize = result.GetMeanAbsoluteContribution(result.InputNames.IndexOf("age"));
Console.WriteLine($"age {ageSize:F4} on the {result.Scale} scale"); // 0.1828, or 18.28 percentage points
```

```fsharp
let agePosition = result.InputNames.ToArray() |> Array.findIndex ((=) "age")
let ageSize = result.GetMeanAbsoluteContribution agePosition
printfn "age %.4f on the %O scale" ageSize result.Scale // 0.1828, or 18.28 percentage points
```

The comparison can combine inputs rarely seen together in real data. If you use only the three rows in group B as the
reference, the starting probability is 50%. The group never changes in that comparison, so its contribution is zero. The
contributions describe the model relative to the chosen reference and do not establish cause and effect.

### Choose what to explain

| Fit | Scale | What the prediction measures |
| --- | --- | --- |
| Gaussian | `Mean` | Mean response |
| Binomial | `Probability` | Probability of success in one trial |
| Binomial | `ExpectedSuccesses` | Probability times the query's number of trials |
| Poisson | `ExpectedCount` | Expected count at the query's exposure or offset, if any |
| Poisson with log exposure | `Rate` | Expected count per unit of exposure |
| Any | `LinearPredictor` | Gaussian mean, log odds or log expected count, including any offset |

An offset is a known amount added to the linear predictor. For example, a Poisson model for counts can
add the natural logarithm of the time observed. If the fit used fixed offsets, supply one `offsets` value
per query. For log exposure, supply `exposure` in its original positive units. A rate of 3 events per hour
over 4 hours gives an expected count of 12. Supply the exposure even when asking for the rate.

For `ExpectedSuccesses`, supply a nonnegative integer in `trials` per query. Continue the binomial example
to explain the expected number of successes in 25 trials at age 12 in group B.

```csharp
var expected = FormulaShap.Exact(fit, reference, query, PredictionScale.ExpectedSuccesses, trials: [25]);
double start = expected.BaseValues[0]; // about 11.667
double fromAge = expected.GetValues(0)[0]; // about 4.571
double fromGroup = expected.GetValues(0)[1]; // about 1.262
double total = expected.Predictions[0]; // 17.5
```

```fsharp
let expected = FormulaShap.Exact(fit, reference, query, PredictionScale.ExpectedSuccesses, trials = [| 25 |])
let start = expected.BaseValues[0] // about 11.667
let fromAge = expected.GetValues(0)[0] // about 4.571
let fromGroup = expected.GetValues(0)[1] // about 1.262
let total = expected.Predictions[0] // 17.5
```

Each quantity on the probability scale is multiplied by 25, including the base value. The expected number of successes
is `25 × 0.70 = 17.5`, an average over many such experiments. Log odds, `ln(p / (1 − p))`, are a nonlinear function of
probability `p`. On that scale the method averages the log odds of the nine predictions, giving a base value of about
−0.140. The log odds of the average probability, 46.67%, are about −0.134.

The query's trial count, offset or exposure applies even to the starting value. Rates use unit exposure, so the
method can reuse the base value across queries. A binomial or Poisson fit loaded without training rows supports
the response scales. Its linear predictor requires the original specification.

Use complete rows with the names, types and levels the fitted schema accepts. Each comparison takes all
remaining inputs from the same reference row. The method gives each reference row equal weight.

For `p` original inputs the method evaluates all `2^p` subsets. It keeps `p²` running totals, one per input and
position in an order. Each subset mean contributes its rounding remainder, so even means that round to the same
`double` can give a nonzero change. This example scores 28 rows in total. There are nine reference rows, nine with
only age replaced, nine with only group replaced and one complete query.

A second query on the probability scale with no offset can reuse the nine reference predictions. It
needs 19 more evaluations, for a total of 47. When you supply trial counts the method recomputes the base
for each query. Two queries then need 56 evaluations.

`result.EvaluationCount` counts rows scored and `result.BatchCount` counts prediction calls. Smaller batches can reduce
temporary storage but require more calls. Use `ShapLimits` from `Axiotypic.MachineLearning.Explainability` to bound the
batch size, total evaluations and storage. Exact enumeration supports at most 30 original inputs. The default budget of
ten million evaluations can rule out a calculation well before that limit.

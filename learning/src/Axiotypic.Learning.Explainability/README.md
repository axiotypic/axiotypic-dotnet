# Explaining a prediction with Shapley values

A fitted model predicts 11.7 for one row. Its mean prediction for four reference rows is 6.5. How much of the
difference goes to each input? In this example the first input adds 2.8 and the second adds 2.4. Together they
account for the difference of 5.2.

This draft library uses the fitted model to score rows. Reference the project from C# or F#. Both languages use the
same API.

## Fit once and explain a new row

The two columns have different centers and scales. Pass the original values to the fitted pipeline. It uses the
same standardization for each prediction that it learned during training.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Learning;
using Axiotypic.Learning.Explainability;

var reference = Tensor.Create<double>([8, 1, 8, 7, 12, 1, 12, 7], [4, 2]);
var rows = Tensor.Create<double>([12, 7], [1, 2]);
var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 1));
var model = plan.Fit(reference, [2, 4, 5, 15]);
var result = Shap.Exact(model, reference, rows);
var first = result.Values[0, 0];
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Learning
open Axiotypic.Learning.Explainability

let reference = Tensor.Create([| 8.; 1.; 8.; 7.; 12.; 1.; 12.; 7. |], ReadOnlySpan [| 4n; 2n |])
let rows = Tensor.Create([| 12.; 7. |], ReadOnlySpan [| 1n; 2n |])
let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 1.))
let model = plan.Fit(reference, [| 2.; 4.; 5.; 15. |])
let result = Shap.Exact(model, reference, rows)
let first = result.GetValues(0)[0]
```

For each row, add the signed contributions in `GetValues(row)` to `BaseValue`. The sum matches `Predictions[row]`
up to rounding. For a Gaussian process, the prediction is the predictive mean.

For a fitted binary classifier, call `Shap.ExactBinary(model, reference, rows, ShapOutput.Probability)` or choose
`ShapOutput.LogOdds`. The model scores its positive label on that scale. The decision threshold has no effect.
The method averages the scores on the chosen scale. For example, the mean of the log odds can differ from the log
odds of the mean probability. Multiply contributions on the probability scale by 100 to get percentage points.

## Choose the comparison

Use a nonempty reference matrix and one or more rows to explain. Both must have the columns the model expects,
in the same order. Each reference row has equal weight. Changing the reference changes the question.

For each subset of inputs, copy those inputs from the query into each reference row and average the predictions.
The other values stay together in their original row. The empty subset gives the starting value. The full set gives
the prediction. An input's [Shapley value](https://doi.org/10.1515/9781400881970-018) is the average change when
that input enters, with each possible order equally likely. `Exact` and `ExactBinary` use every subset once per
query and reuse the starting value across queries.

Mixing rows can create combinations that never occur in the data. The contributions describe the fitted model.
They cannot establish cause and effect. If columns belong together, such as indicators of one category, treat them
as one input. For three columns, C# `groups: [[0, 1], [2]]` or F# `groups = [| [| 0; 1 |]; [| 2 |] |]` gives two
contributions per row. Each column must appear exactly once. Each group must contain at least one column.
`GetColumns(input)` gives the zero-based indices in the supplied order.

The method reads the caller's matrices and groups during the call. The result owns its values and column indices.
A real missing value (`NaN`) goes through the model when it accepts missing features. Omitting an input always
takes its value from the reference row.

## Use the slopes of an additive model

Choose `Shap.Linear` for ordinary least squares or ridge. For logistic regression, choose `Shap.LinearBinary` with
`ShapOutput.LogOdds`. Both methods accept a fitted standardizer before the model. The calls below use the ridge
pipeline above and a fitted logistic regression called `classifier`.

```csharp
var regression = Shap.Linear(model, reference, rows);
var logOdds = Shap.LinearBinary(classifier, reference, rows, ShapOutput.LogOdds);
```

```fsharp
let regression = Shap.Linear(model, reference, rows)
let logOdds = Shap.LinearBinary(classifier, reference, rows, ShapOutput.LogOdds)
```

In an additive model, changing one column adds the same amount regardless of which other columns have changed.
Multiply its slope by the difference between the query value and the reference mean. This gives the exact Shapley
value for that column. Add the values within each group.

For example, let `f(x, y) = 5 + 2x - 3y`. The reference rows `(0, 0)` and `(2, 2)` give predictions of 5 and 3.
Their mean is 4. At `(4, 0)`, the first column adds `2 × (4 - 1) = 6` and the second adds `-3 × (0 - 1) = 3`.
The prediction is `4 + 6 + 3 = 13`.

The calculation transforms both matrices and keeps the part of each mean that rounding would lose. It averages
the model's predictions for the starting value. On the probability scale, a column's effect can depend on other
columns. Use `ExactBinary` or `PermutationBinary` for probabilities. The linear methods reject unsupported models
and scales before scoring.

## Sample orders for a wide or nonlinear model

Choose `Shap.Permutation` or `Shap.PermutationBinary` when there are too many subsets. Supply a positive pair count
and a seed. Each pair uses a uniform random order and its reverse. Both use every reference row. For each input,
average the two changes within each pair, then average across pairs.

```csharp
var sampled = Shap.Permutation(model, reference, rows, pairs: 128, seed: 42);
var probability = Shap.PermutationBinary(classifier, reference, rows, ShapOutput.Probability, 128, 42);
var first = sampled.GetValues(0)[0];
var error = sampled.GetStandardErrors(0)[0];
```

```fsharp
let sampled = Shap.Permutation(model, reference, rows, pairs = 128, seed = 42UL)
let probability = Shap.PermutationBinary(classifier, reference, rows, ShapOutput.Probability, 128, 42UL)
let first = sampled.GetValues(0)[0]
let error = sampled.GetStandardErrors(0)[0]
```

For a product of three inputs, explain `(1, 1, 1)` against `(0, 0, 0)`. Only the last input to enter changes the product.
With seed 4 the first order is `(2, 1, 0)`. Pair it with `(0, 1, 2)` and each end gets 1/2. The middle gets zero.
The sum is 1, yet all three estimates differ from the exact value of 1/3. The next two pairs put each other input
in the middle once. Together the three pairs give 1/3 per input with a standard error of 1/6.

`StandardErrors` has the same row and input order as `Values`. Divide the sample standard deviation of the independent
pair averages by the square root of the number of pairs. The two directions within a pair depend on each other.
With one pair the error is unknown, so `StandardErrors` and `GetStandardErrors(row)` are empty. They are also empty
for the exact and linear methods. The error measures the effect of sampling orders alone. The fitted model, query
and reference population stay fixed. A small error estimate cannot rule out an interaction the sample missed.

The result records `ShapMethod.Permutation`, `Seed` and `PairCount`. Every query uses the same orders. To replay
pair `i`, start with the input indices in ascending order and shuffle them with
`PhiloxStreams.Create(seed, RandomStreamOperation.LearningShapPermutation, job: i)`. Operation 259 uses run zero
and a zero-based pair index. Workers keep separate prediction buffers and the calculation combines pairs in index
order. The default is one worker. Set `maxDegreeOfParallelism` above one only if the model permits concurrent calls.

## Bound the work

For `p` inputs after grouping, `b` reference rows and `n` queries, enumeration scores
`b + n × (1 + b × (2^p - 2))` rows. It scores the reference once and each complete query once. Each remaining
subset needs one score per reference row. With 100 reference rows and one query, 10 inputs need 102,301 scores.
Twenty need 104,857,501. `EvaluationCount` records the rows scored and `BatchCount` counts calls to the model.

The linear methods score just `b + n` rows. They compute the reference means once per call. Each query then needs
work proportional to the number of columns. Pass several queries in one matrix to share the reference calculation.
The result reports `ShapMethod.Linear` for this calculation and `ShapMethod.Exact` for enumeration.

With `k` pairs, sampling scores `b + n + 2 × k × n × b × (p - 1)` rows. Each direction reuses the starting value and
the complete prediction. For 100 reference rows, one query, 20 inputs and 128 pairs, this gives 486,501 scores.
Each worker reuses a batch and the space for one pair. Increasing the number of pairs at a fixed worker count
does not require keeping earlier orders or their contributions.

| Setting in `ShapLimits` | Default | What it limits |
| --- | ---: | --- |
| `MaxBatchRows` | 256 | Rows in one call to the predictor |
| `MaxEvaluations` | 10,000,000 | Rows scored across all calls |
| `MaxBytes` | 64 MiB | Array data for the result and working storage |

The byte count excludes object headers, caller data and memory the model uses. Enumeration supports at most 30 inputs
and needs `8 × 2^p` bytes for the subset table alone. Linear and sampled methods have no subset table or 30-input limit.
All methods check sizes before allocating the arrays or scoring rows. The caller chooses the method explicitly.

Invalid arguments raise `ArgumentException`. A request beyond the limits raises `NotSupportedException`. A nonfinite
score, including infinite log odds, raises `ArithmeticException` with zero-based row indices. If the predictor fails
before producing a score, its exception propagates. A contribution outside the range of a double raises
`OverflowException` with the query row and input index.

Cancellation raises `OperationCanceledException`. The method checks for cancellation between batches and while it
computes contributions. It cannot interrupt a prediction call already in progress.

# Axiotypic.Learning

Fit and score dense regression models on the CPU with .NET 11. This development package uses
`System.Numerics.Tensors` and Axiotypic Numerics. Each feature matrix has shape
`[observations, features]` and each observation has one target. Pass finite values and leave
the intercept to the regressor.

## Fit and predict in C#

```csharp
using Axiotypic.Learning;
using System.Numerics.Tensors;

var x = Tensor.Create(new double[] { -1, 0, 1 }, [3, 1]);
double[] y = [1, 4, 4];
var query = Tensor.Create(new double[] { 2 }, [1, 1]);

var plan = Pipeline.Start(Transforms.Standardize())
                   .Then(Regressors.Ridge(penalty: 3.0));
var model = plan.Fit(x, y);
double prediction = model.Predict(query)[0]; // 4.5
```

## Fit and predict in F#

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Learning

let column (data: double[]) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let x = column [| -1.; 0.; 1. |]
let y = [| 1.; 4.; 4. |]
let plan =
    Pipeline.Start(Transforms.Standardize())
        .Then(Regressors.Ridge(penalty = 3.0))
let model = plan.Fit(x, y)
let prediction = model.Predict(column [| 2. |])[0] // 4.5
```

The pipeline learns one mean and population standard deviation per column. A constant training
column uses its exact value as the center and scale one, so every training value maps to zero.
For varying columns the scaler and mean regressor use compensated summation. Severe cancellation
or an overflowing partial sum triggers an exact retry that rounds only after division by the
sample size. Closely spaced values are centered around a nearby origin.
`model.Standardizer.Means` reports the rounded means.
The scaler retains the rounding remainder from that shift, so `Transform` can center two adjacent
values even when their midpoint falls between representable doubles. Inspect
`model.Standardizer.Scales` for the rounded population standard deviations. For a positive
subnormal scale the transform keeps both the mean and divisor in larger units to preserve
precision. A nonconstant column whose scale rounds to zero raises `OverflowException`.
The intercept and slopes in
`model.Model` apply to the standardized features. Use `Transforms.Standardize().Fit(x)`
for a standalone transform.

| Estimator | Fit |
| --- | --- |
| `Regressors.Mean()` | Predict the training target mean as a baseline. |
| `Regressors.OrdinaryLeastSquares()` | Fit an intercept and slopes using Numerics multiple regression. The predictor retains coefficients and scaling information proportional to the feature count. |
| `Regressors.Ridge(penalty)` | Minimize the sum of squared residuals plus a positive penalty times the sum of squared slopes using augmented QR. Set `penalizeIntercept` to include the intercept. |

With the default unpenalized intercept, ridge shifts large offsets in the observations
before adding the penalty rows. Constant training columns have zero slopes. If every
feature is constant, the model predicts the training target mean. When the intercept
is penalized, ridge fits the intercept and constant features as one effect and
recovers their individual coefficients. Exactly proportional varying columns
share a fitted effect. For example, if two columns are `x` and `2x`, the second
slope is twice the first. The fitted model scores each input column separately.
Ridge checks for a constant solution before estimating slopes. When large
terms cancel in the intercept or a training prediction, ridge recomputes
the affected coefficients together with those coupled to them. If a
provisional coefficient overflows, ridge retries the fit at higher precision
before checking whether the final coefficients fit in a `double`.

New rows can also reveal cancellation. A ridge fit keeps column sums and
pairwise products while any slope may need further refinement. With `p`
varying groups this takes O(p²) storage, independent of the number of training
rows. For wide fits, a prediction near a rounding boundary may need an
exact solve even after iterative refinement. Concurrent predictions share
each solve. The model releases the products once all groups are solved exactly.

The linear solvers reject numerical rank deficiency. Check memory for wide problems.
Use `Predict` or `PredictInto` to score new rows. Recomputing a prediction
from the displayed intercept and slopes
can lose precision or overflow at extreme scales.

## Fit and predict with other number types

`FitNumeric` fits from features and targets of any number type that implements `INumberBase<T>`, such as `int`, `float`
or `decimal`. `Predict` and `PredictInto` accept the same types. Predictions are always doubles.

```csharp
int[] rows = [-1, 0, 1];
int[] targets = [1, 4, 4];
float[] next = [2f];

var fitted = plan.FitNumeric(Tensor.Create(rows, [3, 1]), targets);
double score = fitted.Predict(Tensor.Create(next, [1, 1]))[0]; // 4.5
```

F# uses the same methods.

```fsharp
let matrix (data: 'T array) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let fitted = plan.FitNumeric(matrix [| -1; 0; 1 |], [| 1; 4; 4 |])
let score = fitted.Predict(matrix [| 2.f |])[0] // 4.5
```

Both copy features of another type into a new array of doubles, and convert each value once. Doubles are not copied. The
conversion can round, for example a `long` beyond 2⁵³ or a `decimal` such as `0.1m`. In a prediction, a value that is
missing, not finite or out of range for a `double` raises `ArgumentException` for `features`. A destination that overlaps
the features raises it for `destination`. `PredictInto` then leaves the destination unchanged.

These predictions are extension methods of `IRegressionModel`, so they also work with a model of your own.

## Validate a plan

```csharp
var options = new FitOptions(seed: 42, maxDegreeOfParallelism: 2);
var report = Validation.CrossValidate(plan, x, y, Splits.KFold(3),
    Metrics.RootMeanSquaredError, options);
double rmse = report.PooledScore;
```

Validation fits the entire plan on each training partition. The default is serial execution
with shuffled rows. Multiple workers run independent folds, each fit using one worker.
Use `shuffle: false` for contiguous partitions. Reuse `report.Seed` to replay a shuffled
split. `FoldAssignments` and `Predictions` follow input order. `MeanFoldScore` weights each
fold equally. Finite scores use the same cancellation-aware mean as the mean regressor.
A `NaN` score or infinities of opposite signs produce `NaN`. `PooledScore` scores all
held-out predictions together. A failed fold aborts the run with its own exception, or that of the
first such fold if several fail. A failure takes precedence over a cancellation: if the run is canceled as
well, the exception comes from the first fold, in fold order, that failed before the run stopped.
Other metrics include `MeanAbsoluteError` and `RSquared`. R² is undefined (`NaN`) for constant targets.

## Save and load a pipeline

Save a fitted pipeline to predict in another program or on another day.

```csharp
using (var file = File.Create("ridge.pipeline"))
{
    model.Save(file);
}

using var saved = File.OpenRead("ridge.pipeline");
var loaded = Pipeline.Load<RidgeRegressionModel>(saved);
double later = loaded.Predict(query)[0]; // The same bits as model.Predict(query)[0]
```

F# uses the same methods.

```fsharp
open System.IO

let save (model: FittedPipeline<RidgeRegressionModel>) path =
    use file = File.Create path
    model.Save file

let load path =
    use file = File.OpenRead path
    Pipeline.Load<RidgeRegressionModel> file
```

Use `Pipeline.Load<IRegressionModel>` if you do not know which model a file holds. The file is for prediction only, so
training cannot continue from it. It keeps features by position and not by name. Pass new rows with the columns in the
training order. A query with another number of features fails, as it did before. Bits can differ between kinds of
processor or .NET versions, as they do without a file.

**Steps.** A file holds the standardizer, then a ridge, ordinary least squares or mean model from this library. A pipeline
with any other model cannot be saved. This includes a Gaussian process, a pipeline inside a pipeline and a model of
your own.

**Privacy.** `model.TrainingData` says what the file keeps from the training rows. It is `None` for ordinary least squares
and the mean. That does not make a file anonymous, because the means, scales and coefficients come from the rows.
An ordinary least squares file can also hold one training target exactly. If the targets lie close together for their size,
the model measures them from the one nearest zero, and it needs that value to predict.
It is `Derived` for ridge. The file then also holds the number of rows and exact sums made from the standardized
columns and the targets, or exact results made from those sums. With few rows, these can reveal the rows. The one
exception is a ridge fit in which every feature is constant and the intercept is not penalized. It keeps only the mean,
so it gives `None`.

**Ridge.** The file keeps the state that the model has at the time. If no query has needed another solve yet, it holds the
sums, and the loaded model solves when a query needs it. Two saves of one model can therefore differ, but they give the
same predictions. Other threads can predict during a save. The sums grow with the square of the number of features. A
file for 800 features and random data had 9 MB.

**Errors.** `Save` checks everything first. If it cannot save a pipeline it throws `NotSupportedException` and writes
nothing. `Load` throws `FormatException` for a file that is damaged, cut short, from a newer version, too large or of
another model type. Each message starts with a fixed word, such as `UnknownStep`, `UnknownVersion` or `Truncated`.

**Files from other people.** Both methods take a `SavedFileLimits` from `Axiotypic.Numerics.Serialization`. Lower the
limits if you load files from people you do not know. `Load` checks the sums of a ridge model in pairs. Only a solve
can show that all of them fit together, so a query can still throw `FormatException`, and a wide model can take long
to solve. Exact results can also hold very long numbers that take little space in the file, so a query can use much more
memory than the size of the file suggests. The checksum finds accidental damage. It does not show who wrote a file.

[Rules for saved files](../../../docs/saved-files.md) describes the layout. The
[saved pipeline tests](../../test/Axiotypic.Learning.Tests/SavedPipelineTests.cs) show the exact text of version 1.

## Data and ownership

* `Fit` borrows its inputs for the call. A fitted model owns its state and supports concurrent prediction.
  `FitSpan` accepts borrowed tensor and target spans. `FitNumeric` copies generic numeric inputs
  to double precision using checked conversions, which can still round.
* `PredictInto` writes one double per row. `TransformInto` writes a flattened row-major matrix.
  Supply exact lengths and keep outputs disjoint from input elements. Padded and strided inputs
  are supported. Empty prediction batches must retain the fitted width.
* Fit a pipeline on the original features before scoring new rows. Fitting preprocessing to the
  entire dataset before cross-validation leaks information from held-out rows.

The source tree also includes an experimental exact Gaussian process regressor with separate
latent and observation predictions. Fitting rejects numerically singular training covariances
and positive noise variances too small to resolve reliably in double precision. The GP projects
are outside the core package.

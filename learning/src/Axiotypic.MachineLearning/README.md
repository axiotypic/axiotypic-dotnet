# Axiotypic.MachineLearning

Use this .NET 11 package to predict a number (regression) or a label (classification). The label can be
[one of two](#predict-one-of-two-labels) or [one of several](#predict-one-of-several-classes). You can also
[score predictions](#score-yes-or-no-predictions) from another model. The package runs on the CPU and works in trimmed
programs and with Native AOT.

It can also [divide rows into clusters](#divide-rows-into-clusters) without known labels.

Each row describes one observation. The **features** are what you know when making a prediction, such as hours of
practice. The **target** is what you want to predict, such as a test mark. A feature matrix has shape
`[observations, features]`. Supply one target per row. The built-in models require finite values and handle the
intercept themselves.

| If you want to | Start with |
| --- | --- |
| Predict a number from a table | [Fit a regression model](#fit-and-predict-in-c) |
| Leave out features that add little | [Set some slopes to zero](#set-some-slopes-to-zero) |
| Work with mostly zero entries | [Fit a sparse model](#fit-features-that-are-mostly-zero) |
| Predict a number from text | [Count words in documents](#turn-documents-into-word-counts) |
| Predict a label from text | [Classify documents](#classify-documents) |
| Predict an event or its probability | [Fit a classifier](#predict-one-of-two-labels) |
| Predict one of three or more labels | [Declare the classes](#predict-one-of-several-classes) |
| Replace many columns with a few | [Find principal components](#reduce-the-number-of-columns) |
| Estimate performance on new rows | [Validate the entire plan](#validate-a-plan) |
| Choose settings such as the ridge penalty | [Compare plans](#compare-plans-and-keep-the-best) |
| Find groups of similar rows | [Fit k-means](#divide-rows-into-clusters) |

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Fit and predict in C#

A **plan** says which steps to fit. Calling `Fit` learns their settings from the training rows and returns a **model**.
Call `Predict` on that model with new rows in the same units and column order. In this example, the plan first puts the
feature on a standard scale, then fits a straight line with ridge regression.

The C# and F# examples show the same steps. Later examples reuse the imports and data from earlier ones, including the
F# helper `column` below. Run each new example in a separate scope when it reuses a name.

Run [RidgeRegression](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/RidgeRegression)
to compare ridge with ordinary least squares.

```csharp
using Axiotypic.MachineLearning;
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

Reference `Axiotypic.MachineLearning` in your .NET 11 F# project. The C# and F# calls use the same assembly.
From a checkout you can also run
[`dotnet fsi learning/samples/RidgeRegression/RidgeRegression.fsx`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/RidgeRegression/README.md)
at the repository root.

The helper `column` turns a flat array into a matrix with one feature per row. For three values, the shape is
`[| 3n; 1n |]`. The suffix `n` gives the `nativeint` lengths that `Tensor.Create` expects. The targets stay in a
one-dimensional array. In F#, `float` and `double` both mean a 64-bit floating-point number.

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning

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

**Why 4.5?** The feature values −1, 0 and 1 have mean 0. The targets 1, 4 and 4 have mean 3. The least squares line
fitted to these data has slope 1.5. The standardized feature has a sum of squares of 3. With one feature, ridge multiplies
the least squares slope by that sum divided by the sum plus the penalty. Here the factor is 3 / (3 + 3) = 1/2. Back in
the original units the slope is 0.75, so the prediction at 2 is 3 + 0.75 × 2 = 4.5.

**What the pipeline learns.** For each column the pipeline subtracts the training mean and divides by the population
standard deviation. Compute that scale by averaging the squared distances from the mean and taking the square root. A
constant column gets scale one and its exact value as the center, so every training value becomes zero.
`model.Standardizer.Means` and `model.Standardizer.Scales` report the rounded values. The transform keeps the digits
that this rounding drops, so it can still separate values that lie very close together. A varying column whose scale
rounds to zero raises `OverflowException`. The intercept and slopes in `model.Model` apply to the standardized
features. Use `Transforms.Standardize().Fit(x)` for a standalone transform.

**How to choose a plan.** A linear prediction adds an intercept to the sum of each feature times its slope. The
residual is the observed target minus that prediction. Least squares makes large errors particularly costly by
squaring the residuals. Ridge also charges for large slopes, so it can trade a closer training fit for better
predictions on new rows. Choose the penalty using [held-out predictions](#compare-plans-and-keep-the-best).

| Estimator | Fit |
| --- | --- |
| `Regressors.Mean()` | Predict the training target mean as a baseline. |
| `Regressors.OrdinaryLeastSquares()` | Fit an intercept and slopes using multiple regression from Statistics. The predictor retains coefficients and scaling information proportional to the feature count. |
| `Regressors.Ridge(penalty)` | Minimize the sum of squared residuals plus a positive penalty times the sum of squared slopes using augmented QR. Set `penalizeIntercept` to include the intercept. |
| `Regressors.Lasso(penalty)` | Minimize half the sum of squared residuals plus a penalty on the absolute slopes, which can [set some slopes to zero](#set-some-slopes-to-zero). |
| `Regressors.ElasticNet(penalty, l1Ratio)` | Divide the penalty between the absolute and the squared slopes. |
| `Regressors.SparseRidge(penalty)` | Minimize the same loss for a [sparse matrix](#fit-features-that-are-mostly-zero), with no penalty on the intercept. `SparsePipeline` can [scale its columns](#scale-sparse-columns). |

In ridge regression, constant columns get zero slopes when the intercept has no penalty. If every feature is constant,
the model then predicts the mean of the targets. With a penalty on the intercept, ridge fits the intercept and the
constant columns as one effect and then divides it between them. Columns that are exact multiples of each other also
share an effect. If two columns are `x` and `2x`, the second slope is twice the first.

Ridge first estimates the slopes with QR. If large terms nearly cancel in the intercept or in a training prediction, it
solves again for the affected slopes from exact sums.
[Numerical choices that change the answer](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/machine-learning-api.md#numerical-choices-that-change-the-answer)
gives the rules.

In a new row, large terms can also cancel, and rounded slopes are then not accurate enough. The model solves again from
the exact sums, so that query can be slow. In one test with 1,000 rows, the first such query took about 1 second with
200 columns and 12 seconds with 800. Later queries reuse the result, and concurrent queries share one solve. The sums
take O(p²) memory for `p` distinct varying columns, whatever the number of rows. The model drops them once every slope
is exact.

A fit can need the same work if there are more columns than rows and the penalty is tiny. In one test with 100 rows and
200 columns, a fit took 0.2 seconds with a penalty of 10⁻¹⁰ and 17 seconds with 10⁻¹³. Pass a cancellation token if you
try such penalties.

**With thousands of columns, try `Regressors.ElasticNet(penalty, l1Ratio: 0)`.** Ridge is slow with many more columns
than rows. In one test with 160 rows and 2,000 columns, a fit and prediction took about 9 seconds and allocated 246 MiB.
That was seven times as long as with 1,000 columns. Fits with penalties from 0.01 to 100 took about as long as each
other. The elastic net with a ratio of 0 has the [same solution](#set-some-slopes-to-zero), but it stops at a tolerance
instead of solving exactly. It took less than 0.2 seconds. It does not support row weights, saving or a penalty on the
intercept.

**Check the difference on new rows.** In that test the targets had a standard deviation of about 1.7. The predictions of
the two models for the training rows differed by less than 10⁻⁶. For 320 new rows they differed by up to 4 × 10⁻⁶ with a
penalty of 100, and up to 2 × 10⁻⁴ with 0.01. `ErrorBound` limits the root mean square difference from the exact fit on
the training rows only.

Ordinary least squares needs linearly independent columns, including the intercept. If you supply the same feature
twice, only the sum of its two slopes is determined. Ridge can handle such a pair because the penalty favors splitting
the slope equally between the copies. A dense ridge fit can still fail if rounding makes the reduced system numerically
rank deficient. Use `Predict` or `PredictInto` to score new rows. Recomputing a prediction from the displayed intercept
and slopes can lose precision or overflow at extreme scales.

## Set some slopes to zero

If many features overlap, ridge gives a slope to every one of them. The **lasso** charges for the size of each slope
instead of its square, and that can make a slope exactly zero. A feature with a slope of zero has no effect on a
prediction. `Predict` still needs all the columns, and every value must be finite. If you call it on the model itself
and do not have one of those features, supply any finite number in its place. The **elastic net** divides the penalty
between the two charges.

```csharp
using Axiotypic.MachineLearning;
using System.Numerics.Tensors;

// Each row sets two features to -1 or 1.
var settings = Tensor.Create(new double[] { -1, -1, -1, 1, 1, -1, 1, 1 }, [4, 2]);
double[] yields = [1, 3, 7, 9];

var lasso = Regressors.Lasso(penalty: 6.0).Fit(settings, yields);
Console.WriteLine($"{lasso.Slopes[0]} and {lasso.Slopes[1]}"); // 1.5 and 0

var net = Regressors.ElasticNet(penalty: 12.0, l1Ratio: 0.5).Fit(settings, yields);
Console.WriteLine($"{net.Slopes[0]} and {net.Slopes[1]}"); // 0.6 and 0
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning

let settings =
    Tensor.Create([| -1.; -1.; -1.; 1.; 1.; -1.; 1.; 1. |], ReadOnlySpan<nativeint>([| 4n; 2n |]))

let yields = [| 1.; 3.; 7.; 9. |]

let lasso = Regressors.Lasso(penalty = 6.).Fit(settings, yields)
printfn "%g and %g" lasso.Slopes[0] lasso.Slopes[1] // 1.5 and 0

let net = Regressors.ElasticNet(penalty = 12., l1Ratio = 0.5).Fit(settings, yields)
printfn "%g and %g" net.Slopes[0] net.Slopes[1] // 0.6 and 0
```

You can check these by hand, because the two features are uncorrelated and have mean zero. Multiply each feature by the
target and add up the rows, which gives 12 and 4. Least squares divides each sum by the sum of the squared feature, 4, so
its slopes are 3 and 1. The lasso first moves each sum towards zero by the penalty of 6 and stops at zero. That leaves
6 and 0, and slopes of 1.5 and 0. The elastic net moves each sum by 12 × 0.5 = 6 and also adds 12 × 0.5 = 6 to each
divisor, so the slopes are 6 / 10 and 0.

**What the fit minimizes.** It is half the sum of squared residuals plus `penalty` times this sum: `l1Ratio` times the
sum of the absolute slopes, plus `1 - l1Ratio` times half the sum of the squared slopes. The intercept has no penalty. To
move a fit from another estimator, use these settings:

| Estimator | The same fit |
| --- | --- |
| `Regressors.Ridge(penalty)` | `Regressors.ElasticNet(penalty, l1Ratio: 0)` |
| scikit-learn's `Lasso(alpha)` with `n` rows | `Regressors.Lasso(n * alpha)` |
| scikit-learn's `ElasticNet(alpha, l1_ratio)` with `n` rows | `Regressors.ElasticNet(n * alpha, l1_ratio)` |

**Choose the penalty.** A change of units changes a slope and so its penalty. Put `Transforms.Standardize()` first if the
features have different units, and [compare several penalties](#compare-plans-and-keep-the-best) on held-out rows. A
[grid][search-space] can combine penalties with ratios. With standardized features, every slope is zero once the penalty
reaches the number of rows times the standard deviation of the targets, divided by the ratio. The residuals are summed
over the rows, so the same penalty has less effect with more rows.

In a [simulation](https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/benchmarks/Elastic-net.md) with 100
rows and 200 features, only 10 of the features mattered. The median held-out error was 1.617 for ridge, 1.295 for the
lasso and 1.002 for the true slopes. That example suits the lasso. If most features matter a little, ridge can predict
better.

**A slope of zero does not show that a feature is unrelated to the target.** If two features carry almost the same
information, the lasso often keeps only one, and a small change in the data can make it keep the other. A slope that is
not zero does not show that a feature matters either. In that simulation the lasso kept a median of 36 features. A ratio
below 1 tends to give similar slopes to features that vary together.

For a yes-or-no outcome, you can
[fit logistic regression to the columns that the lasso kept](#fit-only-the-columns-that-the-lasso-chose).

**When the fit stops.** The fit is iterative. `ErrorBound` limits how far the training predictions are from those of the
exact fit, as a root mean square and relative to the standard deviation of the targets. The fit stops once this bound is
at most `tolerance`, which is 10⁻⁶ by default. If it needs more than `maxIterations`, it throws
`InvalidOperationException`. A small penalty on features that overlap needs the most iterations. Rounding can also keep
the bound above the tolerance. For the lasso, that can happen with a tolerance below about 10⁻⁸, or with a tiny penalty
on features that are almost equal. It can also happen if the features are so large that the penalty hardly counts, such
as a penalty of 1 on features in the trillions. Standardizing the features usually avoids that.

These models do not support [row weights](#weight-the-rows), sparse matrices or [saving](#save-and-load-a-pipeline). The
calls that need them throw `NotSupportedException` or do not compile.

## Reduce the number of columns

Columns often repeat each other. People who do well in one test tend to do well in the next, so one overall mark can
stand in for both. `Transforms.PrincipalComponents(count)` finds such combinations from the training rows. This is
principal component analysis (PCA).

The fit subtracts the mean of each column. It then finds the direction in which the rows vary most, which is the first
**axis**. Each later axis is the direction of largest variance at right angles to the ones before it. `Transform` gives
the position of a row along each axis, so the result has one column per component.

This example has the marks of four people in two tests.

```csharp
var marks = Tensor.Create(new double[] { 0, 0, 1, 2, 2, 1, 3, 3 }, [4, 2]);
var components = Transforms.PrincipalComponents(count: 1).Fit(marks);
double share = components.ExplainedVariances[0] / components.TotalVariance; // 0.9

var newMarks = Tensor.Create(new double[] { 4, 2 }, [1, 2]);
Tensor<double> overall = components.Transform(newMarks);
Tensor<double> restored = components.Reconstruct(overall);
Console.WriteLine($"{overall[0, 0]:F3} stands for {restored[0, 0]:F3} and {restored[0, 1]:F3}");
// 2.121 stands for 3.000 and 3.000
```

```fsharp
let marks =
    Tensor.Create([| 0.; 0.; 1.; 2.; 2.; 1.; 3.; 3. |], ReadOnlySpan<nativeint>([| 4n; 2n |]))

let components = Transforms.PrincipalComponents(count = 1).Fit marks
let share = components.ExplainedVariances[0] / components.TotalVariance // 0.9

let newMarks = Tensor.Create([| 4.; 2. |], ReadOnlySpan<nativeint>([| 1n; 2n |]))
let overall = components.Transform newMarks
let restored = components.Reconstruct overall
let at row column (data: Tensor<float>) = data[ReadOnlySpan<nativeint> [| row; column |]]
printfn $"{at 0n 0n overall:F3} stands for {at 0n 0n restored:F3} and {at 0n 1n restored:F3}"
// 2.121 stands for 3.000 and 3.000
```

**Why 2.121?** Both tests have a mean of 1.5. The axis gives both the same weight, 1/√2. The new marks are 2.5 and 0.5
above the means, so the component is (2.5 + 0.5)/√2, or about 2.121. `Reconstruct` goes back along the axis by that
distance and returns 3 for both tests. The difference between 4 and 2 is what the projection lost.

**How much it keeps.** `ExplainedVariances` gives the variance along each axis. It is 2.25 here, and the total is 2.5, so
the component keeps 90% of the variance. The variance divides by the number of rows n, as `Standardize` does.
scikit-learn and the R function `prcomp` divide by n − 1, so their variances are larger by the factor n/(n − 1). The
shares are the same.

**Units matter.** A weight in grams has a million times the variance of the same weight in kilograms, and would take
over the first axis. If your columns have different units, call `Transforms.Standardize().Fit(x)` first. Fit the
components to the result of its `Transform`, and use both fitted transforms on new rows.

**How many to keep.** `count` can be at most the number of columns, and at most one less than the number of rows.
The rows must also vary in that many independent directions. `Rank` reports how many there are. If you ask for more,
`Fit` throws `InvalidOperationException`, because the rows would not determine the last axis. A constant column adds no
direction. Neither does a column that is a multiple of another. A component with a small variance can still matter for
the target, so compare [held-out predictions](#validate-a-plan) with and without the reduction.

**Signs and ties.** An axis and its opposite are equally good. The fit finds the first entry whose magnitude is at least
(1 − 10⁻⁸) times the largest magnitude. It chooses the sign that makes this entry positive.

If two components have equal variances, any pair of axes at right angles in their plane is equally good. The order of
the training rows can change the choice. If both fits keep every component with that variance, compare their
reconstructions. If `count` keeps only some of them, the reconstructions can differ too. Keep all of the tied components
or none. To check, fit one more component. If its variance equals the last one you keep, up to rounding, `count` splits
a tie.

**Large values that cancel.** A new row can be far from the training rows and still have a small component, because large
terms cancel. The model then adds the terms again with more digits. The axes are themselves rounded to about 16 digits,
so such a component is still uncertain by about 10⁻¹⁶ of the row's distance from the means.

**Clusters.** To group rows by their components, [fit both steps together](#find-clusters-after-a-projection).

**Validation.** The means and axes depend on the rows, so each fold must learn its own. `Pipeline` does not accept
principal components yet. Until it does, fit them inside a regressor of your own that derives from `Regressor<TModel>`.
The [tests][component-regressor] have a short one that fits ridge regression to the components.

**Time and memory.** The fit copies the matrix twice and decomposes it directly, without forming covariances. The
[measurements][component-benchmark] give times and peak memory for several sizes. The cancellation token takes effect
before and after the decomposition, but not during it.

## Fit features that are mostly zero

A table of word counts has one column per word, and most counts are zero. `Regressors.SparseRidge` fits ridge regression
to a [`SparseMatrix<double>`][sparse-matrices], which stores only the other values. It never makes a dense matrix, so
hundreds of thousands of columns can fit in memory. To make the counts from text, see
[Turn documents into word counts](#turn-documents-into-word-counts). For an outcome with two labels, use
[logistic regression](#classify-features-that-are-mostly-zero) in the same way.

```csharp
using Axiotypic.MachineLearning;
using Axiotypic.Numerics.LinearAlgebra;

// Three documents and four words. Each entry is a row, a column and a count.
var counts = SparseMatrix.FromCoordinates<double>(3, 4, [0, 0, 1, 2], [0, 2, 1, 2], [2, 1, 1, 3]);
double[] scores = [3, 1, 5];

var sparse = Regressors.SparseRidge(penalty: 1.0).Fit(counts, scores);
double[] fittedScores = sparse.Predict(counts);
Console.WriteLine($"{sparse.Iterations} iterations, error bound {sparse.ErrorBound:G2}");
```

```fsharp
open System
open Axiotypic.MachineLearning
open Axiotypic.Numerics.LinearAlgebra

let counts =
    SparseMatrix.FromCoordinates(
        3,
        4,
        ReadOnlySpan [| 0; 0; 1; 2 |],
        ReadOnlySpan [| 0; 2; 1; 2 |],
        ReadOnlySpan [| 2.; 1.; 1.; 3. |]
    )

let sparse = Regressors.SparseRidge(penalty = 1.0).Fit(counts, ReadOnlySpan [| 3.; 1.; 5. |])
let fittedScores = sparse.Predict counts
printfn $"{sparse.Iterations} iterations, error bound {sparse.ErrorBound}"
```

**Same loss, other method.** It minimizes the same loss as `Regressors.Ridge`, so the two agree up to the tolerance
below and rounding. `Ridge` solves the problem directly and can keep a number for every pair of columns. `SparseRidge`
starts with slopes of zero and improves them step by step with the conjugate gradient method. A word that no training
document contains gets a slope of zero.

**Tolerance.** `ErrorBound` says how far the fit can be from the exact ridge fit. Compare the two sets of predictions
for the training rows. The root mean square of their differences is at most `ErrorBound` times the population standard
deviation of the targets. The fit stops once the bound is at most `tolerance`, which is 10⁻⁸ unless you set it. The
bound does not include the rounding error in its own calculation. The slopes can be further from the exact ones than the
predictions are. With a tiny penalty, very different slopes can give almost the same predictions.

**When a fit fails.** `Fit` throws `InvalidOperationException` if it cannot meet the tolerance. The usual cause is a
feature on a very large scale beside a small penalty, such as values of about 10⁸ with a penalty of 1. Standardize the
features to avoid this.

**Limits.** `SparseRidge` takes doubles only and uses one thread. It cannot penalize the intercept. It works with
`SparsePipeline` but not with `Pipeline`. If a column has an offset that is large next to its spread, rounding costs the
intercept some digits. Use `Ridge` for such data. To choose the penalty,
[compare several](#compare-plans-and-keep-the-best) on rows that the fit did not see. To use the model in another
program, [save it](#save-a-sparse-model).

### Scale sparse columns

The penalty treats all slopes alike, so the units of a column matter. An amount in cents gets a slope 100 times smaller
than the same amount in dollars, and so a smaller penalty. `Transforms.ScaleSparse()` removes the units. It divides each
column by its population standard deviation in the training rows, counting the zeros that the matrix does not store.

```csharp
var scaledPlan = SparsePipeline.Start(Transforms.ScaleSparse())
                               .Then(Regressors.SparseRidge(penalty: 1.0));
var scaledModel = scaledPlan.Fit(counts, scores);
double[] scaledScores = scaledModel.Predict(counts);
Console.WriteLine($"The scale of word 2 is {scaledModel.Scaler.Scales[2]:F3}"); // 1.247
```

```fsharp
let scaledPlan =
    SparsePipeline.Start(Transforms.ScaleSparse())
        .Then(Regressors.SparseRidge(penalty = 1.0))

let scaledModel = scaledPlan.Fit(counts, ReadOnlySpan [| 3.; 1.; 5. |])
let scaledScores = scaledModel.Predict counts
printfn $"The scale of word 2 is {scaledModel.Scaler.Scales[2]:F3}" // 1.247
```

**The means stay.** Subtracting them would fill in the zeros. The fit allows for them in the intercept, which has no
penalty. The predictions therefore match those of `Transforms.Standardize()` with `Regressors.Ridge` on a dense tensor,
up to the tolerance and rounding.

**Very small spreads.** Dividing without subtracting the mean can round different values to the same number. Take four
values of 1.7 and the next larger double. After scaling, all five are equal, so the fit cannot tell the last row apart.
`ErrorBound` does not show this, because it applies to the matrix that is already scaled. If the values of a column
differ by little more than the gap between neighboring doubles, use `Transforms.Standardize()` with `Regressors.Ridge`
on a dense tensor.

**Scaling does not always help.** It makes rare words large. A word appearing just once in 10,000 documents gets a
value close to 100 there, so the penalty hardly limits its slope. Try the plan with and without scaling, and give each
its own penalties, because the same number means something else after scaling. In a test on made-up counts of 100,000
words in 10,000 documents, the smallest error was 5.6 without scaling and 6.5 with it.

**New rows.** `scaledModel.Predict` applies the training scales. A column with the same value in every training row,
including an empty one, has scale one. `Transforms.ScaleSparse().Fit(counts)` gives the scales on their own, and its
`Transform` returns a new sparse matrix. `Fit` throws `OverflowException` if a column varies but its scale is below the
smallest normal double, about 2 × 10⁻³⁰⁸.

## Turn documents into word counts

`Transforms.CountWords().Fit(notes)` learns a vocabulary without storing a row of counts for each document.
`Transform` returns a [`SparseMatrix<double>`][sparse-matrices] with one row per document and one column per word.

```csharp
using Axiotypic.MachineLearning;

string[] notes = ["The cat sat.", "The cat sat on the mat.", "Dogs bark"];
var counter = Transforms.CountWords().Fit(notes);
Console.WriteLine(string.Join(", ", counter.Words)); // bark, cat, dogs, mat, on, sat, the

var noteCounts = counter.Transform(notes);
Console.WriteLine(noteCounts[1, 6]);                 // 2, because the second document has "The" and "the"

var newCounts = counter.Transform(["the the bird"]); // The same columns. No training document has "bird".
Console.WriteLine($"{newCounts[0, 6]} of {newCounts.StoredCount} stored count"); // 2 of 1 stored count
```

```fsharp
open Axiotypic.MachineLearning

let notes = [ "The cat sat."; "The cat sat on the mat."; "Dogs bark" ]
let counter = Transforms.CountWords().Fit notes
printfn "%s" (String.concat ", " counter.Words) // bark, cat, dogs, mat, on, sat, the

let noteCounts = counter.Transform notes
printfn $"{noteCounts[1, 6]}" // 2, because the second document has "The" and "the"
```

**Word boundaries.** A word starts with a letter or decimal digit. Further letters, decimal digits and combining marks
belong to the same word. The counter converts it to lower case. Anything else ends it, so
`don't` gives `don` and `t`, and `ice-cream` gives `ice` and `cream`. A word can have one character. The two ways to
encode a letter such as `é` give the same word, but `cafe` and `café` are different words. The rule finds no words
inside a run of letters, so it does not suit languages that are written without spaces, such as Chinese and Japanese.
You cannot supply a rule of your own, because a saved file could not hold it.

**The same on every machine.** The words do not depend on the culture, the operating system or invariant globalization.
They can depend on [the version of the Unicode data](#save-a-model-for-documents). The columns are in the order of the
character codes, so `z` comes before `é`. The order of the documents does not change the columns.

**Rare words.** `Transforms.CountWords(minDocuments: 2)` leaves out every word that fewer than two training documents
contain. For the three documents above, that keeps `cat`, `sat` and `the`.

**New documents.** `Transform` ignores a word that is not in the list. An empty document, or one with only unknown words,
gives a row of zeros. `Fit` accepts an empty document too, but throws `ArgumentException` if no word is left.

**Order of the words.** The counts do not show which word came first. To keep some of the order,
[count pairs of adjacent words](#count-pairs-of-adjacent-words) too.

### Fit a model to documents

A `TextPipeline` learns the vocabulary and counts words in one pass over the training documents. It fits a sparse
regressor to the counts. The fitted model then takes documents.

```csharp
string[] orders = ["red apple", "green apple", "red pear", "green pear plum", "red plum", "fig apple"];
double[] prices = [1, 2, 3, 4, 6, 2.5];

var textPlan = TextPipeline.Start(Transforms.CountWords(minDocuments: 2))
                           .Then(Regressors.SparseRidge(penalty: 1.0));
var textModel = textPlan.Fit(orders, prices);
double[] newPrices = textModel.Predict(["Red pear, green pear", ""]);
Console.WriteLine($"{newPrices[0]:F3} {newPrices[1]:F3}"); // 2.639 3.393

var words = textModel.WordCounter.Words;
for (var column = 0; column < words.Count; column++)
{
    Console.WriteLine($"{words[column]}: {textModel.Model.Slopes[column]:F2}"); // The first is apple: -1.11
}
```

```fsharp
open System

let orders = [ "red apple"; "green apple"; "red pear"; "green pear plum"; "red plum"; "fig apple" ]
let prices = [| 1.; 2.; 3.; 4.; 6.; 2.5 |]

let textPlan =
    TextPipeline.Start(Transforms.CountWords(minDocuments = 2))
        .Then(Regressors.SparseRidge(penalty = 1.0))

let textModel = textPlan.Fit(orders, ReadOnlySpan prices)
let newPrices = textModel.Predict [ "Red pear, green pear"; "" ]
printfn $"{newPrices[0]:F3} {newPrices[1]:F3}" // 2.639 3.393
```

To [scale the counts](#scale-sparse-columns), add `.Then(Transforms.ScaleSparse())` before the regressor. To give rare
words more weight, [weight the words](#weight-words-by-how-rare-they-are) instead.
[Validate the plan on documents](#validate-a-plan-on-documents), and
[save the model with its words](#save-a-model-for-documents).

### Classify documents

Suppose each document has label 1 or 0. Keep a word only if at least two training documents contain it. The four
training documents below keep `blue` and `red`. The last two documents both contain `green`. If we counted all six
documents before splitting, we would add a word that no training document contains.

```csharp
string[] notes = ["red red", "blue", "red", "blue", "green", "green"];
double[] labels = [1, 0, 1, 0, 0, 1];
var classifier = TextPipeline.Start(Transforms.CountWords(minDocuments: 2))
    .Then(Classifiers.Logistic(1));
var fit = classifier.Fit(notes[..4], labels.AsSpan(0, 4));
var cases = fit.PredictLabels(["green", ""]);

var split = Splits.FromAssignments([-1, -1, -1, -1, 0, 0]);
var scores = new ValidationScores(ValidationScore.BrierScore) { KeepModels = true };
var report = Validation.CrossValidate(classifier, scores, notes, labels, split);
Console.WriteLine($"{report.Predictions[4]:F6}"); // 0.428100
```

```fsharp
open System

let notes = [ "red red"; "blue"; "red"; "blue"; "green"; "green" ]
let labels = [| 1.; 0.; 1.; 0.; 0.; 1. |]
let classifier = TextPipeline.Start(Transforms.CountWords(minDocuments = 2)).Then(Classifiers.Logistic 1.)
let fit = classifier.Fit(notes |> List.take 4, ReadOnlySpan labels[0..3])
let cases = fit.PredictLabels [ "green"; "" ]

let split = Splits.FromAssignments [| -1; -1; -1; -1; 0; 0 |]
let scores = ValidationScores(ValidationScore.BrierScore, KeepModels = true)
let report = Validation.CrossValidate(classifier, scores, notes, labels, split)
printfn $"{report.Predictions[4]:F6}" // 0.428100
```

Inspect `report.FoldModels[0].WordCounter.Words` to see which words the fold learned. Both copies of `green` and
the empty document give zero counts in every column. The intercept alone sets their probability of label 1.
`PredictProbabilities` returns that probability, `PredictLogOdds` returns its log odds and `PredictLabels` applies the
classifier's decision rule. Here both decisions in `cases` are 0. To classify documents in another program,
[save the classifier](#save-a-classifier-for-documents).

To scale the counts, insert `.Then(Transforms.ScaleSparse())` before the classifier. Each fold learns its own scales.
[Weighting the words](#weight-words-by-how-rare-they-are) instead can give better probabilities.
To keep each author's documents together, create `grouped` with `Splits.GroupKFold` and the author IDs. Call
`Validation.CrossValidateRepeated` with `Splits.Repeat(grouped, 3)` as the split to draw three sets of folds. Each
prediction records the repetition, split and original row. Use `WeightUse.ScoreOnly` to weight the scores. The word
counter counts each training document once and rejects fitting weights.

To choose the penalty and the decision threshold from the training documents, see
[Choose a text classifier and its threshold](#choose-a-text-classifier-and-its-threshold).

### Count pairs of adjacent words

`cheap, not quiet` and `quiet, not cheap` contain the same words, so a model of word counts gives both the same
probability. `Transforms.CountWordsAndPairs` also gives a column to each pair of words that follow each other.

```csharp
string[] rooms = ["cheap, not quiet", "quiet, not cheap", "Cheap! Not quiet.", "Quiet! Not cheap."];
double[] isCheap = [1, 0, 1, 0];

var pairCounter = Transforms.CountWordsAndPairs(minDocuments: 2);
Console.WriteLine(string.Join(", ", pairCounter.Fit(rooms).Words));
// cheap, cheap not, not, not cheap, not quiet, quiet, quiet not

string[] newRooms = ["cheap not quiet", "quiet not cheap"];
var fromWords = TextPipeline.Start(Transforms.CountWords(minDocuments: 2)).Then(Classifiers.Logistic(1));
var fromPairs = TextPipeline.Start(pairCounter).Then(Classifiers.Logistic(1));
double[] wordChances = fromWords.Fit(rooms, isCheap).PredictProbabilities(newRooms);
double[] pairChances = fromPairs.Fit(rooms, isCheap).PredictProbabilities(newRooms);
Console.WriteLine($"{wordChances[0]:F2} {wordChances[1]:F2}"); // 0.50 0.50
Console.WriteLine($"{pairChances[0]:F2} {pairChances[1]:F2}"); // 0.74 0.26
```

```fsharp
open System

let rooms = [ "cheap, not quiet"; "quiet, not cheap"; "Cheap! Not quiet."; "Quiet! Not cheap." ]
let isCheap = [| 1.; 0.; 1.; 0. |]

let pairCounter = Transforms.CountWordsAndPairs(minDocuments = 2)
printfn "%s" (String.concat ", " (pairCounter.Fit rooms).Words)

let chances (counter: WordCounter) =
    let plan = TextPipeline.Start(counter).Then(Classifiers.Logistic 1.)
    plan.Fit(rooms, ReadOnlySpan isCheap).PredictProbabilities [ "cheap not quiet"; "quiet not cheap" ]

let wordChances = chances (Transforms.CountWords(minDocuments = 2))
let pairChances = chances pairCounter
printfn $"{wordChances[0]:F2} {wordChances[1]:F2}" // 0.50 0.50
printfn $"{pairChances[0]:F2} {pairChances[1]:F2}" // 0.74 0.26
```

**What makes a pair.** The words follow the rule above. A pair is two words in a row, even with punctuation or a line
break between them, so `red. Blue` contains `red blue`. No pair joins two documents. In a new document, an unknown word
still separates its neighbors. `red green blue` does not contain `red blue`.

**Rare pairs.** `minDocuments` applies to words and to pairs. Most pairs are rare, so a minimum of 1 can give many times
more columns than there are words. Start with 2.

**Pairs do not always help.** Compare both plans on the same folds. This table is for
`Classifiers.Logistic(10, tolerance: 1e-4)`, fitted to 7,989 movie reviews and scored on 19,827 others:

| Word counter | Columns | Log loss | Peak memory |
| --- | --- | --- | --- |
| `CountWords()` | 47,084 | 0.326 | 261 MiB |
| `CountWords(2)` | 27,373 | 0.327 | 262 MiB |
| `CountWordsAndPairs(2)` | 177,384 | 0.308 | 401 MiB |

Leaving out rare words did not lower the log loss, so the gain came from the pairs. The fit with pairs took three to four
times as long. On newsgroup messages, with a penalty of 1, pairs did not help. The log loss was 0.097 with `CountWords()`
and 0.103 with `CountWordsAndPairs(2)`. [The trial](https://github.com/axiotypic/axiotypic-dotnet/issues/1500#issuecomment-8223170496)
describes the data and how it chose the penalties.

**Saving.** A pipeline that counts pairs is saved and loaded [like any other for documents](#save-a-classifier-for-documents).
Version 0.27.0 and older cannot read its file. The file is also larger. For the reviews in the table it takes about 5 MiB,
against about 1 MiB with `CountWords()`.

### Weight words by how rare they are

A model of word counts treats a long document as strong evidence, because its counts are large. It also treats a word
that most documents contain like any other word. `Transforms.WeightWords` changes both. It is a form of TF-IDF, which is
short for term frequency and inverse document frequency.

```csharp
string[] colors = ["red red", "red blue", "blue green"];
var colorCounter = Transforms.CountWords().Fit(colors);
var weighter = Transforms.WeightWords().Fit(colorCounter.Transform(colors));
for (var column = 0; column < weighter.FeatureCount; column++)
{
    Console.WriteLine($"{colorCounter.Words[column]}: {weighter.Weights[column]:F3}");
}
// blue: 1.288
// green: 1.693
// red: 1.288

var colorRow = weighter.Transform(colorCounter.Transform(["red red blue"]));
Console.WriteLine($"{colorRow[0, 0]:F3} {colorRow[0, 2]:F3}"); // 0.509 0.861

double[] isWarm = [1, 1, 0];
var weightedPlan = TextPipeline.Start(Transforms.CountWords())
    .Then(Transforms.WeightWords())
    .Then(Classifiers.Logistic(0.1));
double[] warm = weightedPlan.Fit(colors, isWarm).PredictProbabilities(["red", "red red red"]);
Console.WriteLine($"{warm[0]:F3} {warm[1]:F3}"); // 0.921 0.921
```

```fsharp
open System

let colors = [ "red red"; "red blue"; "blue green" ]
let colorCounter = Transforms.CountWords().Fit colors
let weighter = Transforms.WeightWords().Fit(colorCounter.Transform colors)
for column in 0 .. weighter.FeatureCount - 1 do
    printfn $"{colorCounter.Words[column]}: {weighter.Weights[column]:F3}"

let colorRow = weighter.Transform(colorCounter.Transform [ "red red blue" ])
printfn $"{colorRow[0, 0]:F3} {colorRow[0, 2]:F3}" // 0.509 0.861

let isWarm = [| 1.; 1.; 0. |]
let weightedPlan =
    TextPipeline.Start(Transforms.CountWords())
        .Then(Transforms.WeightWords())
        .Then(Classifiers.Logistic 0.1)
let warm = weightedPlan.Fit(colors, ReadOnlySpan isWarm).PredictProbabilities [ "red"; "red red red" ]
printfn $"{warm[0]:F3} {warm[1]:F3}" // 0.921 0.921
```

**The formula.** The weight of a word is ln((1 + n) / (1 + d)) + 1. Here n is the number of training documents,
including empty ones, and d is the number of them that contain the word. A word in every document has weight 1, and
rarer words have more. For a word that occurs k times in a document, the value is (1 + ln k) times its weight. Then the
whole row is divided by the square root of the sum of its squares. So each row has length 1, however long the document
is. A document without a known word gives a row of zeros. The counts still matter. The text `red red blue` twice in one
document gives 0.816 for `red` instead of 0.861. scikit-learn's `TfidfTransformer(sublinear_tf=True)` gives the same
values. Its default uses k in place of 1 + ln k.

**Learned from training documents only.** Each fold learns n and d from its own training documents. The held-out
documents change no weight. `Weighter` on the fitted pipeline holds the weights, in the order of the words.

**Choose the penalty again.** The new values are much smaller than counts, so the best penalty is different. On the
movie reviews below it was about 0.06 with weights and 18 with counts. A search from 1 to 100 would miss it.

**When it helps.** This table is for 7,989 movie reviews, scored on 9,904 others. Each plan had its own penalty and
`minDocuments`, chosen on a quarter of the training reviews. A lower log loss is better.

| Plan | Log loss |
| --- | --- |
| Counts, with `ScaleSparse` | 0.353 |
| Counts | 0.339 |
| Counts, after removing repeated words from each document | 0.323 |
| Counts, with `WeightWords` | 0.302 |

The gain over the next best plan was 0.021, with a standard error of 0.003. With two other sets of training reviews it
was 0.010 and 0.009. Training took about as long as with counts.

**When it hurts.** Scaling each row to length 1 can weaken the signal from the length of a document. The step also gives
common words less influence. In simulated data where only the length mattered, the log loss was 0.047 higher than with
counts. Where only the ten most common words mattered, it was 0.085 higher. So compare both plans on the same folds.
[The trial](https://github.com/axiotypic/axiotypic-dotnet/issues/1499#issuecomment-8231513176) describes the data. It
did not test regression, pairs of words or languages other than English.

**Limits.** The step takes counts only, so `Fit` and `Transform` throw `ArgumentException` for a value such as 0.5. A
pipeline cannot use it together with `ScaleSparse`, which would undo the length of 1.

**Saved files.** `Save` and the methods that load a file work as [for any model of
documents](#save-a-model-for-documents), with words or pairs. Version 0.27.0 and older cannot read a file with weights.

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

In F#, `2.f` has type `float32`. The type parameter `'T` lets the same helper build a column of integers for
training and a column of single-precision numbers for prediction. The returned score is a double.

```fsharp
let matrix (data: 'T array) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let fitted = plan.FitNumeric(matrix [| -1; 0; 1 |], [| 1; 4; 4 |])
let score = fitted.Predict(matrix [| 2.f |])[0] // 4.5
```

`FitNumeric` copies the features and targets into arrays of doubles, so use `Fit` if they are doubles already.
Predictions copy only features of another type. Conversion can round, for example a `long` beyond 2⁵³ or a `decimal`
such as `0.1m`. Both fitting and prediction reject a `BigInteger` outside the range of a `double`, even if it rounds to
a finite value.

A value that cannot be converted to a finite double raises `ArgumentException` for `features` or `targets`. Models that
accept missing features treat them as NaN. A destination that overlaps the features raises `ArgumentException` for
`destination`. In these cases `PredictInto` leaves the destination unchanged.

For a dense classifier, `PredictProbabilities`, `PredictLabels` and `PredictLogOdds` accept the same numeric features as
`FitNumeric`. So do their `Into` forms. The numeric methods extend `IRegressionModel` and `IBinaryClassificationModel`,
so they also work with a model of your own.

## Predict one of two labels

A classifier predicts an outcome such as passed or not passed. There are two so far: a baseline and [logistic
regression](#fit-logistic-regression). The baseline gives every row the share of training rows with the positive label,
whatever the features are. A classifier that learns from the features should score better than this.

```csharp
// Four children. The label is 1 for the child who passed and 0 for the others.
var ages = Tensor.Create(new double[] { 5, 6, 7, 8 }, [4, 1]);
double[] passed = [0, 0, 1, 0];

var baseline = Classifiers.PositiveShare().Fit(ages, passed);
double[] probabilities = baseline.PredictProbabilities(ages); // 0.25 for each child
double[] logOdds = baseline.PredictLogOdds(ages); // -1.0986 for each child
double[] labels = baseline.PredictLabels(ages); // 0 for each child
```

```fsharp
let ages = column [| 5.; 6.; 7.; 8. |]
let passed = [| 0.; 0.; 1.; 0. |]

let baseline = Classifiers.PositiveShare().Fit(ages, passed)
let probabilities = baseline.PredictProbabilities ages // 0.25 for each child
let logOdds = baseline.PredictLogOdds ages // -1.0986 for each child
let labels = baseline.PredictLabels ages // 0 for each child
```

| Method | Result for each row |
| --- | --- |
| `PredictLogOdds` | The natural logarithm of the odds p / (1 − p) for positive probability p. Here p = 1/4, so the log odds are ln(1/3). Zero means both labels are equally likely. |
| `PredictProbabilities` | The probability of the positive label, from 0 to 1. |
| `PredictLabels` | The positive label if the probability is above the threshold, and the negative label if it is below. |

A very large or small log odds value can give a probability that rounds to 1 or 0. Use `PredictLogOdds` directly
to distinguish those scores.

Each method also has a form that writes to a span, such as `PredictProbabilitiesInto`. Both classifiers also fit a
`SparseMatrix<double>`, and their models predict from either kind of features. Training needs rows with both labels, so
`Fit` throws `ArgumentException` if all rows have the same one.

**Choose the labels and the threshold.** By default the positive label is 1, the negative label is 0 and the threshold is
0.5. A probability equal to the threshold gives the positive label. Pass a `LabelRule` to change any of these. A target
that is neither of the two labels is an error.

```csharp
var rule = new LabelRule(positiveLabel: 2, negativeLabel: 1, threshold: 0.25, tieIsPositive: false);
var other = Classifiers.PositiveShare(rule).Fit(ages, [1, 1, 2, 1]);
double label = other.PredictLabels(ages)[0]; // 1, because 0.25 is not above the threshold
```

```fsharp
let rule = LabelRule(positiveLabel = 2., negativeLabel = 1., threshold = 0.25, tieIsPositive = false)
let other = Classifiers.PositiveShare(rule).Fit(ages, [| 1.; 1.; 2.; 1. |])
let label = other.PredictLabels(ages)[0] // 1, because 0.25 is not above the threshold
```

**Score the event you chose.** Suppose 0 means the child did not pass and you want the probability of that outcome.
Three of the four children below did not pass. The model gives each child a probability of 0.75. The Brier score is
the mean squared difference between that probability and 1 when the event happened or 0 when it did not.

```csharp
var years = Tensor.Create<int>([5, 6, 7, 8], [4, 1]);
double[] results = [0, 0, 0, 1];
var eventRule = new LabelRule(positiveLabel: 0, negativeLabel: 1);
var classifier = Classifiers.PositiveShare(eventRule).FitNumeric(years, results);
var p = classifier.PredictProbabilities(years);
double scoreForFailure = Metrics.BrierScoreFromLabels(results, p, eventRule); // 0.1875
```

```fsharp
let years = Tensor.Create([| 5; 6; 7; 8 |], ReadOnlySpan<nativeint>([| 4n; 1n |]))
let results = [| 0.; 0.; 0.; 1. |]
let eventRule = LabelRule(positiveLabel = 0., negativeLabel = 1.)
let classifier = Classifiers.PositiveShare(eventRule).FitNumeric(years, results)
let p = classifier.PredictProbabilities years
let scoreForFailure = Metrics.BrierScoreFromLabels(results, p, eventRule) // 0.1875
```

`Metrics.BrierScore(results, p)` would compare each probability of failure with 1 for a pass and give 0.4375. It
expects 1 where the event happened, and it cannot tell that these labels mean the opposite.

`LogLossFromLabels`, `AreaUnderRocCurveFromLabels`, `AveragePrecisionFromLabels` and `RankFromLabels` take the same
arguments. Each also takes row weights after the rule. The rule's threshold does not affect them. For a metric of your
own, `eventRule.EncodeTargets(results)` gives the labels as 1 and 0, here `[1, 1, 1, 0]`. Pass the original labels to
`Fit` and `CrossValidate`. They encode the targets themselves. The example scores the training rows to show the
arithmetic. To estimate performance on new cases, [hold out rows](#validate-a-classifier).

The positive label plays the role of
[`pos_label` in scikit-learn](https://scikit-learn.org/stable/modules/generated/sklearn.metrics.brier_score_loss.html).
In R, [yardstick's `event_level`](https://yardstick.tidymodels.org/reference/brier_class.html) chooses the first or
second level of a factor. Here you specify the label itself.

**Write your own classifier.** Derive the plan from `BinaryClassifier<TModel>` and the fitted model from
`BinaryClassificationModel`. `FitCore` gets 1 for each positive row and 0 for each negative row, whatever the two labels
are. The model only has to give the log odds. The base class turns them into probabilities and labels. For sparse
features, implement `ISparseBinaryClassifier<TModel>` and `ISparseBinaryClassificationModel`.

To use a fitted classifier in another program, [save it](#save-a-classifier).

### Fit logistic regression

Logistic regression learns how the odds of the positive label change with each feature. A penalty on the squared slopes
keeps them small. Standardize the features first, because the effect of a penalty depends on their units.

```csharp
// Eight children, and whether each one passed.
var years = Tensor.Create(new double[] { 5, 6, 7, 8, 9, 10, 11, 12 }, [8, 1]);
double[] results = [0, 0, 0, 1, 0, 1, 1, 1];

var logisticPlan = Pipeline.Start(Transforms.Standardize())
                           .Then(Classifiers.Logistic(penalty: 1.0));
var fitted = logisticPlan.Fit(years, results);
var children = Tensor.Create(new double[] { 6, 11 }, [2, 1]);
double[] chances = fitted.PredictProbabilities(children); // 0.225 and 0.775
double slope = fitted.Model.Slopes[0]; // 1.131

var measures = new ValidationScores(ValidationScore.RootMeanSquaredError);
var heldOut = Validation.CrossValidate(measures, logisticPlan, years, results, Splits.KFold(8));
double held = heldOut.PooledScore; // 0.421
```

```fsharp
// Eight children, and whether each one passed.
let years = column [| 5.; 6.; 7.; 8.; 9.; 10.; 11.; 12. |]
let results = [| 0.; 0.; 0.; 1.; 0.; 1.; 1.; 1. |]

let logisticPlan =
    Pipeline.Start(Transforms.Standardize())
        .Then(Classifiers.Logistic(penalty = 1.0))

let fitted = logisticPlan.Fit(years, results)
let chances = fitted.PredictProbabilities(column [| 6.; 11. |]) // 0.225 and 0.775
let slope = fitted.Model.Slopes[0] // 1.131

let measures = ValidationScores(ValidationScore.RootMeanSquaredError)
let heldOut = Validation.CrossValidate(measures, logisticPlan, years, results, Splits.KFold(8))
let held = heldOut.PooledScore // 0.421
```

**Read a slope.** Holding the other features fixed, increasing a feature by one adds its slope to the log odds. After
standardization, one unit is one training standard deviation, about 2.29 years here. That multiplies the odds of passing
by exp(1.131), about 3.1. Starting from even odds (probability 0.5), the new odds would be about 3.1 to 1, giving a
probability of 3.1 / (3.1 + 1), about 0.76.

**What the fit minimizes.** It is the summed log loss plus `penalty / 2` times the sum of the squared slopes. The log
loss of a row is −ln(p), where p is the probability that the model gives to the label of that row. The intercept has no
penalty. To choose the penalty, [compare several](#compare-plans-and-keep-the-best).

**Separate labels.** Suppose that everyone above some age passed and nobody below it did. Without a penalty, a steeper
slope would then always fit better, and no fit would be the best. With a penalty the slopes stay finite.

**Accuracy.** The fit takes repeated steps toward the best slopes, and stops when `ErrorBound` is at most the
`tolerance`. The bound is on the error in the probabilities of the training rows, compared with the exact fit. It limits
the root mean square of those errors. The default is 10⁻⁸. The bound leaves out rounding, and it does not say how well
the model predicts new rows.

**When a fit fails.** `Fit` throws `InvalidOperationException` if it cannot meet the tolerance. The usual cause is a feature
on a very large scale beside a small penalty, for example values that spread over more than 10⁸ with a penalty of 1. Then
standardize the features.

For standard errors and tests of a fit without a penalty, use
[Regression](https://axiotypic.github.io/axiotypic-dotnet/guides/regression/fit-logistic-regression.html).

### Fit only the columns that the lasso chose

With many columns, a model can be better without those that do not matter. The [lasso](#set-some-slopes-to-zero) can
choose the columns, and logistic regression can then fit only those. The choice uses the outcomes, so it is part of the
fit. Put both steps in one classifier of your own.

```csharp
using Axiotypic.MachineLearning;
using System.Numerics.Tensors;

// Hours of practice, hours of sleep and height in centimeters for ten students, and whether each one passed.
var students = Tensor.Create<double>(
    [1, 7, 171, 2, 8, 160, 3, 6, 182, 4, 9, 168, 5, 7, 175, 6, 6, 163, 7, 8, 170, 8, 7, 181, 9, 9, 165, 10, 8, 174],
    [10, 3]);
double[] passedTest = [0, 0, 0, 0, 1, 0, 1, 1, 1, 1];

var choosing = Pipeline.Start(Transforms.Standardize())
                       .Then(new ChooseThenFit(choosePenalty: 2, fitPenalty: 1));
var chosen = choosing.Fit(students, passedTest);
Console.WriteLine(string.Join(", ", chosen.Model.Kept)); // 0, the hours of practice

var others = Tensor.Create<double>([3, 8, 170, 8, 6, 165], [2, 3]);
double[] chancesOfOthers = chosen.PredictProbabilities(others); // 0.240 and 0.760

sealed class ChooseThenFit(double choosePenalty, double fitPenalty) : BinaryClassifier<ChosenColumns>
{
    protected override ChosenColumns FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        FitOptions options, CancellationToken cancellationToken)
    {
        // The targets are 1 and 0 here, so the lasso can fit them as numbers.
        var slopes = Regressors.Lasso(choosePenalty).FitSpan(features, targets, options, cancellationToken).Slopes;
        var kept = new List<int>();
        for (var column = 0; column < slopes.Length; column++)
        {
            if (slopes[column] != 0)
            {
                kept.Add(column);
            }
        }

        int[] columns = [.. kept];
        IBinaryClassificationModel model = columns.Length == 0
            ? Classifiers.PositiveShare().FitSpan(features, targets, options, cancellationToken)
            : Classifiers.Logistic(fitPenalty)
                .FitSpan(ChosenColumns.Select(features, columns), targets, options, cancellationToken);
        return new(slopes.Length, columns, model, LabelRule);
    }
}

sealed class ChosenColumns(int featureCount, int[] kept, IBinaryClassificationModel model, LabelRule rule)
    : BinaryClassificationModel(featureCount, rule)
{
    public IReadOnlyList<int> Kept => kept;

    public static Tensor<double> Select(in ReadOnlyTensorSpan<double> features, int[] columns)
    {
        var rows = (int)features.Lengths[0];
        var values = new double[rows * columns.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = features[i / columns.Length, columns[i % columns.Length]];
        }

        return Tensor.Create(values, [rows, columns.Length]);
    }

    // With no column left, the model ignores the features.
    protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        => model.PredictLogOddsInto(kept.Length == 0 ? features : Select(features, kept), destination);
}
```

```fsharp
open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning

let select (features: inref<ReadOnlyTensorSpan<float>>, columns: int[]) =
    let rows, width = int features.Lengths[0], int features.Lengths[1]
    let cells = Array.zeroCreate (rows * width)
    features.FlattenTo(Span cells)
    let values = [| for row in 0 .. rows - 1 do for column in columns -> cells[row * width + column] |]
    Tensor.Create(values, ReadOnlySpan [| nativeint rows; nativeint columns.Length |])

type ChosenColumns(featureCount: int, kept: int[], model: IBinaryClassificationModel, rule: LabelRule) =
    inherit BinaryClassificationModel(featureCount, rule)
    member _.Kept = kept

    override _.PredictLogOddsCore(features: inref<ReadOnlyTensorSpan<float>>, destination: Span<float>) =
        // With no column left, the model ignores the features.
        if kept.Length = 0 then
            model.PredictLogOddsInto(&features, destination)
        else
            let chosen = select(&features, kept).AsReadOnlyTensorSpan()
            model.PredictLogOddsInto(&chosen, destination)

type ChooseThenFit(choosePenalty: float, fitPenalty: float) =
    inherit BinaryClassifier<ChosenColumns>()

    override this.FitCore
        (
            features: inref<ReadOnlyTensorSpan<float>>,
            targets: ReadOnlySpan<float>,
            options: FitOptions,
            token: CancellationToken
        ) =
        // The targets are 1 and 0 here, so the lasso can fit them as numbers.
        let slopes = Regressors.Lasso(choosePenalty).FitSpan(&features, targets, options, token).Slopes.ToArray()
        let kept = [| for column in 0 .. slopes.Length - 1 do if slopes[column] <> 0. then column |]

        let model: IBinaryClassificationModel =
            if kept.Length = 0 then
                Classifiers.PositiveShare().FitSpan(&features, targets, options, token)
            else
                let chosen = select(&features, kept).AsReadOnlyTensorSpan()
                Classifiers.Logistic(fitPenalty).FitSpan(&chosen, targets, options, token)

        ChosenColumns(slopes.Length, kept, model, this.LabelRule)

let matrix columns (values: float[]) =
    Tensor.Create(values, ReadOnlySpan [| nativeint (values.Length / columns); nativeint columns |])

// Hours of practice, hours of sleep and height in centimeters for ten students, and whether each one passed.
let students =
    matrix 3 [|
        1.; 7.; 171.; 2.; 8.; 160.; 3.; 6.; 182.; 4.; 9.; 168.; 5.; 7.; 175.
        6.; 6.; 163.; 7.; 8.; 170.; 8.; 7.; 181.; 9.; 9.; 165.; 10.; 8.; 174.
    |]

let passedTest = [| 0.; 0.; 0.; 0.; 1.; 0.; 1.; 1.; 1.; 1. |]

let choosing = Pipeline.Start(Transforms.Standardize()).Then(ChooseThenFit(choosePenalty = 2., fitPenalty = 1.))
let chosen = choosing.Fit(students, passedTest)
let keptColumns = chosen.Model.Kept // [| 0 |], the hours of practice
let chancesOfOthers = chosen.PredictProbabilities(matrix 3 [| 3.; 8.; 170.; 8.; 6.; 165. |]) // 0.240 and 0.760
```

`Standardize` comes first, so that the units of a column do not decide whether the lasso keeps it. To choose the two
penalties, [compare several plans](#compare-plans-and-keep-the-best). If the lasso keeps no column, the model predicts the
share of positive rows.

**Do not choose the columns before you split the rows.** The choice would then use the outcomes of the rows that test the
model. In a test with 100 rows, 1,000 columns of random numbers and labels that had nothing to do with them, five folds
should give an area under the ROC curve near 0.5, which is guessing. With the columns chosen from all rows first, the
mean area over ten data sets was 0.97. With the classifier above, which chooses again in each fold, it was 0.53. The same
holds for any step that looks at the outcomes, such as keeping the columns with the highest correlation.

**When this helps.** In simulations with 300 rows and 200 columns, 10 of which mattered, it lowered the log loss by about
0.07 compared with logistic regression on every column. With columns that vary together in groups, the gain was 0.007. It
did not help when every column mattered a little. Folds chose the penalties, and could choose an elastic net instead of
the lasso. A chosen column is not evidence of a cause, and another sample can
[lead to other columns](#set-some-slopes-to-zero).

For a numeric outcome, derive from `Regressor<TModel>` and `RegressionModel` in the same way.

### Classify features that are mostly zero

`Classifiers.Logistic` also fits a [`SparseMatrix<double>`][sparse-matrices], such as a table of word counts. It never
makes a dense matrix.

```csharp
using Axiotypic.Numerics.LinearAlgebra;

// Six messages and four words. Each entry is a message, a word and a count. No message has word 3.
var words = SparseMatrix.FromCoordinates<double>(6, 4,
    [0, 0, 1, 2, 3, 4, 5, 5], [0, 1, 0, 1, 2, 2, 0, 2], [2, 1, 1, 1, 1, 2, 1, 1]);
double[] spam = [1, 1, 0, 0, 0, 1];

var filter = Classifiers.Logistic(penalty: 0.1).Fit(words, spam);
double[] spamChances = filter.PredictProbabilities(words); // The first is 0.988
double wordSlope = filter.Slopes[0]; // 3.257

var scaledFilter = SparsePipeline.Start(Transforms.ScaleSparse())
                                 .Then(Classifiers.Logistic(penalty: 1.0));
var measures = new ValidationScores(ValidationScore.RootMeanSquaredError);
var scaledReport = Validation.CrossValidate(measures, scaledFilter, words, spam, Splits.KFold(6));
double scaledError = scaledReport.PooledScore; // 0.437
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra

// Six messages and four words. Each entry is a message, a word and a count. No message has word 3.
let words =
    SparseMatrix.FromCoordinates(
        6,
        4,
        ReadOnlySpan [| 0; 0; 1; 2; 3; 4; 5; 5 |],
        ReadOnlySpan [| 0; 1; 0; 1; 2; 2; 0; 2 |],
        ReadOnlySpan [| 2.; 1.; 1.; 1.; 1.; 2.; 1.; 1. |]
    )

let spam = [| 1.; 1.; 0.; 0.; 0.; 1. |]

let filter = Classifiers.Logistic(penalty = 0.1).Fit(words, ReadOnlySpan spam)
let spamChances = filter.PredictProbabilities words // The first is 0.988
let wordSlope = filter.Slopes[0] // 3.257

let scaledFilter =
    SparsePipeline.Start(Transforms.ScaleSparse())
        .Then(Classifiers.Logistic(penalty = 1.0))

let measures = ValidationScores(ValidationScore.RootMeanSquaredError)
let scaledReport = Validation.CrossValidate(measures, scaledFilter, words, spam, Splits.KFold(6))
let scaledError = scaledReport.PooledScore // 0.437
```

**Same model as for dense features.** Put the same data in a dense tensor, and the probabilities are the same up to the
tolerance and rounding. A word that no training message contains gets a slope of zero.

**Scaling.** The second plan divides each column by its standard deviation and keeps the means. The probabilities match
those of `Transforms.Standardize()` on a dense tensor. As in [Scale sparse columns](#scale-sparse-columns), try the plan
with and without scaling.

**Size.** In a test on made-up word counts, with 10,000 rows, 100,000 columns and about 100 words in each row, a fit
took between 0.4 and 1.5 seconds on one thread, depending on the penalty. It allocated less than 90 MB. A dense matrix
would need 8 GB.

## Predict one of several classes

Some outcomes have more than two labels, such as a reading level below, at or above what is expected. Declare every
class first with `ClassLabels`. The order in which you list them is the order of the probability columns.

Three classifiers support this. `Classifiers.ClassShares` is a baseline. It gives every row the share of training rows in
each class, whatever the features are. `Classifiers.MultinomialLogistic`
[learns from the features](#fit-logistic-regression-for-several-classes), so it should score better.
`Classifiers.OneVersusRest` [builds on a classifier for two labels](#use-a-classifier-for-two-labels), such as boosted
trees. You can also [write your own](#write-a-classifier-for-several-classes).

```csharp
var ages = Tensor.Create(new double[] { 5, 6, 7, 8 }, [4, 1]);
var levels = new ClassLabels("below", "expected", "above");
string[] observed = ["expected", "expected", "below", "above"];

var baseline = Classifiers.ClassShares(levels).Fit(ages, observed);
var probabilities = baseline.PredictProbabilities(ages); // Each row is 0.25, 0.5, 0.25
double above = probabilities[0, levels.IndexOf("above")]; // 0.25
string[] predicted = baseline.PredictLabels(ages); // "expected" for each child

double loss = Metrics.MulticlassLogLoss(observed, probabilities, levels); // 1.040
var decisions = Metrics.MulticlassDecisionsFromLabels(observed, predicted, levels);
double accuracy = decisions.Accuracy; // 0.5
int missed = decisions.GetCount(actual: "above", predicted: "expected"); // 1
```

```fsharp
let ages = column [| 5.; 6.; 7.; 8. |]
let levels = ClassLabels("below", "expected", "above")
let observed = [| "expected"; "expected"; "below"; "above" |]

let baseline = Classifiers.ClassShares(levels).Fit(ages, observed)
let probabilities = baseline.PredictProbabilities ages // Each row is 0.25, 0.5, 0.25
let above = probabilities[ReadOnlySpan<nativeint> [| 0n; nativeint (levels.IndexOf "above") |]] // 0.25
let predicted = baseline.PredictLabels ages // "expected" for each child

let loss = Metrics.MulticlassLogLoss(observed, probabilities, levels) // 1.040
let decisions = Metrics.MulticlassDecisionsFromLabels(observed, predicted, levels)
let accuracy = decisions.Accuracy // 0.5
let missed = decisions.GetCount(actual = "above", predicted = "expected") // 1
```

`PredictProbabilities` returns a matrix with one row per observation and one column per class. `PredictLabels` returns
the class with the largest probability in each row. The labels are strings, and they must match exactly, including
upper and lower case. A target that is not a declared class is an error. The message names its row but does not repeat
the label, because a label can hold data about a person.

**Ties.** If two classes share the largest probability, the prediction is the one declared first. Two probabilities tie
only if they are exactly equal. Apart from ties, another order of the classes only moves the columns.

**Every class needs a training row.** `Fit` throws `ArgumentException` if a declared class has no row, and the message
names the class. A row with weight 0 does not count. The model could only guess at such a class.

**Long labels.** A message about a class shows at most 64 characters of its label. If it shortens the label, it adds the
zero-based position of the class, as in `class 'xx...' at position 2`.

**Weights.** `Classifiers.ClassShares` accepts [row weights](#weight-the-rows) through `FitWeighted`. The share of a
class is then its part of the total weight. The score methods below accept weights as their last argument.

### Fit logistic regression for several classes

`Classifiers.MultinomialLogistic` learns how the odds between the classes change with each feature. As in
[logistic regression for two labels](#fit-logistic-regression), a penalty on the squared slopes keeps them small.

```csharp
// Nine children, the hours each one reads in a week, and their reading levels.
var hours = Tensor.Create(new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, [9, 1]);
string[] grades = ["below", "below", "expected", "below", "expected", "expected", "above", "expected", "above"];

var readingPlan = Classifiers.MultinomialLogistic(levels, penalty: 1.0);
var reading = readingPlan.Fit(hours, grades);
var readers = Tensor.Create(new double[] { 2, 8 }, [2, 1]);
var levelChances = reading.PredictProbabilities(readers); // 0.774, 0.222, 0.005 and 0.012, 0.448, 0.540
string[] likeliest = reading.PredictLabels(readers); // "below" and "above"
double expectedSlope = reading.Slopes[1, 0]; // 0.045
double aboveSlope = reading.Slopes[2, 0]; // 0.721
```

```fsharp
// Nine children, the hours each one reads in a week, and their reading levels.
let hours = column [| 1.; 2.; 3.; 4.; 5.; 6.; 7.; 8.; 9. |]
let grades = [| "below"; "below"; "expected"; "below"; "expected"; "expected"; "above"; "expected"; "above" |]

let readingPlan = Classifiers.MultinomialLogistic(levels, penalty = 1.0)
let reading = readingPlan.Fit(hours, grades)
let readers = column [| 2.; 8. |]
let levelChances = reading.PredictProbabilities readers // 0.774, 0.222, 0.005 and 0.012, 0.448, 0.540
let likeliest = reading.PredictLabels readers // "below" and "above"
let expectedSlope = reading.Slopes[ReadOnlySpan<nativeint> [| 1n; 0n |]] // 0.045
let aboveSlope = reading.Slopes[ReadOnlySpan<nativeint> [| 2n; 0n |]] // 0.721
```

**From scores to probabilities.** Each class has a score, which is its intercept plus the sum of each feature times its
slope. Take the exponential of each score and divide by their sum. The results are positive and add up to 1.

**Read a pair of slopes.** Compare two classes, because a single slope says little. Holding the other features fixed, one
more hour multiplies the odds of "above" against "expected" by exp(0.721 − 0.045), about 1.97. If the two are equally
likely at some number of hours, then one hour more makes "above" about twice as likely as "expected".

**No class is the reference.** Adding the same number to every score of a row does not change its probabilities. So the
scores need a rule. Here the slopes of each feature add up to 0 over the classes, and so do the intercepts. Another
order of the classes only moves the columns, apart from small numerical differences.

**What the fit minimizes.** It is the summed log loss plus `penalty / 2` times the sum of the squared slopes of every
class. The log loss of a row is −ln(p), where p is the probability that the model gives to the class of that row. It is
a sum and not a mean, so the penalty matters less as you add rows. The intercepts have no penalty.

**Two classes.** The probabilities are those of `Classifiers.Logistic` with half the penalty. That model has one slope
where this one has two that are opposite, so the sum of squares differs.

**Standardize the features.** The effect of a penalty depends on their units, and a fit can fail if their scales differ
by a factor of 1,000 or more. Put the classifier in a pipeline after `Transforms.Standardize()`, as in the
[comparison of penalties](#compare-plans-for-several-classes) below. Each fold then learns the scales from its own
training rows.

**Accuracy and failure.** `ErrorBound` limits the error in the probabilities of the training rows, compared with the
exact fit. If the fit cannot bring it below the `tolerance`, 10⁻⁸ by default, it throws `InvalidOperationException`.
Then standardize the features, or try a larger penalty.

This classifier does not accept row weights yet.

### Classify sparse features into several classes

`Classifiers.MultinomialLogistic` also fits a [`SparseMatrix<double>`][sparse-matrices], such as a table of word counts.
It never makes a dense matrix.

```csharp
using Axiotypic.Numerics.LinearAlgebra;

// Six messages and four words. Each entry is a message, a word and a count. No message has word 3.
var tickets = SparseMatrix.FromCoordinates<double>(6, 4,
    [0, 1, 1, 2, 3, 3, 4, 5], [0, 0, 1, 2, 0, 2, 1, 2], [2, 1, 2, 1, 1, 1, 1, 2]);
string[] subjects = ["billing", "delivery", "returns", "billing", "delivery", "returns"];
var topics = new ClassLabels("billing", "delivery", "returns");

var router = Classifiers.MultinomialLogistic(topics, penalty: 0.5).Fit(tickets, subjects);
var topicChances = router.PredictProbabilities(tickets); // The first row is 0.888, 0.081, 0.031
string[] routed = router.PredictLabels(tickets); // The same as subjects
double returnsSlope = router.Slopes[2, 2]; // 0.768
```

```fsharp
open Axiotypic.Numerics.LinearAlgebra

// Six messages and four words. Each entry is a message, a word and a count. No message has word 3.
let tickets =
    SparseMatrix.FromCoordinates(
        6,
        4,
        ReadOnlySpan [| 0; 1; 1; 2; 3; 3; 4; 5 |],
        ReadOnlySpan [| 0; 0; 1; 2; 0; 2; 1; 2 |],
        ReadOnlySpan [| 2.; 1.; 2.; 1.; 1.; 1.; 1.; 2. |]
    )

let subjects = [| "billing"; "delivery"; "returns"; "billing"; "delivery"; "returns" |]
let topics = ClassLabels("billing", "delivery", "returns")

let router = Classifiers.MultinomialLogistic(topics, penalty = 0.5).Fit(tickets, subjects)
let topicChances = router.PredictProbabilities tickets // The first row is 0.888, 0.081, 0.031
let routed = router.PredictLabels tickets // The same as subjects
let returnsSlope = router.Slopes[ReadOnlySpan<nativeint> [| 2n; 2n |]] // 0.768
```

**Same model as for dense features.** Put the same data in a dense tensor, and the probabilities are the same up to the
tolerance and rounding. The columns keep the declared order of the classes. A word that no training message contains
gets a slope of zero for every class. The scores of a message with no words are the intercepts.

**What does not work yet.** A sparse fit does not accept row weights. Outside a
[pipeline for documents](#classify-documents-into-several-classes), sparse scaling and the comparison of plans do not
support several classes. If a few words have much larger counts than the others, you can store the logarithm
of 1 plus each count instead. A count of zero then stays zero.

**Size.** In a test on made-up word counts, with 10,000 rows, 100,000 columns, 100 words in each row and three classes,
a fit took between 0.8 and 3.8 seconds on one thread, depending on the penalty. It allocated less than 270 MB, and the
whole process never used more than 300 MB. A dense matrix would need 8 GB. Predicting all the rows took under 0.1
seconds.

### Use a classifier for two labels

Some classifiers know only two labels. [Boosted trees][trees-classes] are an example. `Classifiers.OneVersusRest` fits
such a classifier once for each class. Each fit separates the rows of its class from all the others, so these are its
targets for the four children above:

| Child | Level | Model "below" | Model "expected" | Model "above" |
| --- | --- | --- | --- | --- |
| 1 | expected | 0 | 1 | 0 |
| 2 | expected | 0 | 1 | 0 |
| 3 | below | 1 | 0 | 0 |
| 4 | above | 0 | 0 | 1 |

Each model then gives a new row the probability of its own class. The models do not know about each other, so these
separate probabilities need not add up to 1. `OneVersusRest` divides each one by their total:

| Row | Separate probabilities | Total | Result | Prediction |
| --- | --- | --- | --- | --- |
| Usual | 0.6, 0.3, 0.3 | 1.2 | 0.5, 0.25, 0.25 | below |
| A tie | 0.4, 0.4, 0 | 0.8 | 0.5, 0.5, 0 | below, which is declared first |
| All zero | 0, 0, 0 | 0 | 1/3, 1/3, 1/3 | below, which is declared first |

The example uses logistic regression, because this package has it, and the nine children above.

```csharp
var separate = Classifiers.OneVersusRest(levels, Classifiers.Logistic(penalty: 1.0)).Fit(hours, grades);
var two = Tensor.Create(new double[] { 2, 9 }, [2, 1]);
var combined = separate.PredictProbabilities(two); // 0.680, 0.310, 0.010 and 0.006, 0.441, 0.553
string[] chosen = separate.PredictLabels(two); // "below" and "above"
double[] aboveAlone = separate.Models[2].PredictProbabilities(two); // 0.011 and 0.716
```

```fsharp
let separate = Classifiers.OneVersusRest(levels, Classifiers.Logistic(penalty = 1.0)).Fit(hours, grades)
let two = column [| 2.; 9. |]
let combined = separate.PredictProbabilities two // 0.680, 0.310, 0.010 and 0.006, 0.441, 0.553
let chosen = separate.PredictLabels two // "below" and "above"
let aboveAlone = separate.Models[2].PredictProbabilities two // 0.011 and 0.716
```

**When to use it.** For logistic regression, prefer `Classifiers.MultinomialLogistic`, which fits all the classes
together. For a classifier that knows only two labels, compare this one with others on
[held-out rows](#compare-plans-for-several-classes).

**What the probabilities mean.** They are only as good as the separate models. Nothing calibrates them. So among rows
with a result of 0.5 for a class, the share that is in the class can differ from one half.

**Very small probabilities.** The calculation starts from the log odds, which stay finite where a probability rounds
to 0. A row with log odds of −800, −801 and −900 gets about 0.73, 0.27 and 0. `PredictLogOdds` returns these raw scores,
with one column per class. Two log odds above about 37 can both give a probability of 1, and then the classes tie.

**What each fit gets.** Each model gets the same rows, weights, seed and number of workers. So it is the model that the
classifier gives alone with the targets in the table. The fits run one after another. Row weights and missing features
work if the classifier for two labels accepts them.

**What is rejected.** The classifier must have a probability threshold of 0.5. Another one would have no effect here, so
it is an error. Its rule for a tie has no effect either. A class without a training row is an error before the first
fit. You cannot save the combined model yet.

**If a fit fails.** The call throws an `InvalidOperationException` that names the class. Its inner exception is the
original error. That one can mention the labels in the first table above, where 1 is the class and 0 is all the others.
For example, early stopping can hold out every row of a rare class:

```text
The fit for class 'above' failed: Every row to train on has the label 0, but a classifier needs rows with both labels. A stratified holdout keeps some of each. (Parameter 'targets')
```

[trees-classes]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Trees/README.md#predict-several-classes

### Score predictions of several classes

**Log loss** is the mean of −ln(p), where p is the probability that the model gave to the class that occurred. Lower is
better. In the example, two children have p = 0.5 and two have p = 0.25, so the loss is 1.5 × ln 2.

If a class occurs and its probability was 0, the loss is infinite. `MulticlassLogLoss` does not replace the 0 with a
small number, because that number would decide the score. A row with weight 0 does not add to the loss.

Each row of probabilities must add up to 1 within 0.000001, which leaves room for rounding in single precision. The
method uses the numbers as they are and does not rescale them.

**A confusion matrix** counts how often each class was predicted for each class that occurred. The actual classes are
on the rows and the predicted classes on the columns. The baseline predicts "expected" for every child:

| Actual | Predicted below | Predicted expected | Predicted above |
| --- | --- | --- | --- |
| below | 0 | 1 | 0 |
| expected | 0 | 2 | 0 |
| above | 0 | 1 | 0 |

**Accuracy** is the share of rows on the diagonal, here 2 of 4. `GetCount` counts rows. `GetWeight` adds their weights,
and `Accuracy` uses the weights. To start from probabilities, call `MulticlassDecisionsFromProbabilities`. It applies the
rule for ties above. An unobserved class has a row of zeros. A class the model never predicts has a column of zeros.

### Validate a classifier for several classes

`CrossValidate` holds out each fold in turn, as [for other plans](#validate-a-plan). Pass the scores first. Two scores
support several classes, `ValidationScore.LogLoss` and `ValidationScore.MulticlassAccuracy`.

```csharp
var months = Tensor.Create(new double[] { 60, 63, 66, 71, 75, 80, 84, 90 }, [8, 1]);
string[] results = ["below", "expected", "expected", "above", "below", "expected", "expected", "above"];
var measures = new ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy);
var checkedPlan = Validation.CrossValidate(measures, Classifiers.ClassShares(levels), months, results,
    Splits.StratifiedKFold(2, results));

double heldOutLoss = checkedPlan.PooledScore; // 1.040
double heldOutAccuracy = checkedPlan.Metrics[1].PooledScore.Value; // 0.5
double firstAbove = checkedPlan.Probabilities[0, levels.IndexOf("above")]; // 0.25
int missedAbove = checkedPlan.CountDecisions().GetCount("above", "expected"); // 2
```

```fsharp
let months = column [| 60.; 63.; 66.; 71.; 75.; 80.; 84.; 90. |]
let results = [| "below"; "expected"; "expected"; "above"; "below"; "expected"; "expected"; "above" |]
let measures = ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy)
let checkedPlan =
    Validation.CrossValidate(
        measures, Classifiers.ClassShares levels, months, results, Splits.StratifiedKFold(2, results))

let heldOutLoss = checkedPlan.PooledScore // 1.040
let heldOutAccuracy = checkedPlan.Metrics[1].PooledScore.Value // 0.5
let firstAbove = checkedPlan.Probabilities[ReadOnlySpan<nativeint> [| 0n; 2n |]] // 0.25
let missedAbove = checkedPlan.CountDecisions().GetCount("above", "expected") // 2
```

`Probabilities` has one row per observation and one column per declared class. The columns stay the same if a test fold
lacks a class. A row that is never held out has `NaN` in each column and null in `PredictedLabels`. Pass a fold to
`CountDecisions` to count its rows alone.

**Every training set needs every class.** If the training rows of a fold lack a class, the call throws
`ArgumentException` before it fits anything. The message names the fold and the class. A rare class makes this likely.
`Splits.StratifiedKFold` avoids it if every fitting weight is above 0. It balances the numbers of rows and does not see
the weights. It needs at least as many rows of each class as there are folds.

**Sparse features.** The same call takes a `SparseMatrix<double>`. Here it uses the messages from
[the sparse example](#classify-sparse-features-into-several-classes).

```csharp
var routerPlan = Classifiers.MultinomialLogistic(topics, penalty: 0.5);
var routerCheck = Validation.CrossValidate(measures, routerPlan, tickets, subjects, Splits.KFold(2, shuffle: false));
double routerLoss = routerCheck.PooledScore; // 0.574
double routerAccuracy = routerCheck.Metrics[1].PooledScore.Value; // 5/6
```

```fsharp
let routerPlan = Classifiers.MultinomialLogistic(topics, penalty = 0.5)
let routerCheck = Validation.CrossValidate(measures, routerPlan, tickets, subjects, Splits.KFold(2, shuffle = false))
let routerLoss = routerCheck.PooledScore // 0.574
let routerAccuracy = routerCheck.Metrics[1].PooledScore.Value // 5/6
```

Each fit gets a sparse matrix of its training rows. The scores can use [row weights](#weight-the-rows), but the fits cannot.
So pass `WeightUse.ScoreOnly` to `WithWeights`. With any other use the call throws `NotSupportedException` before the
first fit.

No step makes a dense copy of the features, and the result does not depend on the number of workers. On the word counts
from the [size test](#classify-sparse-features-into-several-classes), five folds with four workers took 3 or 8 seconds,
depending on the penalty. The process never used more than 1 GB.

### Compare plans for several classes

`SelectBest` also takes a list of classifiers for several classes. It validates each plan on the same folds and fits the
winner to all rows. This example compares three penalties for the nine children above:

```csharp
double[] strengths = [10, 1, 0.1];
var readingPlans = strengths.Select(strength => Pipeline.Start(Transforms.Standardize())
    .Then(Classifiers.MultinomialLogistic(levels, strength))).ToArray();
var choice = Validation.SelectBest(new ValidationScores(ValidationScore.LogLoss), readingPlans, hours, grades,
    Splits.KFold(9));

double chosenStrength = strengths[choice.BestIndex]; // 1
double smallestLoss = choice.Best.PooledScore; // 1.034. The others have 1.259 and 1.091.
string[] forReaders = choice.Model.PredictLabels(readers); // "below" and "expected"
```

```fsharp
let strengths = [ 10.; 1.; 0.1 ]
let readingPlans: IMulticlassClassifier<_> list =
    [ for strength in strengths ->
        Pipeline.Start(Transforms.Standardize()).Then(Classifiers.MultinomialLogistic(levels, strength)) ]
let choice =
    Validation.SelectBest(
        ValidationScores ValidationScore.LogLoss, readingPlans, hours, grades, Splits.KFold 9)

let chosenStrength = strengths[choice.BestIndex] // 1
let smallestLoss = choice.Best.PooledScore // 1.034. The others have 1.259 and 1.091.
let forReaders = choice.Model.PredictLabels readers // "below" and "expected"
```

The second reader gets "above" from the model in the first example and "expected" from this one. The penalty is 1 in
both, but here it applies to hours in standard deviations. That makes it stronger, because one standard deviation is
about 2.6 hours.

`Best` is the validation of the winner, with its held-out probabilities and decisions. The scores helped to choose the
plan, so they are [a little too good](#compare-plans-and-keep-the-best). Every plan must have the same classes in the
same order. You can also
[search a grid or sample settings](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/machine-learning-api.md#search-a-grid-or-sample-settings)
with a function that builds each plan.

You can [save the winner](#save-a-classifier-for-several-classes). To compare plans that start from text, see
[the next section](#classify-documents-into-several-classes). Nested and repeated selection and learning curves do not
support several classes yet. Neither does a comparison on
[sparse features](#classify-sparse-features-into-several-classes).

### Classify documents into several classes

End a [text pipeline](#classify-documents) with a classifier for several classes. These are the six messages behind the
counts in the [sparse example](#classify-sparse-features-into-several-classes), and the example compares two penalties:

```csharp
string[] mail =
    ["invoice invoice", "invoice parcel parcel", "refund", "invoice refund", "parcel", "refund refund"];
double[] mailPenalties = [5, 0.5];
var mailPlans = mailPenalties.Select(penalty => TextPipeline.Start(Transforms.CountWords())
    .Then(Classifiers.MultinomialLogistic(topics, penalty))).ToArray();
var mailChoice = Validation.SelectBest(measures, mailPlans, mail, subjects, Splits.KFold(2, shuffle: false));

double mailPenalty = mailPenalties[mailChoice.BestIndex]; // 0.5
double mailLoss = mailChoice.Best.PooledScore; // 0.574
string[] sortedMail = mailChoice.Model.PredictLabels(["Where is my parcel?"]); // "delivery"
```

```fsharp
let mail = [ "invoice invoice"; "invoice parcel parcel"; "refund"; "invoice refund"; "parcel"; "refund refund" ]
let mailPenalties = [ 5.; 0.5 ]
let mailPlans =
    [ for penalty in mailPenalties ->
        TextPipeline.Start(Transforms.CountWords()).Then(Classifiers.MultinomialLogistic(topics, penalty)) ]
let mailChoice = Validation.SelectBest(measures, mailPlans, mail, subjects, Splits.KFold(2, shuffle = false))

let mailPenalty = mailPenalties[mailChoice.BestIndex] // 0.5
let mailLoss = mailChoice.Best.PooledScore // 0.574
let sortedMail = mailChoice.Model.PredictLabels [ "Where is my parcel?" ] // "delivery"
```

Each fit learns its words from its own training documents, and so does the final fit to all of them. The model ignores a
word that it did not learn, such as `where`. A message without a known word gets its probabilities from the intercepts
alone. To scale the counts or weight the words, insert `.Then(Transforms.ScaleSparse())` or
`.Then(Transforms.WeightWords())` before the classifier.

`CrossValidate` takes one such plan, and `SelectBest` also takes a grid of settings. The rules for the classes are
[those for dense features](#validate-a-classifier-for-several-classes). Only the scores can use weights, with
`WeightUse.ScoreOnly`. You can [save the winner](#save-a-classifier-for-documents-and-several-classes).

### Write a classifier for several classes

Derive the plan from `MulticlassClassifier<TModel>` and the fitted model from `MulticlassClassificationModel`. The base
classes check the data. `FitCore` gets the position of each row's class instead of its label. The model writes its
probabilities row by row, in class order. `PredictLabels` asks for a batch of rows at a time to save memory, so the
probabilities of a row must not depend on the other rows.

For sparse features there is no base class. Implement `ISparseMulticlassClassifier<TModel>` and
`ISparseMulticlassClassificationModel`, and check the data yourself.

## Divide rows into clusters

`Clusterers.KMeans` divides rows into the number of **clusters** that you ask for, without targets. Each cluster has a
**center**, the mean of its rows. The fit looks for centers that make the sum of the squared distances from the rows to
their centers small. The model then gives each new row the number of the closest center.

```csharp
var visits = Tensor.Create(new double[] { 0, 2, 8, 10 }, [4, 1]);
KMeansModel clusters = Clusterers.KMeans(clusters: 2).Fit(visits, new FitOptions { Seed = 42 });
double sum = clusters.SumOfSquaredDistances; // 4: every row is 1 away from its center, 1 or 9.

var newVisits = Tensor.Create(new double[] { 3, 7, -5 }, [3, 1]);
int[] assigned = clusters.Assign(newVisits); // The first and last rows get the same number.
```

```fsharp
let visits = column [| 0.; 2.; 8.; 10. |]
let clusters = Clusterers.KMeans(clusters = 2).Fit(visits, FitOptions(Seed = 42UL))
let sum = clusters.SumOfSquaredDistances // 4: every row is 1 away from its center, 1 or 9.

let newVisits = column [| 3.; 7.; -5. |]
let assigned = clusters.Assign newVisits // The first and last rows get the same number.
```

The numbers run from 0 and have no order or meaning. Another seed can number the same clusters differently. Read the
centers from `clusters.Centers`, which has one row per cluster.

Before you rely on the clusters:

* **Put the features on one scale.** A feature with large numbers counts for more in a distance. Fit
  `Transforms.Standardize()` on the training rows, and apply the same fitted scaler to new rows.
* **Choose the number of clusters yourself.** The sum falls as you add clusters, down to 0 when every different row has
  its own. The smallest sum therefore cannot tell you how many there are. The fit finds clusters even in rows without
  groups.
* **Use several starts.** A fit can stop at clusters that other first centers would improve. It starts 10 times by
  default and keeps the smallest sum. More starts take longer and find a smaller sum more often, but cannot promise the
  smallest one.

To supply the first centers yourself, use `KMeansFrom`. Cluster `i` starts from row `i`, and the fit makes no random
choices.

```csharp
var first = Tensor.Create(new double[] { 0, 10 }, [2, 1]);
KMeansModel fromZeroAndTen = Clusterers.KMeansFrom(first).Fit(visits);
int[] middle = fromZeroAndTen.Assign(Tensor.Create(new double[] { 5 }, [1, 1])); // 0
```

```fsharp
let first = column [| 0.; 10. |]
let fromZeroAndTen = Clusterers.KMeansFrom(first).Fit visits
let middle = fromZeroAndTen.Assign(column [| 5. |]) // [| 0 |]
```

The centers are 1 and 9, and 5 lies halfway between them. If several centers are equally close, the lowest number wins.
Rounding of the distances can also decide between centers that are this close.

The same seed, rows and settings give the same clusters with any number of workers. A fit needs at least as many
different rows as clusters. If a center loses all its rows, it moves to the row that is farthest from its own center, so
no cluster of a fitted model is empty.

A start ends when no row changes its cluster, or when an iteration lowers the sum by no more than the share `tolerance`,
by default 0.001%. A start that needs more than `maxIterations` does not count. If none is left, the fit throws an
`InvalidOperationException` rather than return centers that are still moving.

The fit compares rows with centers in blocks, so the distances take at most 512 KiB for each worker. See
[time and memory](https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/benchmarks/KMeans.md) for
measurements. [Save the model](#save-clusters) to assign rows in another program.

### Find clusters after a projection

With many columns, small random differences in each of them add up and can hide the groups. You can [reduce the number
of columns](#reduce-the-number-of-columns) first and compare the components instead. `ProjectionPipeline` fits both
steps to the same training rows. The fitted pipeline then projects each new row and gives it the number of the closest
center.

```csharp
var scores = Tensor.Create(new double[] { 0, 0, 2, 2, 8, 8, 10, 10 }, [4, 2]);
var reduced = ProjectionPipeline.Start(Transforms.PrincipalComponents(count: 1))
                                .Then(Clusterers.KMeans(clusters: 2));
FittedKMeansPipeline groups = reduced.Fit(scores, new FitOptions { Seed = 42 });

var newScores = Tensor.Create(new double[] { 1, 3, 9, 7, 3, 1 }, [3, 2]);
int[] numbers = groups.Assign(newScores); // The first and last rows get the same number.
```

```fsharp
let scores =
    Tensor.Create([| 0.; 0.; 2.; 2.; 8.; 8.; 10.; 10. |], ReadOnlySpan<nativeint>([| 4n; 2n |]))

let reduced =
    ProjectionPipeline.Start(Transforms.PrincipalComponents(count = 1)).Then(Clusterers.KMeans(clusters = 2))

let groups = reduced.Fit(scores, FitOptions(Seed = 42UL))

let newScores = Tensor.Create([| 1.; 3.; 9.; 7.; 3.; 1. |], ReadOnlySpan<nativeint>([| 3n; 2n |]))
let numbers = groups.Assign newScores // The first and last rows get the same number.
```

`groups.Components` gives the means and axes, and `groups.Model` the clusters. A center has one value per component. First
centers for `KMeansFrom` therefore also need one column per component.

* **Put the features on one scale yourself.** The pipeline does not do so. If your columns have different units, call
  `Transforms.Standardize().Fit(x)`, and use its `Transform` on the training rows and on every new row. The saved file
  does not hold that step.
* **What the projection drops is gone.** Two groups that differ only in a dropped direction end up in one cluster. A
  component with a small variance can still separate groups, so look at the clusters for more than one `count`.

## Validate a plan

A training error tells you how well the model fits rows it has seen. To estimate error on new rows, set aside a
**test fold**, fit on the remaining rows and predict the rows in that fold. In K-fold cross-validation each fold takes
a turn as the test fold. Here the three observations from the first regression example give three fits, each trained
on two observations.

```csharp
var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = 2 };
var measures = new ValidationScores(ValidationScore.RootMeanSquaredError);
var report = Validation.CrossValidate(measures, plan, x, y, Splits.KFold(3), options);
double rmse = report.PooledScore;
```

```fsharp
let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 2)
let measures = ValidationScores(ValidationScore.RootMeanSquaredError)
let report = Validation.CrossValidate(measures, plan, x, y, Splits.KFold(3), options)
let rmse = report.PooledScore
```

`ValidationScores` names one or more measures, and can also [keep each fold's model](#keep-each-folds-model). There are
[other ways to ask for a score](#ways-to-ask-for-a-score).

Validation fits the entire plan on each training partition. The default is serial execution with shuffled rows. Multiple
workers run independent folds, each fit using one worker. Outside validation, `MaxDegreeOfParallelism` lets a ridge fit
with many rows and columns share part of its work between that number of workers. The other models in this package fit
with one. No result depends on the number of workers. Use `shuffle: false` for contiguous partitions. Reuse
`report.Seed` to replay a shuffled split.

`FoldAssignments` and `Predictions` follow input order. `MeanFoldScore` weights each fold equally. Finite scores use the
same cancellation-aware mean as the mean regressor. A `NaN` score or infinities of opposite signs produce `NaN`.
`PooledScore` scores all held-out predictions together.

A failed fold aborts the run with its own exception, or that of the first such fold if several fail. A failure takes
precedence over a cancellation: if the run is canceled as well, the exception comes from the first fold, in fold order,
that failed before the run stopped.

**Why the two summaries differ.** Here each test fold has just one row. The absolute errors are 3, 1.5 and 0.3.
Each fold's root mean squared error (RMSE) is its one absolute error, so the mean is (3 + 1.5 + 0.3) / 3 = 1.6.
Pooling the predictions gives √((3² + 1.5² + 0.3²) / 3), about 1.944. Squaring before averaging gives the largest
error more influence.

| Measure | How to read it |
| --- | --- |
| `MeanAbsoluteError` | Average distance from the target, in the target's units. Here it is 1.6. |
| `MedianAbsoluteError` | Middle distance after sorting, or the average of the middle two. Here it is 1.5. |
| `RootMeanSquaredError` | Also in the target's units. A large miss costs more than in the mean absolute error. |
| `RSquared` | Compare squared errors with always predicting the mean of the targets being scored. A perfect prediction scores 1, the mean scores 0 and a worse prediction scores below 0. |

R² is undefined (`NaN`) for constant targets, including each one-row fold here. The pooled R² can still be defined
because the targets vary across the three rows.

### Ways to ask for a score

With the same seed, the calls to `CrossValidate` below use the same folds and predictions. They differ in what they score
and in the name that the report shows.

| What you pass | What is scored | Heading in the report |
| --- | --- | --- |
| `ValidationScores` | Each measure in the list | The name of each measure |
| No measure | Root mean squared error | `RootMeanSquaredError` |
| A function of targets and predictions, after the split | That function | `Score` |

The library does not guess a name for a function, so `report.Metrics` is then empty. To name your own function, wrap it
in a [`ValidationScore`](#score-the-same-predictions-several-ways).

Classifiers of documents and classifiers for several classes always need `ValidationScores`.

**Where the scores go.** The position of `ValidationScores` depends on the call to `Validation`.

| Call | Position of `ValidationScores` |
| --- | --- |
| `CrossValidate` | First, before the plan |
| `CrossValidateRepeated` | After the split. Without them it uses root mean squared error. |
| Either call with a [classifier of documents](#classify-documents) for two labels | Second, after the classifier |

If you write the names of the arguments, as in `scores: measures`, the order does not matter.

To pass a function in F#, turn it into a `RegressionMetric`. The lambda selects the overload without row weights.

```csharp
var unnamed = Validation.CrossValidate(plan, x, y, Splits.KFold(3), Metrics.RootMeanSquaredError, options);
```

```fsharp
let rootMeanSquaredError =
    RegressionMetric(fun targets predictions -> Metrics.RootMeanSquaredError(targets, predictions))

let unnamed = Validation.CrossValidate(plan, x, y, Splits.KFold(3), rootMeanSquaredError, options)
```

### Print validation scores

Print `report` for a table with one row per fold. Each named measure has its own column. A score from a function without
a name appears under `Score`. The `Mean` row weights folds equally. The `Pooled` row scores all held-out
predictions together. The two can differ even when the folds are the same size.

```csharp
Console.Write(report);
var markdown = Axiotypic.Content.MarkdownContentWriter.Render(report);
```

```fsharp
System.Console.Write(report)
let markdown = Axiotypic.Content.MarkdownContentWriter.Render(report)
```

A nested result also shows the zero-based index of the plan chosen in each outer fold. Folds reuse observations,
so their scores are not independent. Their spread is not a standard error. After `EvaluateThreshold`, a `Threshold`
column shows the cutoff that each fold chose.

An undefined score prints as `NaN`. A note names its folds and gives the reason, if the result holds one. On a terminal
that is too narrow for every measure, `ConsoleContentWriter` leaves out measures from the middle and says how many.

By default the table shows up to 20 folds. It keeps the first and last folds and counts those it skips. Both summaries
use all folds. Pass `ContentOptions` to the writer to change `MaxRows`, `MaxDigits` or the culture.

Use the same calls with a result from `SelectBest`, `SelectThreshold` or `SelectBestRepeated` to see each plan's pooled
scores and, for a threshold search, its exact cutoff and tie rule. A repeated search shows the mean across repetitions.
The table marks the winner with `(best)` and keeps it even if only one row fits. Its score is optimistic because the
search used it to choose the plan. To estimate how well the search works on new data, use nested validation.

`CrossValidateRepeated` and `EvaluateSelectionRepeated` show each repetition's pooled scores and fold means. The latter
also lists which plan won in each outer split. The final row averages all repetitions, even those left out by
`MaxRows`. Repeated predictions for the same observation are dependent.

### Keep each fold's model

Set `KeepModels` to keep the models that made the predictions. With the same seed, the folds, predictions and scores stay
the same. For a row that was held out, its entry in `FoldAssignments` is the position of its model in `FoldModels`. For
example, find the model that predicted the last row and read its ridge slope. The other two rows have standardized
features −1 and 1 and targets 1 and 4. With a penalty of 3, the slope is (4 − 1) / (2 + 3) = 0.6.

```csharp
var keep = new ValidationScores(ValidationScore.RootMeanSquaredError) { KeepModels = true };
var kept = Validation.CrossValidate(keep, plan, x, y, Splits.KFold(3), options);
var foldModel = kept.FoldModels[kept.FoldAssignments[2]];
double slope = foldModel.Model.Slopes[0]; // 0.6
```

```fsharp
let keep = ValidationScores(ValidationScore.RootMeanSquaredError, KeepModels = true)
let kept = Validation.CrossValidate(keep, plan, x, y, Splits.KFold(3), options)
let foldModel = kept.FoldModels[kept.FoldAssignments[2]]
let slope = foldModel.Model.Slopes[0] // 0.6
```

`FoldModels` follows the order of `FoldScores`. Each entry holds the whole fitted plan, including any transforms. A
holdout has one model. Check for an assignment of -1 before indexing the list if a split can leave rows for training
only. Keeping many large models can use a lot of memory, so `FoldModels` is empty unless you ask for them.

`KeepModels` works for every kind of plan that takes `ValidationScores`. Some regressors also have
`CrossValidateWithModels`, which always keeps the models. It does not take `ValidationScores`.

| Plan | `CrossValidateWithModels` |
| --- | --- |
| Regressor with dense or sparse features | In `Validation`. Pass a function, or no measure. |
| Ridge regression on a data frame | [In `FrameValidation`][frame-ridge]. Pass a function. |
| Regressor for documents, or any classifier | None. Set `KeepModels`. |

### Accept missing features in your own regressor

If your regressor handles missing features, override `AcceptsMissingFeatures` to return `true` on both
`Regressor<TModel>` and `RegressionModel`. If you implement the interfaces directly, provide the same property.
Validation then passes NaN through to fitting and prediction. A sparse regressor can also accept stored NaN values. An
unstored entry still means zero.

Every step in a pipeline must accept missing features. Both `Standardize` and `ScaleSparse` require finite values.
Validation always rejects infinite features and requires a finite target for every row.

### Choose the rows to hold out

`KFold` can train on one visit of a child and test on another. The score then says little about children that the model
has not seen. Pass a label for each row to keep the rows of each child together.

```csharp
string[] children = ["Ann", "Ann", "Ben", "Ben", "Cat", "Cat"];
var visits = Tensor.Create(new double[] { 1, 2, 3, 4, 5, 6 }, [6, 1]);
double[] scores = [2, 4, 5, 4, 5, 9];

var byChild = Validation.CrossValidate(plan, visits, scores, Splits.GroupKFold(3, children));
double error = byChild.PooledScore; // 1.735
```

```fsharp
let children = [| "Ann"; "Ann"; "Ben"; "Ben"; "Cat"; "Cat" |]
let visits = column [| 1.; 2.; 3.; 4.; 5.; 6. |]
let scores = [| 2.; 4.; 5.; 4.; 5.; 9. |]

let byChild = Validation.CrossValidate(plan, visits, scores, Splits.GroupKFold(3, children))
let error = byChild.PooledScore // 1.735
```

| Split | What it holds out |
| --- | --- |
| `KFold(folds)` | Every row once, in folds of about the same size. |
| `GroupKFold(folds, groups)` | Every row once. Rows with the same label are in the same fold. The largest groups are given out first, each to the fold with the fewest rows. |
| `StratifiedKFold(folds, classes)` | Every row once. The rows of each class are spread evenly, so that every fold has its share of a rare outcome. |
| `StratifiedGroupKFold(folds, groups, classes)` | Every row once. Rows of one group stay together. The rule tries to spread each class evenly. |
| `Holdout(share)` | One share of the rows, such as 0.2, chosen at random. The model is fitted once. |
| `GroupHoldout(share, groups)` | Whole groups that together have about that share of the rows. |
| `StratifiedHoldout(share, classes)` | That share of the rows of each class. |
| `StratifiedGroupHoldout(share, groups, classes)` | Whole groups that together have about that share of each class. |
| `FromAssignments(assignments)` | The rows that you choose. Give each row the number of its fold, or -1 to use it only for training. |

A label can be a string, a number or any other value that implements `IEquatable<T>`. A series works too. If it has
declared categories, their equality rules decide which labels match. A missing label is an error, and so are fewer
groups than folds. `StratifiedKFold` needs at least one row of each class for each fold. The two splits that take groups
and classes accept a rarer class, so a fold can have none of its rows. Call `Draw` on the split to [see the
counts][group-class] before you fit.

Every split is a `ValidationSplit`, so use that type for a split in your own methods. The first three are also a
`KFoldSplit`, which holds out every row once.

Pass `report.FoldAssignments` to `Splits.FromAssignments` to give another plan the same folds. Rows that no fold holds
out have the assignment -1 and the prediction `NaN`. Only optional training scores include them.

To repeat a split with new draws, or to choose both the training rows and the test rows, see [Repeat validation or
choose both sides of a split][repeated].

### Validate a plan on sparse features

`CrossValidate` takes a `SparseMatrix<double>` in the same way, with any of these splits, and never makes a dense
matrix. This tests one penalty on the counts and scores of the
[example with three documents](#fit-features-that-are-mostly-zero).

```csharp
var measures = new ValidationScores(ValidationScore.RootMeanSquaredError);
var sparsePlan = Regressors.SparseRidge(penalty: 1.0);
var sparseReport = Validation.CrossValidate(measures, sparsePlan, counts, scores, Splits.KFold(3));
double sparseError = sparseReport.PooledScore; // 2.193
```

```fsharp
let measures = ValidationScores(ValidationScore.RootMeanSquaredError)
let sparsePlan = Regressors.SparseRidge(penalty = 1.0)
let sparseReport = Validation.CrossValidate(measures, sparsePlan, counts, [| 3.; 1.; 5. |], Splits.KFold(3))

let sparseError = sparseReport.PooledScore // 2.193
```

**Prepare the features inside each fold.** A word count uses only its own document, so you can count before you split.
The choice of words can use many documents, so let each fold [learn its own words](#validate-a-plan-on-documents).
A factor for a column is different if it comes from several rows, such as one over the number of documents with that
word. If you compute it from all rows, each fit learns something about the rows that test it. A `SparsePipeline` learns
its [scales](#scale-sparse-columns) from the training rows of each fold. For other factors, write a plan of your own.
Implement `ISparseRegressor<TModel>`, compute the factors in `Fit` from the rows that it gets, and return an
`ISparseRegressionModel` that applies the same factors before it predicts. Some words can occur only in the held-out
rows. The fit then counts no document with that word, so use a factor of 1 rather than divide by zero.

**One failed fit stops the run.** A small penalty can need more iterations than the plan allows. A looser tolerance
makes each fit faster and is often enough to [compare penalties](#compare-plans-and-keep-the-best). In a test on made-up
data with 10,000 rows and 100,000 columns, 10⁻⁴ instead of 10⁻⁸ saved about a third of the time and changed the error by
less than one part in a million.

### Validate a plan on documents

`CrossValidate` takes documents with a [plan for documents](#fit-a-model-to-documents). Each fold learns its words from
its own training documents. This holds out the first and fourth documents together.

```csharp
var measures = new ValidationScores(ValidationScore.RootMeanSquaredError);
var textReport = Validation.CrossValidate(measures, textPlan, orders, prices,
    Splits.FromAssignments([0, -1, -1, 0, -1, -1]));
Console.WriteLine($"{textReport.Predictions[0]:F3} {textReport.Predictions[3]:F3}"); // 3.375 3.375
```

```fsharp
let measures = ValidationScores(ValidationScore.RootMeanSquaredError)

let textReport =
    Validation.CrossValidate(measures, textPlan, orders, prices, Splits.FromAssignments [| 0; -1; -1; 0; -1; -1 |])

printfn $"{textReport.Predictions[0]:F3} {textReport.Predictions[3]:F3}" // 3.375 3.375
```

**Why the words belong in the fold.** The plan keeps words that at least two documents contain. In the four training
documents, only `apple` and `red` do. A list from all six documents would also have `green`, `pear` and `plum`, and the
predictions would be 3.318 and 3.545. The held-out documents would then have helped to choose the features. Without a
minimum, the ridge predictions would be the same either way, because a word that no training document contains gets a
slope of zero.

**A fold can have no words.** If no word occurs in enough training documents, `CrossValidate` throws an
`ArgumentException`. A [search](#choose-a-text-pipeline) stops and names the plan and fold. Lower the minimum or
use more folds so that each one trains on more documents.

### Validate a classifier

`CrossValidate` takes a classifier too, with dense or sparse features. `Predictions` then holds the probability of the
positive label for each held-out row. This outcome has three positive rows in six. Each row is held out alone, so the
other five hold two or three positive rows.

```csharp
double[] outcomes = [1, 0, 0, 1, 0, 1];
var brier = new ValidationScores(ValidationScore.BrierScore);
var byRow = Validation.CrossValidate(brier, Classifiers.PositiveShare(), visits, outcomes, Splits.KFold(6), options);
double heldOut = byRow.Predictions[0]; // 0.4, which is 2 of 5
double squaredError = byRow.PooledScore; // 0.36
```

```fsharp
let outcomes = [| 1.; 0.; 0.; 1.; 0.; 1. |]
let brier = ValidationScores(ValidationScore.BrierScore)
let byRow = Validation.CrossValidate(brier, Classifiers.PositiveShare(), visits, outcomes, Splits.KFold(6), options)
let heldOut = byRow.Predictions[0] // 0.4, which is 2 of 5
let squaredError = byRow.PooledScore // 0.36
```

**Score.** A metric gets the probabilities as its predictions. As its targets it gets 1 for the positive label and 0 for
the negative label, whatever the two labels are. Here every probability is 0.6 away from its target, so each squared
difference is 0.36. The Brier score is their mean. A constant probability of 0.5 scores 0.25, and a perfect classifier
scores 0.

**Without a measure** the score is the root mean squared error of the probabilities, and the report calls it
`RootMeanSquaredError`. It is the square root of the Brier score, so it would be 0.6 here. Do not compare one with the
other.

In a metric, call `Metrics.BrierScore` and not `Metrics.BrierScoreFromLabels`, which would encode the labels a second
time. If the original labels are 0 and 1 and 0 is the positive label, that swaps them and gives a wrong score without
an error. The same holds for every metric that has a form for the original labels.

**Every training set needs both labels.** If the training rows of a fold have one label only, the call throws
`ArgumentException` before it fits anything, and the message gives the number of the fold. This can happen if one
label is rare. Use `Splits.StratifiedKFold(folds, outcomes)` to spread the rows of each label over the folds.

**Name the cancellation token** if you pass it without options: `cancellationToken: token` in C# and
`cancellationToken = token` in F#. In F# 11, a function that passes its own `plan` on to `CrossValidate` needs a type for
it, such as `(plan: IBinaryClassifier<_>)`.

### Compare plans and keep the best

`SelectBest` tries a list of plans on the same folds, then fits the one with the best score to all rows. This example
chooses a ridge penalty. It keeps four of twelve students out of the choice, to test the chosen model on them.

```csharp
// Hours of practice and test marks. The students are in random order, so the last four are a random choice.
double[] hours = [7, 2, 11, 5, 1, 9, 12, 4, 8, 3, 10, 6];
double[] marks = [59, 53, 68, 58, 52, 65, 72, 52, 61, 53, 61, 55];
var training = Tensor.Create(hours[..8], [8, 1]);
var unseen = Tensor.Create(hours[8..], [4, 1]);

double[] penalties = [1, 10, 100];
var plans = penalties.Select(penalty => Regressors.Ridge(penalty)).ToArray();
var selection = Validation.SelectBest(plans, training, marks[..8], Splits.KFold(4), Metrics.RootMeanSquaredError,
    BestScore.Smallest, options: options);

double bestPenalty = penalties[selection.BestIndex]; // 10
double marksPerHour = selection.Model.Slopes[0]; // 1.687
double bestError = selection.Scores[selection.BestIndex].PooledScore; // 2.532
double fairError = Metrics.RootMeanSquaredError(marks[8..], selection.Model.Predict(unseen)); // 3.425
```

```fsharp
let hours = [| 7.; 2.; 11.; 5.; 1.; 9.; 12.; 4.; 8.; 3.; 10.; 6. |]
let marks = [| 59.; 53.; 68.; 58.; 52.; 65.; 72.; 52.; 61.; 53.; 61.; 55. |]
let training = column hours[..7]
let unseen = column hours[8..]

let penalties = [ 1.; 10.; 100. ]
let plans: IRegressor<_> list = [ for penalty in penalties -> Regressors.Ridge penalty ]

let selection =
    Validation.SelectBest(
        plans,
        training,
        marks[..7],
        Splits.KFold(4),
        rootMeanSquaredError,
        BestScore.Smallest,
        options = options
    )

let bestPenalty = penalties[selection.BestIndex] // 10
let marksPerHour = selection.Model.Slopes[0] // 1.687
let bestError = selection.Scores[selection.BestIndex].PooledScore // 2.532
let fairError = Metrics.RootMeanSquaredError(marks[8..], selection.Model.Predict unseen) // 3.425
```

**Selection can make a score look too good.** The winner may have been lucky on these particular folds. For a fair
estimate, keep some rows out of the call and score `selection.Model` on them, as above. Use them once. If you go back
and change the plans to improve that score, it is no longer fair. With as few rows as here, either error can be the
larger one by chance. If several rows belong to one person, keep all of them on the same side.
`SparseMatrix<double>.SelectRows` picks the rows of a sparse matrix.

**Say which score is best.** An error is best when it is smallest, and R² when it is largest. With a `RegressionMetric`,
pass `BestScore.Smallest` or `BestScore.Largest`. By default this call compares pooled scores. To compare the means of
the fold scores, pass `ComparedScore.MeanOfFolds`. The two can favor different plans. For the area under the ROC curve,
[use the mean](#score-yes-or-no-predictions). If two scores are equal, the plan earlier in the list wins, so put the
simplest one first.

**Which plans fit in one list.** Compare plans that take the same kind of input and predict the same kind of outcome.
For example, the F# list above has type `IRegressor<RidgeRegressionModel> list`. The underscore in `IRegressor<_>`
lets the compiler infer the model type. Use `ISparseRegressor<_>` for sparse features and
`TextRegressionPipeline<_>` for [documents](#choose-a-text-pipeline). Classifiers use `IBinaryClassifier<_>` or
`ISparseBinaryClassifier<_>` and must agree on both labels. Use `IMulticlassClassifier<_>` for
[several classes](#compare-plans-for-several-classes), which must be the same and in the same order.

**Compare a baseline with ridge in F#.** These two plans return different types of models. Both models implement
`IRegressionModel`, so the search can treat either winner as a predictor. C# can make this conversion implicitly.
In F#, convert each plan before building the list. The helper uses a checked cast (`:?>`) and limits `'Model` to
reference types. This works because the plan only returns a model. It never requires a specific model as input.

```fsharp
let asPlan<'Model when 'Model : not struct and 'Model :> IRegressionModel> (plan: IRegressor<'Model>) =
    plan :?> IRegressor<IRegressionModel>

let candidates = [ asPlan (Regressors.Mean()); asPlan (Regressors.Ridge 1.) ]
let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
let result = Validation.SelectBest(scores, candidates, x, y, Splits.KFold 3)
let winner = result.BestIndex // 1, the ridge plan
```

Here `x` and `y` are the three rows from [the first F# fit](#fit-and-predict-in-f). With one test row at a time,
the mean baseline predicts 4, 2.5 and 2.5. Its mean absolute error is (3 + 1.5 + 1.5) / 3 = 2. Ridge predicts
4, 2.5 and 4, so its error is (3 + 1.5 + 0) / 3 = 1.5. The refitted `result.Model` has type `IRegressionModel`.

To [compare plans with row weights](#choose-a-plan-with-row-weights), pass a `ValidationScores` request with weights.

**What you get.** `Model` is the best plan fitted to all rows, and `BestIndex` is its position, counted from 0. `Scores`
has the scores of every plan. `Predictions` holds the held-out predictions of the best plan only, to save memory. `Seed`
repeats the folds, also if you did not set one.

**One failure stops the run.** If a fit fails, `SelectBest` throws `InvalidOperationException`. The message names the
position of the plan and the fold, and `InnerException` holds the error of the plan. A primary test score of `NaN`
[stops the run too](#score-the-same-predictions-several-ways), even if it is a fold score and you compare pooled scores.
R² is `NaN` for a fold with one row, for example.

### Choose a text pipeline

Which words should a model keep, and how much should it shrink their coefficients? Pass the
[six orders above](#fit-a-model-to-documents) to four plans. Try two minimum document counts (1 and 2) and two ridge
penalties (0.5 and 5). Each fit counts words and scales the sparse columns using only its training documents.

Set aside the first and last orders. The last one is the only order that mentions `fig`. In the inner search,
each plan trains on three of the remaining four orders and predicts the fourth in turn. The plan with the
smallest pooled root mean squared error wins. The outer fit learns a fresh vocabulary on those four orders.

```csharp
var candidates = (from minimum in new[] { 1, 2 }
                  from penalty in new[] { 0.5, 5.0 }
                  select TextPipeline.Start(Transforms.CountWords(minimum))
                      .Then(Transforms.ScaleSparse())
                      .Then(Regressors.SparseRidge(penalty))).ToArray();
var scores = new ValidationScores(ValidationScore.RootMeanSquaredError) { KeepModels = true };
var outer = Splits.FromAssignments([0, -1, -1, -1, -1, 0]);
var test = Validation.EvaluateSelection(scores, candidates, orders, prices, outer,
    rows => Splits.KFold(rows.Count, shuffle: false));
var outerWords = test.Outer.FoldModels[0].WordCounter.Words;

var choice = Validation.SelectBest(scores, candidates, orders, prices, Splits.KFold(6, shuffle: false));
var wordsToSave = choice.Model.WordCounter.Words;
double[] predictions = choice.Model.Predict(["red pear", "fig"]);
```

```fsharp
let candidates =
    [ for minimum in [ 1; 2 ] do
          for penalty in [ 0.5; 5. ] ->
              TextPipeline
                  .Start(Transforms.CountWords minimum)
                  .Then(Transforms.ScaleSparse())
                  .Then(Regressors.SparseRidge penalty) ]

let scores = ValidationScores(ValidationScore.RootMeanSquaredError, KeepModels = true)
let outer = Splits.FromAssignments [| 0; -1; -1; -1; -1; 0 |]
let test =
    Validation.EvaluateSelection(scores, candidates, orders, prices, outer, fun rows ->
        Splits.KFold(rows.Count, shuffle = false) :> ValidationSplit)

let outerWords = test.Outer.FoldModels[0].WordCounter.Words
let choice = Validation.SelectBest(scores, candidates, orders, prices, Splits.KFold(6, shuffle = false))
let wordsToSave = choice.Model.WordCounter.Words
let predictions = choice.Model.Predict [ "red pear"; "fig" ]
```

The inner search chooses a minimum of 1 and a penalty of 5. The outer model has five words. Its list
(`outerWords`) excludes `fig`, since the only order with that word was set aside. The root mean squared error
on the two test orders is 1.679.

After the test, `SelectBest` repeats the search on all six orders and fits the winner to all six. Here it chooses
the same settings, but `wordsToSave` now includes `fig`. When you [save](#save-a-model-for-documents)
`choice.Model`, the file contains that list, the fitted scales and the ridge model. A saved fold model contains
only words learned from that fold's training orders.

Use `WeightUse.ScoreOnly` to give some predictions more weight in the comparison. Every training document still
counts toward the minimum, even if its scoring weight is zero. The word counter cannot fit with weights.

### Test the selection procedure

How well will a penalty chosen this way predict scores for a new child? In nested cross-validation, each outer fold
sets aside one child for testing. The two inner folds each train on one of the remaining children and predict the
other. Both penalties use those same folds. Each fit learns its own means and scales. The winner fits again on both
training children and predicts the child set aside. That takes five fits per outer fold, or 15 in all.

The inner split function receives the original row numbers of the training visits in order. Use them to look up the
child for each visit. The split it returns numbers those visits from zero. Here we use the `options` and F# metric
from [Validate a plan](#validate-a-plan).

```csharp
int[] child = [0, 1, 2, 0, 1, 2];
var visits = Tensor.Create(new double[] { 1, 2, 3, 4, 5, 6 }, [6, 1]);
double[] scores = [1, 2, 3, 4, 9, 0];
double[] penalties = [1, 10];
var plans = penalties.Select(p => Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(p))).ToArray();

var result = Validation.EvaluateSelection(plans, visits, scores, Splits.GroupKFold(3, child, shuffle: false),
    rows => Splits.GroupKFold(2, rows.Select(i => child[i]).ToArray(), shuffle: false),
    Metrics.RootMeanSquaredError, BestScore.Smallest, options: options);
var sameRows = Splits.FromAssignments(result.Outer.FoldAssignments);
var baseline = Validation.CrossValidate(Regressors.Mean(), visits, scores, sameRows,
    Metrics.RootMeanSquaredError, options);

var final = Validation.SelectBest(plans, visits, scores, Splits.GroupKFold(2, child, shuffle: false),
    Metrics.RootMeanSquaredError, BestScore.Smallest, options: options);
```

```fsharp
let child = [| 0; 1; 2; 0; 1; 2 |]
let visits = column [| 1.; 2.; 3.; 4.; 5.; 6. |]
let scores = [| 1.; 2.; 3.; 4.; 9.; 0. |]
let plans: IRegressor<_> list =
    [ for p in [ 1.; 10. ] -> Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge p) ]

let result =
    Validation.EvaluateSelection(
        plans, visits, scores, Splits.GroupKFold(3, child, shuffle = false),
        (fun rows ->
            let groups = rows |> Seq.map (fun i -> child[i]) |> Seq.toArray
            Splits.GroupKFold(2, groups, shuffle = false) :> ValidationSplit),
        rootMeanSquaredError, BestScore.Smallest, options = options
    )
let sameRows = Splits.FromAssignments result.Outer.FoldAssignments
let baseline = Validation.CrossValidate(Regressors.Mean(), visits, scores, sameRows, rootMeanSquaredError, options)

let final =
    Validation.SelectBest(
        plans, visits, scores, Splits.GroupKFold(2, child, shuffle = false),
        rootMeanSquaredError, BestScore.Smallest, options = options
    )
```

The three searches choose penalties 10, 10 and 1. `result.Outer.PooledScore` is 4.579. Predicting the training mean
on the same test visits gives a smaller error of 3.476. Three children tell us little about which method will do
better on new children. The pooled error counts each visit equally, so children with more visits count more.

Use `result.Outer.Predictions` for the predictions in source order. For fold `i`, `result.Selections[i]` gives the
original `TestRows`, the winning `BestIndex`, the search `Seed` and the inner `Scores` for each plan. The inner scores
helped choose the winner. Use the outer scores to judge the procedure at that training size. To fit a model for use, run
a separate search on all development rows as above and use `final.Model`. Changing the plans after seeing the outer
scores calls for new test data.

`EvaluateSelection` accepts the same lists as `SelectBest` and uses the same comparison and tie rules. Set
`FitOptions.Seed` to `result.Outer.Seed` to repeat a run. Workers can run outer folds at the same time, so the plans,
split function and metric must allow concurrent calls. An inner fit failure names the outer fold, plan and inner fold.
A failed or canceled run returns no partial result.

### Test whether a search beats chance

A search over many plans can find one that scores well even if the features say nothing about the outcomes.
`TestPermutedOutcomes` measures how often that happens. It moves the outcomes to other rows at random and repeats the
whole search, many times. If the shuffled outcomes often score as well, the original score is weak evidence of a pattern.

In this example, eight children have two visits each and one diagnosis. The search chooses the penalty of a logistic
regression. The `child` array says which visits belong together.

```csharp
int[] child = [0, 1, 2, 3, 4, 5, 6, 7, 0, 1, 2, 3, 4, 5, 6, 7];
double[] diagnosis = [1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0];
var visits = Tensor.Create(new double[] { 7, 2, 5, 4, 8, 1, 6, 3, 6, 3, 4, 5, 9, 2, 7, 1 }, [16, 1]);
double[] penalties = [0.1, 1, 10];
var plans = penalties.Select(penalty => Classifiers.Logistic(penalty)).ToArray();
var score = ValidationScore.BrierScore;

var test = Validation.TestPermutedOutcomes(score, diagnosis, OutcomeExchange.BetweenGroups(child),
    (outcomes, run, token) =>
    {
        // Use outcomes here, and never diagnosis. The split balances the classes, so build it here too.
        var split = Splits.StratifiedGroupKFold(4, child, outcomes);
        var choice = Validation.SelectBest(new ValidationScores(score), plans, visits, outcomes, split, run, token);
        return choice.Scores[choice.BestIndex].PooledScore;
    },
    permutations: 999, options: new FitOptions { Seed = 42, MaxDegreeOfParallelism = 4 });

double observed = test.ObservedScore; // 0.121
int asFavorable = test.AsFavorable; // 46
double p = test.PValue; // (46 + 1) / (999 + 1) = 0.047
```

```fsharp
open System.Threading

let child = [| 0; 1; 2; 3; 4; 5; 6; 7; 0; 1; 2; 3; 4; 5; 6; 7 |]
let diagnosis = [| 1.; 0.; 1.; 0.; 1.; 0.; 1.; 0.; 1.; 0.; 1.; 0.; 1.; 0.; 1.; 0. |]
let visits = column [| 7.; 2.; 5.; 4.; 8.; 1.; 6.; 3.; 6.; 3.; 4.; 5.; 9.; 2.; 7.; 1. |]
let plans: IBinaryClassifier<_> list = [ for penalty in [ 0.1; 1.; 10. ] -> Classifiers.Logistic penalty ]
let score = ValidationScore.BrierScore

let search (outcomes: double[]) (run: FitOptions) (token: CancellationToken) =
    // Use outcomes here, and never diagnosis. The split balances the classes, so build it here too.
    let split = Splits.StratifiedGroupKFold(4, child, outcomes)
    let choice = Validation.SelectBest(ValidationScores score, plans, visits, outcomes, split, run, token)
    choice.Scores[choice.BestIndex].PooledScore

let test =
    Validation.TestPermutedOutcomes(
        score, diagnosis, OutcomeExchange.BetweenGroups child, search,
        permutations = 999, options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 4)
    )
```

**Say which outcomes can exchange places.** The test needs every allowed order of the outcomes to be equally likely if
the features do not matter. Only the design of the study can justify that.

| Rule | Use it when |
| --- | --- |
| `OutcomeExchange.BetweenRows` | The rows are independent, such as one row per person. |
| `OutcomeExchange.BetweenGroups(child)` | The groups are independent, and all rows of a group share one outcome. |
| Either rule with `.Within(clinic)` | Outcomes are comparable only inside a block, such as a clinic or an age band. |

If the number of visits can depend on the diagnosis, use `Within` with the number of visits as the block. The test
refuses a group with two different outcomes, a group in two blocks, and data in which no outcome can move. No rule here
suits a time series, or visits that each have an outcome of their own. If you say `BetweenRows`, the test cannot tell
that some rows depend on each other.

**Repeat every step that uses the outcomes.** Do it inside the function that you pass, including the choice of a plan or
a [threshold][threshold]. The test cannot see a split or a set of features that you built outside from the
original outcomes, and its p-value would then be wrong. To test one fixed plan, call `CrossValidate` in the function.
Pass on the `run` options. They hold the same seed each time, so a [search space][search-space] gives the same settings
to every permutation.

**Stop a test early.** Pass a cancellation token to `TestPermutedOutcomes`. It checks the token before copying the
outcomes, at least every 256 visits or swaps while checking rows, building blocks and rearranging outcomes, immediately
before each search and before returning. Small blocks share the same swap count. A search already running gets the
same token. Check it during long calculations and pass it to calls such as `SelectBest`. The test waits for all workers
to finish, then throws `OperationCanceledException` with your token. It neither returns a partial result nor records
cancellation as a failed search.

**Interpret the p-value.** Under the assumed exchange of outcomes, how often would the whole search score at least
as well as it did on the observed data? Here 46 of the 999 draws did so. The estimate with the observed result included
is 47 / 1,000 = 0.047. This measures how unusual the result is under that assumption. With many
rows, a model that predicts badly can have a tiny p-value. With few rows, a useful one can have a large p-value. To
estimate the error on new children, [test the selection procedure](#test-the-selection-procedure).

**Read the result.** `IsExact` says whether `permutations` was enough to try every order once. The p-value is then the
share of orders that score at least as well, and the original order is one of them. Otherwise the test draws orders at
random and adds one to both counts, so 999 draws cannot give less than 0.001. Ties count as at least as good.
`PermutedScores` has all the scores. If a permutation fails, `Failures` gives its number and the error, and
`SourceRows` gives its order of the outcomes. It stays in the count, so `PValue` is `NaN`. `LowerBound` and `UpperBound`
show how much the failures could matter.

### Score the same predictions several ways

Choose the primary measure before you compare plans. Here 0 means the event happened and 7 means it did not.
We choose the logistic penalty with the smallest pooled log loss. We also want to know how close the probabilities
come to the outcomes and how well they rank the positive rows above the negative ones. The classifier gives one
probability per visit. All four measures use it. The examples use the [fit options above](#validate-a-plan).

```csharp
var input = Tensor.Create(new double[] { 1, 4, 2, 1, 3, 5, 2, 3, 6, 1, 3, 7 }, [12, 1]);
double[] labels = [7, 0, 7, 7, 0, 0, 7, 7, 0, 7, 0, 0];
var rule = new LabelRule(positiveLabel: 0, negativeLabel: 7);
var plans = new[] { Classifiers.Logistic(1, rule), Classifiers.Logistic(10, rule) };
var folds = Splits.KFold(4, shuffle: false);
var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.BrierScore,
    ValidationScore.AreaUnderRocCurve, ValidationScore.AveragePrecision);

var choice = Validation.SelectBest(scores, plans, input, labels, folds, options);
var winner = choice.Scores[choice.BestIndex].Metrics;
double loss = winner[0].PooledScore.Value;
double area = winner[2].MeanFoldScore;
```

```fsharp
let input = column [| 1.; 4.; 2.; 1.; 3.; 5.; 2.; 3.; 6.; 1.; 3.; 7. |]
let labels = [| 7.; 0.; 7.; 7.; 0.; 0.; 7.; 7.; 0.; 7.; 0.; 0. |]
let rule = LabelRule(positiveLabel = 0., negativeLabel = 7.)
let plans: IBinaryClassifier<_> list = [ Classifiers.Logistic(1., rule); Classifiers.Logistic(10., rule) ]
let folds = Splits.KFold(4, shuffle = false)
let scores =
    ValidationScores(
        ValidationScore.LogLoss,
        ValidationScore.BrierScore,
        ValidationScore.AreaUnderRocCurve,
        ValidationScore.AveragePrecision
    )

let choice = Validation.SelectBest(scores, plans, input, labels, folds, options)
let winner = choice.Scores[choice.BestIndex].Metrics
let loss = winner[0].PooledScore.Value
let area = winner[2].MeanFoldScore
```

The penalty of 1 wins. Its pooled log loss is 0.358. Its mean area under the ROC curve is 1 because the model ranks
every positive row above every negative row within each fold. That tells us the order was right. It tells us little
about how close the probabilities were to 0 and 1. The two candidates took eight fits and the winner took one more.
Only the first measure chooses the winner. A tie still goes to the first plan.

Pass the same `scores` first to `Validation.CrossValidate` to score a fixed plan or to `Validation.EvaluateSelection`
to [test the search](#test-the-selection-procedure). Read `report.Metrics` for a fixed plan, `result.Outer.Metrics`
for the outer test scores and `result.Selections[i].Scores[j].Metrics` for candidate `j` in search `i`. Each list
follows the order you supplied. The original `PooledScore`, `MeanFoldScore` and `FoldScores` give the primary results.

**Check which label is the event.** `choice.PositiveLabel` is 0 here and `choice.NegativeLabel` is 7. The reports from
`CrossValidate`, `CrossValidateRepeated` and the learning and validation curves have the same two properties, and printed
reports of binary classifiers state both labels. They do not need `KeepModels`. For a nested search, read them from
`result.Outer`. They are null for a regression. They say nothing about the threshold, because the plans can have
different ones. After a [search for a threshold](#choose-a-text-classifier-and-its-threshold), each outer fold has its
own rule in `Selections[i].LabelRule`, and `Decisions` holds the labels that those rules gave.

**Read the scores.** For a measure `m`, `m.FoldScores[i]` gives the value and sample count on test fold `i`.
`m.PooledScore` scores all test predictions together. `m.MeanFoldScore` gives every fold equal weight. `m.ComparedValue`
uses the summary specified by `m.Score.Compared`. The two ranking measures use the mean by default. They share one
[ranking](#score-yes-or-no-predictions) per set of rows.

**Check undefined scores.** A fold with just one class has no positive and negative pair to compare. Its ROC area is
`NaN`, and `m.FoldScores[i].UndefinedReason` explains why. The mean stays undefined, even when the pooled area exists.
`SelectBest` stops if a primary test score is undefined. An undefined secondary or training score leaves the choice
alone. A fit or metric that throws stops the whole run. If a metric throws on the training or test rows of an outer
fold, the error names that fold and the chosen plan.

**Choose what to keep.** Set these properties on `ValidationScores` when you construct it. All default to false.

| Option | Effect |
| --- | --- |
| `IncludeTrainingScores` | Predict the training rows with each fitted model. Read `m.TrainingScores[i]` to compare the training and test scores for fold `i`. |
| `IncludeTimings` | Read `Timings[i].Fit` and `Timings[i].Prediction` for each plan. For an outer fold these time the refit and the test predictions. |
| `KeepModels` | Keep the models that made the returned predictions in `FoldModels`. Selection keeps the winner's fold models. Nested validation keeps only the outer models. |

For a custom measure, give `ValidationScore` a unique name, a `RegressionMetric`, a direction and a comparison rule.
Use `ScoreInput.Probabilities` if the metric needs probabilities. A classifier supplies 1 for the positive label and
0 for the other, so [do not encode the labels again](#validate-a-classifier). Use `ValidationScore.FromRanking` to
compute a custom measure from the shared `ScoreRanking`.

### Follow validation progress

Give a `ValidationScores` request a fresh `ValidationProgress` for each call. The same option works for dense,
sparse and text plans. `WithWeights` keeps the monitor. Without a monitor, validation collects no progress counts.

For example, test the two classifiers above with four outer folds and three inner folds. An application can run
the synchronous call on a worker and read progress from a display timer. Here `token` is the caller's cancellation
token. Keep the input rows and plans unchanged until the task ends.

```csharp
var progress = new ValidationProgress();
var request = new ValidationScores(ValidationScore.LogLoss) { Progress = progress };
var work = Task.Run(() => Validation.EvaluateSelection(request, plans, input, labels, folds,
    _ => Splits.KFold(3, shuffle: false), options, token), token);
var snapshot = progress.Read(); // The timer can repeat this call.
var result = await work;
```

```fsharp
open System.Threading.Tasks

let progress = ValidationProgress()
let request = ValidationScores(ValidationScore.LogLoss, Progress = progress)
let evaluate () =
    Validation.EvaluateSelection(request, plans, input, labels, folds,
        (fun _ -> Splits.KFold(3, shuffle = false) :> ValidationSplit), options, token)
let work = Task.Run(evaluate, token)
let snapshot = progress.Read() // The timer can repeat this call.
// In a task expression, use let! result = work.
```

Each read copies the latest counts. Before the first split is ready, the counts are zero and `Searches` is empty.
A fold counts once its predictions and all requested fold scores are ready. A reader can skip any number of updates.

| Call | What `CompletedFolds` and `FoldCount` count | What `Searches` contains |
| --- | --- | --- |
| `CrossValidate` | Folds of the fixed plan | No entries |
| `SelectBest` | Folds across all candidates, so two plans on four folds give eight | One search, including the final refit on all rows |
| `EvaluateSelection` | Outer folds only, four in this example | One search per outer fold, in fold order |
| `CrossValidateRepeated` | Splits of all repetitions | No entries |
| `SelectBestRepeated` | Splits of all repetitions, across all candidates | One search, including the final refit on all rows |
| `EvaluateSelectionRepeated` | Outer splits of all repetitions | One search per outer split, by repetition and then by split |

In this example, each outer fold tests two candidates on three inner folds and refits its winner once. Several
outer folds can run at once. Read `snapshot.Searches[i]` for outer fold `i`. Its `CandidateIndex` is null while it
waits, then gives the zero-based index of the last candidate started. Its `CompletedFolds` starts over for each
candidate. `FoldCount` can differ between searches if the inner split depends on the training rows.

`RefitStarted` and `RefitCompleted` track the winner's fit separately. An outer fold still has to predict and score
after the fit. Even when all folds have finished, pooled scoring can fail. Only the returned result gives the
scores and choices. A failure or cancellation leaves the latest counts available.

To stop the run, cancel the source of `token` and await the task. Validation passes the token into fits. A custom
prediction or score can delay cancellation until it returns. Code that does expensive work can check the same token
itself. Validation waits for active workers and returns no partial result. If a fold also fails, its error takes
precedence over cancellation.

## Score yes-or-no predictions

`Metrics` also scores predictions of an outcome that either happens or does not. The predictions can come from a
[classifier](#predict-one-of-two-labels) or from any other program. Give each row the label 1 if the outcome happened and
0 if it did not. A row with the label 1 is called positive. Give each row a score too, which is higher where the outcome
is more likely. If the labels are coded in another way, use the methods whose names end in `FromLabels`, such as
[`Metrics.BrierScoreFromLabels`](#predict-one-of-two-labels). They take the original labels and the rule, as the methods
for [decisions](#count-decisions-and-their-costs) do.

```csharp
double[] labels = [0, 0, 1, 1];
double[] probabilities = [0.1, 0.4, 0.35, 0.8];

var ranking = Metrics.Rank(labels, probabilities);
double area = ranking.AreaUnderRocCurve; // 0.75
double averagePrecision = ranking.AveragePrecision; // 0.833
RankedRows firstTwo = ranking.Top(2); // Precision 0.5, Recall 0.5

double loss = Metrics.LogLoss(labels, probabilities); // 0.472
double brier = Metrics.BrierScore(labels, probabilities); // 0.158
```

```fsharp
let labels = [| 0.; 0.; 1.; 1. |]
let probabilities = [| 0.1; 0.4; 0.35; 0.8 |]

let ranking = Metrics.Rank(labels, probabilities)
let area = ranking.AreaUnderRocCurve // 0.75
let averagePrecision = ranking.AveragePrecision // 0.833
let firstTwo = ranking.Top(2) // Precision 0.5, Recall 0.5

let loss = Metrics.LogLoss(labels, probabilities) // 0.472
let brier = Metrics.BrierScore(labels, probabilities) // 0.158
```

`Rank` sorts the rows once, and everything that it returns uses that order. **Precision** is the share of the selected
rows that are positive. **Recall** is the share of all positive rows that are selected.

| Question | Use |
| --- | --- |
| How often does a positive row score higher than a negative one? | `AreaUnderRocCurve` |
| How well do the positive rows come first, when they are rare? | `AveragePrecision` |
| What would a person find in the first 100 rows, or the first 1%? | `Top(100)`, `TopShare(0.01)` |
| What are the rates at every threshold? | `GetRocCurve()`, `GetPrecisionRecallCurve()` |
| Do outcomes with a probability of 30% happen 30% of the time? | `Divide(10)` |
| How far are the probabilities from the outcomes? | `Metrics.LogLoss`, `Metrics.BrierScore` |

The first four need only an order, so any finite scores will do. The last two need probabilities.

**Check the arithmetic.** In descending score order the labels are 1, 0, 1, 0. Of four positive-negative pairs,
the positive row scores higher in three, so the area under the receiver operating characteristic (ROC) curve is 3/4.
A tied pair would count as half. The positive rows are in positions 1 and 3. Precision at those cutoffs is 1/1 and
2/3, so average precision is (1 + 2/3) / 2 = 5/6. With tied scores, include every row at the cutoff together.

**Rare outcomes.** The area under the ROC curve can look good when the first rows are mostly wrong. Suppose 10 of 10,000
rows are positive. If those 10 occupy positions 101 through 110 with no ties, the area is about 0.99, but average
precision is only about 0.05. As a baseline, assign the same score to every row. The area is then 0.5 and average
precision is the positive fraction, 10 / 10,000 = 0.001.

**Equal scores.** Rows with the same score share one threshold, so their order in the input changes nothing. The end of
the first `K` rows can fall among rows with the same score. Each place that they fill then counts as the positive share
of those rows, which is the average over every order. `TiedRows` says how many rows have that score. For labels 1, 0, 1,
0 and scores 0.8, 0.5, 0.5, 0.2, `Top(2)` holds 1.5 positive rows, and `TiedRows` is 2.

**Compare predicted and observed rates.** `Divide` puts the ranked rows into groups of equal size, with the highest
scores first. If the probabilities are right, `MeanScore` and `Precision` are close in every group that has enough rows.
These four rows are far too few, and only show the call.

```csharp
foreach (var group in ranking.Divide(2))
{
    Console.WriteLine($"Predicted {group.MeanScore:F3}, observed {group.Precision:F3}");
}

// Predicted 0.600, observed 0.500
// Predicted 0.225, observed 0.500
```

```fsharp
for group in ranking.Divide 2 do
    printfn $"Predicted {group.MeanScore:F3}, observed {group.Precision:F3}"
```

**Undefined and infinite results.** The area is `NaN` if all the labels are the same. The average precision and every
recall are `NaN` if no row is positive. scikit-learn 1.10 gives an average precision of 0 there. The log loss is
infinite if a model gave the probability 0 to an outcome that happened, or 1 to one that did not. scikit-learn moves
such a probability slightly, so that the loss of that row is about 36.

**In validation.** `AreaUnderRocCurve`, `AveragePrecision`, `LogLoss` and `BrierScore` can be the metric of
`CrossValidate`, with labels as the targets. Use `Splits.StratifiedKFold`, so that every fold has rows of both kinds.
The last two refuse a prediction below 0 or above 1, which a regression model can make.

**Use `MeanFoldScore` for the area, not `PooledScore`.** The area compares rows with each other, and `PooledScore` compares
rows that different models scored. A fold with more positive rows leaves fewer to train on, so its model tends to give
lower predictions. The pooled area can then be too low. In a test with 60 rows, 12 of them positive, and 5 stratified
folds, a model that gave every row in a fold the same prediction had a pooled area of 0.44. The area in each fold was 0.5.
`LogLoss` and `BrierScore` score each row alone, so this does not affect them.

`PooledScore` has the same problem with the average precision, but its `MeanFoldScore` is high by chance if a fold has
few positive rows. In the same test, a model with one meaningless feature had a mean of 0.35, although only 0.2 of the
rows were positive. Use it to compare models on the same folds, and use folds with many positive rows.

### Count decisions and their costs

Suppose a missed event costs four units and a false alarm costs one. A positive decision raises an alarm.
The table shows how the threshold and the treatment of a tie affect the four rows above.

| Rule for raising an alarm | Predicted labels | False alarms | Misses | F1 | Total cost |
| --- | --- | --- | --- | --- | --- |
| At least 0.5 | 0, 0, 0, 1 | 0 | 1 | 2/3 | 4 |
| At least 0.35 | 0, 1, 1, 1 | 1 | 0 | 4/5 | 1 |
| Above 0.35 | 0, 1, 0, 1 | 1 | 1 | 1/2 | 5 |

Only the third decision changes when a tie at 0.35 counts as negative. The second probability, 0.4, still raises
a false alarm. To exclude the tie, set `tieIsPositive` to `false`.

```csharp
double[] labels = [0, 0, 1, 1];
double[] probabilities = [0.1, 0.4, 0.35, 0.8];
var rule = new LabelRule(threshold: 0.35);
var table = Metrics.DecisionsFromProbabilities(labels, probabilities, rule);
var direct = Metrics.DecisionsFromLabels(labels, [0, 1, 1, 1], rule);
double cost = table.TotalCost(falsePositiveCost: 1, falseNegativeCost: 4); // 1
double f1 = direct.F1; // 0.8
```

```fsharp
let labels = [| 0.; 0.; 1.; 1. |]
let probabilities = [| 0.1; 0.4; 0.35; 0.8 |]
let rule = LabelRule(threshold = 0.35)
let table = Metrics.DecisionsFromProbabilities(labels, probabilities, rule)
let predicted = [| 0.; 1.; 1.; 1. |]
let direct = Metrics.DecisionsFromLabels(labels, predicted, rule)
let cost = table.TotalCost(falsePositiveCost = 1., falseNegativeCost = 4.) // 1
let f1 = direct.F1 // 0.8
```

Both methods return a `ConfusionMatrix`. Supply the original labels, even if the event has label 0.
`DecisionsFromLabels` compares labels directly. `DecisionsFromProbabilities` applies the rule to probabilities of
the event. With a fitted classifier, use `model.LabelRule` for the same decisions as `model.PredictLabels`.

**Read the table.** TP and TN mean true positives and true negatives. FP counts false positives (false alarms),
and FN counts false negatives (misses). N is the sum of all four. Read the counts as `TruePositives`,
`TrueNegatives`, `FalsePositives` and `FalseNegatives`.

| Measure | Calculation |
| --- | --- |
| `Accuracy` | (TP + TN) / N |
| `Sensitivity` or `Recall` | TP / (TP + FN), the share of events detected |
| `Specificity` | TN / (TN + FP), the share of actual negatives correctly identified |
| `Precision` | TP / (TP + FP), the share of alarms that were correct |
| `BalancedAccuracy` | (Sensitivity + Specificity) / 2 |
| `F1` | 2 TP / (2 TP + FP + FN) |
| `TotalCost` | FP times the cost of a false alarm plus FN times the cost of a miss |
| `MeanCost` | Total cost / N, including correct decisions in N |

A zero denominator gives `NaN`. For example, without any alarms, precision is undefined. F1 is zero if any
events occurred and undefined otherwise. Balanced accuracy needs both actual labels.

**Weights and costs.** Both costs must be finite and at least zero. Pass row weights as a fourth argument to
either method. Each weight must be finite and at least zero, and at least one must be positive. The counts still
include every row. The calculations use the weight in each cell, such as `FalsePositiveWeight`, and N becomes
`TotalWeight`. A row with weight zero contributes nothing to rates or costs.

To learn the cutoff from data, use `Validation.SelectThreshold`. It compares rules on pooled held-out probabilities.
For example, a fold with no predicted positives has undefined precision, but precision across all folds can still be
defined. Call `PredictProbabilities` and `PredictLabels` on the returned selection. The labels use the chosen rule. Its
`ProbabilityModel` gives the same probabilities but still uses the original rule. To estimate performance on separate
rows, see [Choose and test a decision threshold][threshold].

**Score decisions beside probabilities.** Here a classifier predicts the share of events in each training fold.
Each fold has one event in two rows, so every prediction is 0.5. The rule at 0.35 raises four alarms. Two are false,
so the mean cost is 2 / 4.

```csharp
var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.F1(rule),
    ValidationScore.MeanCost(rule, 1, 4));
var sameRow = Tensor.Create(new double[4], [4, 1]);
var split = Splits.FromAssignments([0, 1, 0, 1]);
var report = Validation.CrossValidate(scores, Classifiers.PositiveShare(), sameRow, labels, split);
double meanCost = report.Metrics[2].PooledScore.Value; // 0.5
```

```fsharp
let scores =
    ValidationScores(ValidationScore.LogLoss, ValidationScore.F1 rule, ValidationScore.MeanCost(rule, 1., 4.))

let sameRow = column [| 0.; 0.; 0.; 0. |]
let split = Splits.FromAssignments [| 0; 1; 0; 1 |]
let report = Validation.CrossValidate(scores, Classifiers.PositiveShare(), sameRow, labels, split)
let meanCost = report.Metrics[2].PooledScore.Value // 0.5
```

Changing the decision threshold leaves the probabilities and log loss unchanged. The score's labels must match
the classifier's labels. Pass different names to compare two rules in one report, for example
`ValidationScore.F1(rule, "early")` and `ValidationScore.F1(otherRule, "late")`. A decision score used to choose a
plan compares pooled predictions. Lower costs and higher rates win.

### Choose a text classifier and its threshold

A shop wants to find the messages that need an answer today. A missed message costs four units and a false alarm costs
one. Six customers wrote two messages each. How much should a penalty shrink the slopes, and at what probability should
we raise an alarm?

Each outer fold sets aside two customers. A search on the other four tries both penalties on the same two inner folds
and pools the held-out probabilities of each plan. The plan and cutoff with the lowest total cost win. The winner then
learns its words again from all eight training messages and classifies the four messages set aside.

```csharp
int[] customer = [0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5];
string[] messages =
[
    "parcel arrived broken", "thanks for the parcel", "where is my refund", "is the parcel late", "thanks",
    "the refund arrived", "my parcel is late", "still broken", "thanks for the refund", "parcel arrived",
    "still no refund", "the parcel is still late",
];
double[] urgent = [1, 0, 1, 0, 0, 0, 0, 1, 0, 0, 1, 1];
double[] penalties = [0.3, 0.03];
var plans = Array.ConvertAll(penalties, penalty =>
    TextPipeline.Start(Transforms.CountWords(minDocuments: 2)).Then(Classifiers.Logistic(penalty)));
var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(), falsePositiveCost: 1, falseNegativeCost: 4));

var folds = Splits.GroupKFold(3, customer, shuffle: false);
var test = Validation.EvaluateThreshold(plans, messages, urgent, folds,
    rows => Splits.GroupKFold(2, rows.Select(row => customer[row]).ToArray(), shuffle: false), search);
var errors = Metrics.DecisionsFromLabels(urgent, test.Decisions.ToArray(), new LabelRule());
Console.WriteLine($"{errors.FalsePositives} false alarms, {errors.FalseNegatives} miss, cost {test.Outer.PooledScore}");
// 6 false alarms, 1 miss, cost 10

var final = Validation.SelectThreshold(plans, messages, urgent, folds, search);
string[] newMessages = ["my parcel is late", "thanks"];
double[] alarmChances = final.PredictProbabilities(newMessages); // about 0.341 and 0.162
double[] alarms = final.PredictLabels(newMessages); // 1 and 0
```

```fsharp
let customer = [| 0; 1; 2; 3; 4; 5; 0; 1; 2; 3; 4; 5 |]
let messages =
    [ "parcel arrived broken"; "thanks for the parcel"; "where is my refund"; "is the parcel late"; "thanks"
      "the refund arrived"; "my parcel is late"; "still broken"; "thanks for the refund"; "parcel arrived"
      "still no refund"; "the parcel is still late" ]
let urgent = [| 1.; 0.; 1.; 0.; 0.; 0.; 0.; 1.; 0.; 0.; 1.; 1. |]
let plans =
    [ for penalty in [ 0.3; 0.03 ] ->
          TextPipeline.Start(Transforms.CountWords(minDocuments = 2)).Then(Classifiers.Logistic penalty) ]
let search = ThresholdSearch(ValidationScore.TotalCost(LabelRule(), falsePositiveCost = 1., falseNegativeCost = 4.))

let folds = Splits.GroupKFold(3, customer, shuffle = false)
let inner (rows: int seq) =
    let groups = rows |> Seq.map (fun row -> customer[row]) |> Seq.toArray
    Splits.GroupKFold(2, groups, shuffle = false) :> ValidationSplit
let test = Validation.EvaluateThreshold(plans, messages, urgent, folds, inner, search)
let decisions = Seq.toArray test.Decisions
let errors = Metrics.DecisionsFromLabels(urgent, decisions, LabelRule())
printfn $"{errors.FalsePositives} false alarms, {errors.FalseNegatives} miss, cost {test.Outer.PooledScore}"
// 6 false alarms, 1 miss, cost 10

let final = Validation.SelectThreshold(plans, messages, urgent, folds, search)
let newMessages = [ "my parcel is late"; "thanks" ]
let alarmChances = final.PredictProbabilities newMessages // about 0.341 and 0.162
let alarms = final.PredictLabels newMessages // 1 and 0
```

At a threshold of 0.5, the same outer probabilities would give three false alarms and four misses, for a cost of 19. But
an alarm for every message would cost only 7, so this classifier is not worth using yet. Twelve messages are too few to
train it or to judge it.

For outer fold `i`, `test.Selections[i]` gives the winning `BestIndex`, its `LabelRule` and the cost of each cutoff that
each plan tried. Here the three cutoffs are 0.403, 0.094 and 0.267. Trying another cutoff needs no new fit.

`SelectThreshold` repeats the search on all twelve messages and refits the winner to all of them. Both penalties cost 6
there, so the first plan wins. Read its words from `final.ProbabilityModel.WordCounter`. Call `PredictProbabilities`,
`PredictLabels` and `Save` on `final` itself, because the probability model keeps the threshold of its plan. The file
then holds the chosen threshold, here about 0.204. It leaves out the search, its scores and the held-out probabilities.

```csharp
using (var file = File.Create("alarms.pipeline"))
{
    final.Save(file);
}

using var savedAlarms = File.OpenRead("alarms.pipeline");
var loadedAlarms = TextPipeline.LoadClassifier<LogisticClassificationModel>(savedAlarms);
double[] laterChances = loadedAlarms.PredictProbabilities(newMessages); // the same probabilities
double[] laterAlarms = loadedAlarms.PredictLabels(newMessages); // 1 and 0
```

```fsharp
open System.IO

let saveAlarms (selection: ThresholdSelection<FittedTextClassificationPipeline<LogisticClassificationModel>>) path =
    use file = File.Create path
    selection.Save file

let loadAlarms path =
    use file = File.OpenRead path
    TextPipeline.LoadClassifier<LogisticClassificationModel> file

saveAlarms final "alarms.pipeline"
let loadedAlarms = loadAlarms "alarms.pipeline"
let laterChances = loadedAlarms.PredictProbabilities newMessages // the same probabilities
let laterAlarms = loadedAlarms.PredictLabels newMessages // 1 and 0
```

`final.ProbabilityModel.Save` also works, but [that file](#save-a-classifier-for-documents) holds the plan's threshold of
0.5. The first message has a probability of about 0.341, so a model from that file would raise no alarm for it.

To count some messages more than others in the cost, pass `search.WithWeights(weights, WeightUse.ScoreOnly)`. The word
counter rejects fitting weights.

## Weight the rows

Weights set how much each row contributes. In a weighted mean, a weight of 3 counts like three copies of a value.
Weights can be fractional or zero. K-fold validation still assigns each row to one test fold. Decision tables count
even zero-weight rows, and rankings omit them.

The examples reuse `plan`, `x` and `y` from the first regression example and `labels` and `probabilities` from
[scoring yes-or-no predictions](#score-yes-or-no-predictions).

```csharp
double[] weights = [1, 2, 1];

var weightedModel = plan.FitWeighted(x, y, weights);
double weightedPrediction = weightedModel.Predict(query)[0]; // 4.964

var weightedReport = Validation.CrossValidateWeighted(plan, x, y, weights, Splits.KFold(3),
    Metrics.MeanAbsoluteError);
double weightedError = weightedReport.PooledScore; // 1.75

double[] labelWeights = [1, 2, 1, 1];
double weightedArea = Metrics.AreaUnderRocCurve(labels, probabilities, labelWeights); // 0.667

var ages = Tensor.Create(new double[] { 5, 6, 7, 8 }, [4, 1]);
var classifier = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(1));
var fitted = classifier.FitWeighted(ages, labels, labelWeights);
var split = Splits.StratifiedKFold(2, labels);
var report = Validation.CrossValidateWeighted(classifier, ages, labels, labelWeights, split, Metrics.BrierScore);
```

```fsharp
let weights = [| 1.; 2.; 1. |]

let weightedModel = plan.FitWeighted(x, y, weights)
let weightedPrediction = weightedModel.Predict(column [| 2. |])[0] // 4.964

let weightedMeanAbsoluteError =
    WeightedRegressionMetric(fun targets predictions weights ->
        Metrics.MeanAbsoluteError(targets, predictions, weights))
let weightedReport =
    Validation.CrossValidateWeighted(plan, x, y, weights, Splits.KFold(3), weightedMeanAbsoluteError)
let weightedError = weightedReport.PooledScore // 1.75

let labelWeights = [| 1.; 2.; 1.; 1. |]
let weightedArea = Metrics.AreaUnderRocCurve(labels, probabilities, labelWeights) // 0.667

let ages = column [| 5.; 6.; 7.; 8. |]
let classifier = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(1.))
let fitted = classifier.FitWeighted(ages, labels, labelWeights)
let split = Splits.StratifiedKFold(2, labels)
let weightedBrier = WeightedRegressionMetric(fun y p w -> Metrics.BrierScore(y, p, w))
let report = Validation.CrossValidateWeighted(classifier, ages, labels, labelWeights, split, weightedBrier)
```

Each weight must be finite and 0 or more, and at least one must be above 0. A bad weight raises `ArgumentException`,
which names the row. The features and the target of a row with weight 0 must still be valid.

**The penalty.** Ridge and logistic regression add their penalties to a weighted sum over the rows. Doubling every
weight has the same effect as halving the penalty. To use only the ratios, divide the weights by their mean first.
The mean, least squares and positive share models use only the ratios.

**Standardization.** A weighted fit uses the sum of the weights as the divisor for the mean and variance.
The transform keeps the rounding error of the mean, so it can center two nearly equal values even when a distant
outlier has very little weight.

**Which plans accept weights.** Every plan in the table can use scoring weights. For a weighted fit, every step
must support weights. The search checks all candidates before the first fit. If a step cannot use weights, the
search throws `NotSupportedException` and names the step.

| Plan or step | Dense fitting | Sparse fitting |
| --- | --- | --- |
| Mean and ordinary least squares | Yes | No sparse plan |
| Ridge and logistic regression | Yes | No |
| Positive share | Yes | Yes |
| Class shares | Yes | No sparse plan |
| Logistic regression for several classes | No | No |
| Standardization and sparse scaling | Yes, weighted means and scales | No |
| Boosted trees for regression and classification, including early stopping, in `Axiotypic.MachineLearning.Trees` (no package yet) | Yes | No sparse plan |
| Single regression tree in `Axiotypic.MachineLearning.Trees`, exact Gaussian process in `Axiotypic.MachineLearning.GaussianProcesses` | No | No sparse plan |

A pipeline with `Standardize` accepts fitting weights if its final plan does. A pipeline with `ScaleSparse` cannot
fit with weights, even with a positive share classifier. To support weights in a dense plan, implement
`IWeightedRegressor<TModel>` or `IWeightedBinaryClassifier<TModel>`, or override `AcceptsWeights` and `FitWeightedCore`
in a derived plan. For sparse features use `IWeightedSparseRegressor<TModel>` or `IWeightedSparseBinaryClassifier<TModel>`.

**In validation.** `CrossValidateWeighted` takes a dense plan and one metric. For several measures, sparse data or
a search, use `ValidationScores.WithWeights` as shown [below](#choose-a-plan-with-row-weights).
To fit the positive share classifier directly on sparse features, call `FitWeighted` through
`IWeightedSparseBinaryClassifier<PositiveShareClassificationModel>`.

Weights do not change the split. If all training weights in a weighted fit are zero, the run
fails and names the fold. For a classifier, both labels need positive weight in every weighted fit. Validation
checks all training folds before fitting. In a weighted logistic fit, `ErrorBound` applies to the weighted root
mean square difference from the exact probabilities.

**In a ranking.** Every metric takes the weights as its last argument, and so does `Rank`. `Top(100)` still selects 100
rows, and its precision and recall use their weights. `TopWeight(100)` selects the first rows with a total weight of
100. `TopShare` takes a share of the total weight, and `Divide` makes groups of equal weight. Those three can take a
part of one row, and `TiedRows` is then at least 1. `Weight` gives the total weight of the selected rows.

Omit weights to round a share to whole rows. Supplying weights of 1 lets a cut divide a row, just as weights of 2 do.
For the three rows below the top half contains two rows without weights. With weights it contains the first row and
half the second. Only the first row is positive.

```csharp
double[] actual = [1, 0, 0];
double[] rawScores = [3, 2, 1];
var weighted = Metrics.Rank(actual, rawScores, [1, 1, 1]);
double byCount = Metrics.Rank(actual, rawScores).TopShare(0.5).Precision; // 1/2
double byWeight = weighted.TopShare(0.5).Precision; // 2/3
var halves = weighted.Divide(2); // Each group has weight 1.5.
```

```fsharp
let actual = [| 1.; 0.; 0. |]
let rawScores = [| 3.; 2.; 1. |]
let units = [| 1.; 1.; 1. |]
let weighted = Metrics.Rank(actual, rawScores, units)
let byCount = Metrics.Rank(actual, rawScores).TopShare(0.5).Precision // 1/2
let byWeight = weighted.TopShare(0.5).Precision // 2/3
let halves = weighted.Divide(2) // Each group has weight 1.5.
```

### Choose a plan with row weights

Here we compare two ridge penalties. Rows 0 and 1 train each model. Rows 2 and 3 test it. Suppose the last row
represents seven people and the other test row represents one. Give the last row weight 7 when scoring, so an error
on that row counts seven times as much. We want to keep the fits the same for this comparison.

```csharp
var x = Tensor.Create(new double[] { 0, 1, 0, 1 }, [4, 1]);
double[] y = [0, 4, 0, 2];
double[] weights = [1, 1, 1, 7];
var plans = new[] { Regressors.Ridge(0.5), Regressors.Ridge(1.5) };
var split = Splits.FromAssignments([-1, -1, 0, 0]);
var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
var usual = Validation.SelectBest(scores, plans, x, y, split);
var weighted = scores.WithWeights(weights, WeightUse.ScoreOnly);
var choice = Validation.SelectBest(weighted, plans, x, y, split);
```

```fsharp
let x = column [| 0.; 1.; 0.; 1. |]
let y = [| 0.; 4.; 0.; 2. |]
let weights = [| 1.; 1.; 1.; 7. |]
let plans: IRegressor<_> list = [ Regressors.Ridge 0.5; Regressors.Ridge 1.5 ]
let split = Splits.FromAssignments [| -1; -1; 0; 0 |]
let scores = ValidationScores(ValidationScore.RootMeanSquaredError)
let usual = Validation.SelectBest(scores, plans, x, y, split)
let weighted = scores.WithWeights(weights, WeightUse.ScoreOnly)
let choice = Validation.SelectBest(weighted, plans, x, y, split)
```

| Penalty | Predictions for test targets 0 and 2 | RMSE with equal weights | RMSE with weights 1 and 7 |
| --- | --- | --- | --- |
| 0.5 | 1 and 3 | 1.000 | 1.000 |
| 1.5 | 1.5 and 2.5 | 1.118 | 0.707 |

With equal weights, the smaller penalty wins (`usual.BestIndex` is 0). The larger penalty makes a smaller error
on the last row, so it wins the weighted comparison (`choice.BestIndex` is 1). `SelectBest` refits that plan on
all four rows. With `ScoreOnly` the refit gives each row equal weight.

`WithWeights` copies one weight per source row and returns a new request. Pass it first to `CrossValidate`,
`SelectBest` or `EvaluateSelection`. In nested validation each inner search uses only the weights of its outer
training rows. The table shows which steps use weights.

| `WeightUse` | Training, fitted transforms and refits | Test scores and optional training scores |
| --- | --- | --- |
| `FitAndScore` (default) | Weighted | Weighted |
| `FitOnly` | Weighted | Unweighted |
| `ScoreOnly` | Unweighted | Weighted |

The pooled score uses the weights of all held-out rows. The mean of the fold scores still gives each fold equal weight.
If every weight in a scored set is zero, each score is `NaN` with a reason. `SampleCount` counts rows supplied,
including those with zero weight.

All built-in measures accept scoring weights. For a custom measure, use `ValidationScore.FromMetrics` with an
unweighted and a weighted delegate. A measure made with `FromRanking` shares the ranking for those weights.
A measure with only an unweighted delegate can still use `FitOnly`.

## Save and load a pipeline

Run [SavedPipeline](https://github.com/axiotypic/axiotypic-dotnet/tree/main/learning/samples/SavedPipeline)
to exchange a ridge pipeline between C# and F#.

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

In F#, `use` closes the stream when the function returns. The loaded pipeline keeps the fitted standardizer and
predictor, so it can score new rows after the stream closes. The type argument to `Load` names the last model
in the pipeline.

```fsharp
open System.IO
open Axiotypic.MachineLearning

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
your own. A pipeline that ends in [a classifier](#save-a-classifier) has the same `Save`, and another method to load it.

**Privacy.** `model.TrainingData` says what the file keeps from the training rows. It is `None` for ordinary least
squares and the mean. That does not make a file anonymous, because the means, scales and coefficients come from the
rows. An ordinary least squares file can also hold one training target exactly. If the targets lie close together for
their size, the model measures them from the one nearest zero, and it needs that value to predict. It is `Derived` for
ridge. The file then also holds the number of rows and exact sums made from the standardized columns and the targets, or
exact results made from those sums. With few rows, these can reveal the rows. The one exception is a ridge fit in which
every feature is constant and the intercept is not penalized. It keeps only the mean, so it gives `None`.

**Check first.** `TrainingData` throws `NotSupportedException` if the pipeline's file format does not support the last
model. If you are unsure whether it does, call `TryGetSavedTrainingData`. Some models, such as boosted trees, can be
saved alone but not in a pipeline. The pipelines for classifiers, sparse features and documents have this method too.

```csharp
string kept = model.TryGetSavedTrainingData(out var trainingData)
    ? $"The file would keep this from the training rows: {trainingData}." // Derived for ridge
    : "This pipeline cannot be saved.";
```

```fsharp
let describe (model: FittedPipeline<'Model>) =
    match model.TryGetSavedTrainingData() with
    | true, trainingData -> $"The file would keep this from the training rows: {trainingData}."
    | false, _ -> "This pipeline cannot be saved."
```

Look at the returned `bool` first. If it is false, the value is `None`, which then says nothing. The method checks only
the last model and writes nothing, so `true` does not promise that `Save` will succeed. A file can exceed a limit, or the
steps can have different numbers of features. `None` still does not mean that a file is anonymous.

**Ridge.** The file keeps the state that the model has at the time. If a later query could still need another solve, it
holds the sums, and the loaded model solves when a query needs it. Otherwise it holds the exact results. A wide model
can hold both. Two saves of one model can therefore differ, but they give the same predictions. Other threads can
predict during a save. The sums grow with the square of the number of features. A file for 800 features and random data
had 9 MB.

**Errors.** `Save` checks everything first. If it cannot save a pipeline it throws `NotSupportedException` and writes
nothing. `Load` throws `FormatException` for a file that is damaged, cut short, from a newer version, too large or of
another model type. Each message starts with a fixed word, such as `UnknownStep`, `UnknownVersion` or `Truncated`.

**Files from other people.** Both methods take a `SavedFileLimits` from `Axiotypic.Numerics.Serialization`. Lower the
limits if you load files from people you do not know. `Load` checks the sums of a ridge model in pairs. Only a solve can
show that all of them fit together, so a query can still throw `FormatException`, and a wide model can take long to
solve. Exact results can hold very long numbers that take little space in the file, so a query can also use more memory
and time than the size of the file suggests. `Load` does not check that the reported slopes, means and scales match the
numbers that predict. To learn what a file does, test its predictions. The checksum finds accidental damage. It does not
show who wrote a file.

[Rules for saved files][saved-files] describes the layout. The [saved pipeline tests][saved-tests] show the exact text of
version 2.

### Save a sparse model

A fitted sparse pipeline that ends in a regressor has the same `Save` method, and `SparsePipeline.Load` reads the file.
This continues the [scaling example](#scale-sparse-columns).

```csharp
using (var file = File.Create("words.pipeline"))
{
    scaledModel.Save(file);
}

using var savedWords = File.OpenRead("words.pipeline");
var loadedWords = SparsePipeline.Load<SparseRidgeRegressionModel>(savedWords);
double[] laterScores = loadedWords.Predict(counts); // The same bits as scaledModel.Predict(counts)
```

```fsharp
let saveWords (model: FittedSparsePipeline<SparseRidgeRegressionModel>) path =
    use file = File.Create path
    model.Save file

let loadWords path =
    use file = File.OpenRead path
    SparsePipeline.Load<SparseRidgeRegressionModel> file
```

**Without scaling.** You can also save a model that you fitted without a pipeline, such as `sparse` in the
[first example](#fit-features-that-are-mostly-zero). Call `sparse.Save(file)`, then
`SparseRidgeRegressionModel.Load(file)`. Each `Load` refuses the other kind of file, and its message names the method to
use. A file from a sparse pipeline has its own format, so `Pipeline.Load` cannot read it.

**Columns have no names.** The file keeps them by position. New rows must have the same columns in the same order as the
training rows. If the columns are words, [a model for documents](#save-a-model-for-documents) saves the words with it.

**Privacy.** `TrainingData` is `None`. If only one training row has a value in a column, the slope and the scale of that
column still describe that row.

The rest is the same as for a dense pipeline. The errors, limits and advice on files from other people apply here too.

### Save a model for documents

A fitted text regression pipeline saves its words with the model, so the loaded model takes documents. This continues the
[example with six documents](#fit-a-model-to-documents).

```csharp
using (var file = File.Create("prices.pipeline"))
{
    textModel.Save(file);
}

using var savedText = File.OpenRead("prices.pipeline");
var loadedText = TextPipeline.Load<SparseRidgeRegressionModel>(savedText);
double[] laterPrices = loadedText.Predict(["Red pear, green pear", ""]); // The same bits as newPrices
```

```fsharp
open System.IO

let saveText (model: FittedTextPipeline<SparseRidgeRegressionModel>) path =
    use file = File.Create path
    model.Save file

let loadText path =
    use file = File.OpenRead path
    TextPipeline.Load<SparseRidgeRegressionModel> file
```

**Privacy.** The file holds every word of the list as text that anyone can read. The words come from the training
documents, so they can include names, places and account numbers. `TrainingData` is still `None`, because it only says
that the file has no training rows. Read `textModel.WordCounter.Words` before you share a file. A higher `minDocuments`
leaves out more of the rare words, but a name can occur in many documents. If the pipeline counts pairs, the list can
also hold a first name and a surname together. Word weights show how common each word was in the training documents.

**Newer Unicode data.** A later version of `Meziantou.Framework.Unicode` can treat a few characters differently, such as
those that Unicode has just added. A document with one of them can then split into other words, and its prediction can
change. [The rules for saved files][saved-files] give an example. The file keeps the version of Unicode that gave the
words. `Load` accepts another version, so compare the two and train the model again if they differ:

```csharp
if (loadedText.WordCounter.UnicodeVersion != WordCounter.CurrentUnicodeVersion)
{
    Console.WriteLine($"The words come from Unicode {loadedText.WordCounter.UnicodeVersion}.");
}
```

```fsharp
let usesCurrentUnicode (model: FittedTextPipeline<SparseRidgeRegressionModel>) =
    model.WordCounter.UnicodeVersion = WordCounter.CurrentUnicodeVersion
```

**Size.** The words and pairs count toward the manifest limit of `SavedFileLimits`, which is 16 MiB by default. That is
about 1.5 million words of eight letters.

The rest is the same as for a sparse pipeline.

### Save a classifier

A fitted classifier has the same `Save` method. `Pipeline.LoadClassifier` reads the file. This continues the
[example with eight children](#fit-logistic-regression).

```csharp
using (var file = File.Create("passed.pipeline"))
{
    fitted.Save(file);
}

using var savedClassifier = File.OpenRead("passed.pipeline");
var loadedClassifier = Pipeline.LoadClassifier<LogisticClassificationModel>(savedClassifier);
double[] laterChances = loadedClassifier.PredictProbabilities(children); // The same bits as chances
double[] laterLabels = loadedClassifier.PredictLabels(children); // 0 and 1
```

```fsharp
open System.IO

let saveClassifier (model: FittedClassificationPipeline<LogisticClassificationModel>) path =
    use file = File.Create path
    model.Save file

let loadClassifier path =
    use file = File.OpenRead path
    Pipeline.LoadClassifier<LogisticClassificationModel> file
```

The file also holds the `LabelRule`, so a loaded model has the same two labels, threshold and rule for a tie. The last
digits of a probability can still depend on the processor, the version of .NET and the other rows in the call, as they
do without a file. A probability at the threshold can then get the other label.

Three methods read the three kinds of file:

| What you saved | How to load it |
| --- | --- |
| A pipeline that starts with `Transforms.Standardize()` | `Pipeline.LoadClassifier<LogisticClassificationModel>(file)` |
| A pipeline that starts with `Transforms.ScaleSparse()` | `SparsePipeline.LoadClassifier<LogisticClassificationModel>(file)` |
| A logistic model that you fitted without a pipeline, such as `filter` in [the example with messages](#classify-features-that-are-mostly-zero) | `LogisticClassificationModel.Load(file)` |

If you use the wrong one, the error names the right one. The baseline can be saved in a pipeline, but not alone. If you
do not know which classifier a pipeline holds, put `IBinaryClassificationModel` between the angle brackets, or
`ISparseBinaryClassificationModel` for a sparse pipeline.

**Privacy.** `TrainingData` is `None`, but the means, scales and slopes can still describe one row, as for
[a sparse model](#save-a-sparse-model). The errors, limits and advice on files from other people are the same as for a
pipeline that ends in a regressor.

### Save a classifier for several classes

A pipeline or a model for several classes also has a `Save` method. The file holds the labels of the classes in their
declared order. `Pipeline.LoadMulticlassClassifier` reads a pipeline. This continues the
[comparison of penalties](#compare-plans-for-several-classes).

```csharp
using (var file = File.Create("reading.pipeline"))
{
    choice.Model.Save(file);
}

using var savedReading = File.OpenRead("reading.pipeline");
var loadedReading = Pipeline.LoadMulticlassClassifier<MultinomialLogisticClassificationModel>(savedReading);
string[] laterLevels = loadedReading.PredictLabels(readers); // "below" and "expected"
string firstColumn = loadedReading.Classes.Labels[0]; // "below"
```

```fsharp
open System.IO

let saveReading (model: FittedMulticlassClassificationPipeline<MultinomialLogisticClassificationModel>) path =
    use file = File.Create path
    model.Save file

let loadReading path =
    use file = File.OpenRead path
    Pipeline.LoadMulticlassClassifier<MultinomialLogisticClassificationModel> file

saveReading choice.Model "reading.pipeline"
let loadedReading = loadReading "reading.pipeline"
let laterLevels = loadedReading.PredictLabels readers // "below" and "expected"
let firstColumn = loadedReading.Classes.Labels[0] // "below"
```

A loaded model predicts from exactly the same numbers. The columns have the same order, and a tie still goes to the
class declared first. The last digits of a probability can still depend on the processor, the version of .NET and the
other rows in the call, as they do without a file. The label can then change if two classes are equally likely, or
almost. Use `MultinomialLogisticClassificationModel.Load` for a model that you fitted without a pipeline. If you do not
know which classifier a pipeline holds, put `IMulticlassClassificationModel` between the angle brackets.

**Privacy.** The file contains the labels as you wrote them. The rest is as for
[a classifier for two labels](#save-a-classifier).

### Save clusters

A [k-means model](#divide-rows-into-clusters) and a [pipeline that projects first](#find-clusters-after-a-projection)
have the same `Save` method. Each has its own `Load`. This continues the example with a projection.

```csharp
using (var file = File.Create("groups.pipeline"))
{
    groups.Save(file);
}

using var savedGroups = File.OpenRead("groups.pipeline");
FittedKMeansPipeline loadedGroups = FittedKMeansPipeline.Load(savedGroups);
int[] laterNumbers = loadedGroups.Assign(newScores); // The same numbers as groups.Assign(newScores)
```

```fsharp
open System.IO

let saveGroups (pipeline: FittedKMeansPipeline) path =
    use file = File.Create path
    pipeline.Save file

let loadGroups path =
    use file = File.OpenRead path
    FittedKMeansPipeline.Load file
```

For clusters without a projection, call `clusters.Save(file)` and then `KMeansModel.Load(file)`. If you use the wrong
`Load`, the error names the right one.

The file holds the means, axes and centers. The clusters keep their numbers, and a row that is equally close to several
centers still gets the lowest one. Columns have no names, so pass new rows with the same columns in the same order as in
training. A loaded model cannot continue training.

After a projection, the last digits of a component can depend on the processor and the version of .NET, as they do
without a file. A row that is almost equally close to two centers can then get the other cluster. Clusters without a
projection do not have this difference.

**Privacy.** `TrainingData` is `None`, because the file holds no list of training rows. A center can still show one.
Each center is the mean of the rows that its cluster had before the last iteration. If that was one row, or several
equal rows, the center is that row, or its components. The last iteration can then move rows. A center can therefore
show a training row even if its cluster has several rows at the end. The errors, limits and advice on files from other
people are the same as for [a pipeline that ends in a regressor](#save-and-load-a-pipeline).

### Save a classifier for documents

A classifier fitted to documents saves its words, any scales, its coefficients and its decision rule in one file.
`TextPipeline.LoadClassifier` reads it. This continues the [example with red and blue](#classify-documents).

```csharp
using (var file = File.Create("notes.pipeline"))
{
    fit.Save(file);
}

using var savedNotes = File.OpenRead("notes.pipeline");
var loadedNotes = TextPipeline.LoadClassifier<LogisticClassificationModel>(savedNotes);
double[] laterNotes = loadedNotes.PredictProbabilities(["green", "Red!"]); // About 0.428 and 0.625
double[] laterDecisions = loadedNotes.PredictLabels(["green", "Red!"]); // 0 and 1
```

```fsharp
open System.IO

let saveNotes (model: FittedTextClassificationPipeline<LogisticClassificationModel>) path =
    use file = File.Create path
    model.Save file

let loadNotes path =
    use file = File.OpenRead path
    TextPipeline.LoadClassifier<LogisticClassificationModel> file

saveNotes fit "notes.pipeline"
let loadedNotes = loadNotes "notes.pipeline"
let laterNotes = loadedNotes.PredictProbabilities [ "green"; "Red!" ] // About 0.428 and 0.625
let laterDecisions = loadedNotes.PredictLabels [ "green"; "Red!" ] // 0 and 1
```

The loaded model predicts from exactly the same words and numbers as `fit`. It has the same decision rule, which says
what happens to a probability that equals the threshold. The last digits of a probability can still depend on the
processor, the version of .NET and the other documents in the call, as they do without a file. A probability at the
threshold can then get the other label.

After a [search for a threshold](#choose-a-text-classifier-and-its-threshold), call `final.Save(file)` on the selection.
`TextPipeline.LoadClassifier` then gives a classifier with the chosen threshold.

The file holds the words but no training document. The advice on
[privacy, Unicode versions and size](#save-a-model-for-documents) applies here too.

### Save a classifier for documents and several classes

This saves the winner of the [example with six messages](#classify-documents-into-several-classes).
`TextPipeline.LoadMulticlassClassifier` reads the file.

```csharp
using (var file = File.Create("mail.pipeline"))
{
    mailChoice.Model.Save(file);
}

using var savedMail = File.OpenRead("mail.pipeline");
var loadedMail = TextPipeline.LoadMulticlassClassifier<MultinomialLogisticClassificationModel>(savedMail);
string[] laterMail = loadedMail.PredictLabels(["Where is my parcel?"]); // "delivery"
```

```fsharp
open System.IO

let saveMail (model: FittedTextMulticlassClassificationPipeline<MultinomialLogisticClassificationModel>) path =
    use file = File.Create path
    model.Save file

let loadMail path =
    use file = File.OpenRead path
    TextPipeline.LoadMulticlassClassifier<MultinomialLogisticClassificationModel> file

saveMail mailChoice.Model "mail.pipeline"
let laterMail = (loadMail "mail.pipeline").PredictLabels [ "Where is my parcel?" ] // "delivery"
```

The file holds the words, any weights or scales, the classes in the declared order and the coefficients. It also names
the rule for ties, by which the class declared first wins. The loaded model predicts from exactly the same words and
numbers. The last digits of a probability can still depend on the processor, the version of .NET and the other documents
in the call, as they do without a file.

The file holds no training document, but the words and the labels are readable text. The advice on
[privacy, Unicode versions and size](#save-a-model-for-documents) applies here too.

## Data and ownership

* `Fit` borrows its inputs for the call. A fitted model owns its state and supports concurrent prediction.
  `FitSpan` accepts borrowed tensor and target spans.
* `PredictInto` writes one double per row. `TransformInto` writes a flattened row-major matrix, and so does
  `PredictProbabilitiesInto` for several classes. Supply exact lengths, and do not let an output overlap an input.
  Padded and strided inputs work. An empty batch must keep the fitted width.
* Validate a pipeline on the original features. If you prepare them with all rows first, each fit learns something about
  the rows that test it.

For predictions with a variance, use the exact Gaussian process regressor in
[Axiotypic.MachineLearning.GaussianProcesses](https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md).
It is a separate package and fits into the same pipelines.

[component-regressor]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/test/Axiotypic.MachineLearning.Tests/PrincipalComponentsTests.cs
[component-benchmark]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/benchmarks/PrincipalComponents.md
[search-space]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/machine-learning-api.md#search-a-grid-or-sample-settings
[sparse-matrices]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/Sparse-matrices.md
[saved-files]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md
[saved-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/test/Axiotypic.MachineLearning.Tests/SavedPipelineTests.cs
[frame-ridge]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Modeling/README.md#hold-out-the-fifth-visit-to-check-the-prediction
[group-class]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/machine-learning-api.md#keep-groups-together-while-balancing-classes
[repeated]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/machine-learning-api.md#repeat-validation-or-choose-both-sides-of-a-split
[threshold]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/machine-learning-api.md#choose-and-test-a-decision-threshold

# Learning from C# and F#

[Plan and workstreams](machine-learning-plan.md) · [Execution](machine-learning-execution.md) · [Gaussian processes](gaussian-processes.md)

The [core implementation](../learning/src/Axiotypic.Learning/README.md) supports the dense
regression and K-fold examples below. The [numerical reference](machine-learning-reference.fsx)
checks their arithmetic independently. Named data, search and the later extensions remain proposals.
Keep the public vocabulary small. Configure an estimator, fit it, inspect the result and predict.
A fitted transform can change the features. A fitted predictor answers a task-specific question.
Training a neural network step by step and sampling a posterior need their own stateful APIs.

## The same fit in both languages

```csharp
using Axiotypic.Learning;
using System.Numerics.Tensors;

var x = Tensor.Create(new double[] { -1, 0, 1 }, [3, 1]);
double[] y = [1, 4, 4];
var query = Tensor.Create(new double[] { 2 }, [1, 1]);

var plan = Pipeline.Start(Transforms.Standardize())
                   .Then(Regressors.Ridge(penalty: 3.0));
var model = plan.Fit(x, y);
double[] predictions = model.Predict(query);  // [4.5]
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Learning

let column (data: double[]) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let x = column [| -1.; 0.; 1. |]
let y = [| 1.; 4.; 4. |]
let query = column [| 2. |]
let plan =
    Pipeline.Start(Transforms.Standardize())
        .Then(Regressors.Ridge(penalty = 3.0))

let model = plan.Fit(x, y)
let predictions = model.Predict(query)  // [| 4.5 |]
```

The estimator also works alone as `Regressors.Ridge(3.0).Fit(x, y)`. Its penalty then
operates on the original scale. In the pipeline, `model.Standardizer` exposes training means and
scales, and `model.Model.Slopes` gives the coefficients on the standardized scale.

For example, a caller can reuse a batch buffer immediately after `Fit`. The tensor wraps the
buffer, so clearing it changes the tensor. The fitted scaler and coefficients keep their values.

```csharp
double[] buffer = [-1, 0, 1];
var batch = Tensor.Create(buffer, [3, 1]);
var snapshot = plan.Fit(batch, y);
Array.Clear(buffer);
double score = snapshot.Predict(query)[0];  // Still 4.5
```

```fsharp
let buffer = [| -1.; 0.; 1. |]
let snapshot = plan.Fit(column buffer, y)
System.Array.Clear(buffer)
let score = snapshot.Predict(query)[0]  // Still 4.5
```

### Dense contracts

The baseline, ordinary least squares, ridge, the pipeline and the exact GP share these contracts.

```csharp
public interface IRegressor<out TModel> where TModel : IRegressionModel
{
    TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
               CancellationToken cancellationToken = default);
}

public interface IRegressionModel
{
    int FeatureCount { get; }
    double[] Predict(Tensor<double> features);
    void PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);
}
```

`FitOptions` supplies the worker limit and [run seed](machine-learning-execution.md#random-streams).
Memory budgets and reproducibility modes are planned. Algorithm-specific settings such as the penalty
belong to the immutable estimator. Concrete estimators provide `FitSpan` for borrowed double-precision
inputs and `FitNumeric` for checked conversion from generic numeric inputs. For dense transforms, `Fit(x)` learns
state and `Transform(x)` or `TransformInto(x, destination)` applies it. Use a dedicated supervised
transform contract for selectors depending on `y`. An immutable `Then` appends a compatible step.
Only an estimator may terminate a prediction pipeline. Reject a second estimator or incompatible
input type at compile time where possible. Check dimensionality and names before allocation.

* **Shapes.** Use `[observation, feature]`, `[observation]` targets and scalar predictions,
  `[observation, class]` probabilities and `[observation, output]` multi-output predictions.
  Preserve the batch axis for one row. Reject empty training data, wrong rank and inconsistent lengths.
  Accept zero prediction rows with the fitted width. Require an exact logical output shape and
  reject overlapping writes. Leave padding untouched.
* **Ownership.** `Tensor.Create` can wrap mutable storage. Borrow through the call only.
  A fitted value owns all state needed after return. Snapshot arrays in options, coefficients,
  training inputs needed for prediction, vocabularies and class order. A read-only view alone
  cannot guarantee immutability. Simultaneous predictions use separate workspaces.
* **Failures.** Throw argument exceptions with the parameter and offending coordinate for bad data.
  Use `OperationCanceledException` on cancellation. Record solver, tolerance, iterations, stopping
  reason and warnings. A failed fit cannot silently produce a usable predictor. Provide a separate
  diagnostic result for iterative runs whose best iterate may still be worth inspecting.
* **Task capabilities.** A classifier exposes labels and class order. Raw scores, calibrated
  probabilities, intervals, marginal distributions and joint draws are opt-in capabilities.
  Distinguish a logit from a probability. For binary classification record the positive label,
  threshold and tie rule. A clustering result can expose assignments alone.
* **Weights.** Introduce explicit sample weights when the estimator and all relevant steps
  support them. Specify loss normalization, finite nonnegative weights and positive total weight.
  Reject unsupported weighted fits. Preserve group IDs, offsets, trial counts and exposure separately.

### Numerical choices that change the answer

Standardization learns each training column's mean and **population** standard deviation.
The scaler and mean regressor use compensated arithmetic to preserve small variations
around a large offset. For example, an equal mix of 10¹² and 10¹² + 1 centers at
10¹² + 0.5 and standardizes to −1 and 1. For shifted columns, preserve the center's
rounding remainder alongside the reported mean when saving a fitted transform.
For a constant feature use scale one after centering and record it. Exclude a declared intercept.
Fit numeric mean imputation before standardization when requested. Compute that mean from observed
training values and fail on an all-missing column. Default training rejects missing values and
infinities. Never discard a row implicitly.

With intercept `b` and transformed features `Z`, minimize
`||y − b − Zw||² + λ||w||²`. Use a finite positive `λ` for ridge. By default the intercept
is unpenalized, so it absorbs constant training columns. Omit those columns from the
solve and return zero for their slopes in the original feature order. If all columns
are constant, predict the training target mean. Otherwise, shift large offsets in
the features and responses for the provisional QR solve. Apply
the shifts only to observations. Each slope penalty row has a zero intercept entry
and a zero response.

For either intercept policy, group exactly proportional varying columns. Write the
columns in a group as `sⱼ x` and let `S = Σsⱼ²`. To give the group an aggregate
slope `w` on `x`, assign slope `sⱼ w/S` to column `j`. This minimizes the squared
norm, so fit the representative once with penalty entry `√λ / √S`. For example,
`x` and `2x` receive slopes `w/5` and `2w/5`. Test proportionality by comparing
cross products exactly. A rounded ratio can incorrectly merge distinct features.
Restore the original column order so queries can vary the features independently.

With `penalizeIntercept: true`, combine the intercept and constant columns into one
effect. For `c = (1, constant feature values)` and `D = cᵀc`, the coefficients of
minimum squared norm giving a constant effect `b` are `bc/D`. Fit this effect with
penalty `λb²/D` and recover each coefficient for prediction. Equal constant columns
then receive identical slopes. If there are no varying columns, the coefficient
vector is `c Σy / (nD + λ)`.

Write `W = n` and `D = 1` for an unpenalized intercept, or `W = nD + λ` when
penalized. Eliminating the intercept gives cross terms
`C(x,z) = W Σxz − D (Σx)(Σz)`. After the augmented design passes the QR rank
check, test whether every `C(x,y)` vanishes. In that case the optimal varying
slopes are zero and the intercept is `Σy / W`. Compute column sums and cross
products from the original inputs using integer bins indexed by binary
exponent. For a nonconstant fit, retain the upper triangle of the uncentered
feature products to recover the equations for any group.

Check each group's fitted contribution and each fitted training row for
cancellation. Two large slopes can cancel on a row even when neither slope
is small. If the prediction loses about half its significant bits, refine
the groups present on that row and those with nonzero column sums, which
affect the prediction through the intercept.

Large column means can also cancel in the intercept equation. Compare
the constant effect with the scale of the targets and the largest sum of
absolute slope contributions on any row. When cancellation is possible,
check `Σy − Σⱼ wⱼ Σxⱼ` against the sum of the term magnitudes using exact
products. If large terms cancel, refine the groups with nonzero column
sums and recompute the intercept.

Include any group with a small fitted effect or support confined to rows
with small responses. For each selected group, follow all nonzero cross
terms, including indirect connections. Solve the whole connected block
with right-hand side `C(x,y)` and matrix entries `C(x,z)` plus `λW/S` on
each group's diagonal.

After the numerical rank check, estimate the 1-norm condition number
of the scaled QR factor `R`. Solve `Rᵀx = s`, choosing each sign of `s`
to maximize the next `|xᵢ|`. This detects growth from off-diagonal
entries. The estimate `‖R‖₁ ‖x‖∞` is a lower bound, so it can miss some
ill-conditioned systems. Refine every group for estimates of at least 2²⁶,
provisional overflow, a coefficient or constant effect within a factor
of two of the range limit, or a nonzero slope that restores to zero or
a subnormal value. Check final coefficients after expanding the groups.

For coupled blocks, clear the denominators and use fraction-free elimination.
The integer sizes can grow with the number of groups. At 64 groups or more, first
try a scaled Cholesky solve. Reuse its factor for corrections and evaluate the
residual against the exact equations after each pass. The positive penalty gives
a lower bound on the matrix that turns this residual into a bound on the slope
errors. If the factorization fails or the residual stops decreasing before it
meets the bound, use fraction-free elimination on the original block.

Use `Regressors.OrdinaryLeastSquares()` for an unpenalized fit. It requires full column rank.
Near overflow the predictor recomputes the sum from the fitted weights and their original
scales. Even a small contribution can decide whether the prediction rounds to a finite double.
For a [minimum-norm solution](../numerics/Least-squares.md#minimum-norm-solutions), call
`LeastSquares.SolveMinimumNorm` directly with the full design, including any intercept column.
Check memory for the augmented matrix, especially for wide problems. A later dual or iterative solver
must agree on the intercept and loss convention.
Keep inferential tests for unpenalized models out of the ridge result.

Ridge scores ordinary rows with a tensor dot product. A new query can
combine slopes that never canceled on any training row. For severe
cancellation or values near the limits of the double range, score with the
coefficient fractions before rounding. If any group still uses QR estimates,
complete the refinement from the retained sums and products on the first
such query. If a wide block still has a nonzero residual, round both ends
of the prediction error interval. When they disagree, use fraction-free
elimination to resolve the rounding, including ties at the overflow limit.
Concurrent callers share each solve. For `p` varying groups the model can
retain O(p²) statistics until all blocks are solved exactly, independent
of the observation count. The fitted model keeps no training rows.
For an all-zero query, return the fitted intercept directly if every group
that can affect it has already been refined. Check the same rounding bound
when computing that intercept and the individual slopes after expanding
proportional groups. A dot product that rounds to zero on a nonzero query
still needs the cancellation check.

For mean absolute error and root mean squared error near the overflow
limit, recompute the residuals from the original operands with exact sums.
To round the root, compare the sum of squares with the squared midpoints
between adjacent candidate results multiplied by the observation count.

## Named data

Use the existing `Series<T>` and `ReadOnlyDataFrame` as column sources. Plan an optional adapter
to the statistical modeling work. A user requests predictors, response and optional metadata by
role. Bind by unique ordinal name and exact type, even if the frame allows duplicate names.
Exclude the target and split keys from predictors unless explicitly selected as valid inputs.
Keep an input schema distinct from the encoded feature layout and the design's coefficient order.

The proposed boundary is a reusable **recipe** that binds a fresh `DesignMatrixBuilder` to training
rows. The builder can learn centers at registration time. Registering the full dataset before
splitting leaks information. Carry the resulting schema into prediction and call `TransformInto`
for new frames. Bind an explicit intercept exactly once and keep offsets separate.

Preserve the scaling policy of the step that owns the transformation. For a Learning scaler,
request unscaled continuous columns from Modelling. For a recipe that specifies Modelling's
scaling, apply the fitted design schema directly. Reject two scaling requests for the same column.

| Owner | Spread | Constant column |
| --- | --- | --- |
| Learning `Standardize` | Population standard deviation (divisor n) | Center and store scale one. New values are measured from the training constant. |
| Modelling `Scale.SampleStandardDeviation` | Sample standard deviation (divisor n − 1) | Reject a zero or undefined divisor. Report the column and training fold. |

Check both paths with `[0, 2]` (scales 1 and √2), `[3, 3]` and a single training row.
Persist the choice and learned values with the model. Never switch policies to recover a failed fold.

Retain declared category keys, order, equality and unused levels. Learn undeclared vocabularies
from training rows alone. Treat missing, unseen and reference levels distinctly. Default to an
error on unseen keys. An explicit unknown bucket must be present in the fitted schema.
Reordering input columns should preserve scores. Replacing a key comparer or changing an input
type should fail. A portable model must reject a comparer it cannot serialize faithfully.

## Evaluation and search

```csharp
var options = new FitOptions(seed: 42);
var folds = Splits.KFold(folds: 3);
var report = Validation.CrossValidate(plan, x, y, folds, Metrics.RootMeanSquaredError, options);
var outOfFold = report.Predictions;
```

1. `KFold` describes the split. Validation uses the run seed to split row indices once.
   Apply each selection to every aligned input. Keep stable row IDs.
   Reuse the same splits across candidates. Keep groups intact and use forward splits with a gap
   where time order matters.
2. Fit the whole pipeline on the training partition. Use held-out data only for scoring.
   Generate cross-fitted encodings for target-dependent preprocessing. Reserve inner validation
   for early stopping, calibration, threshold selection and search.
3. Return per-fold scores, coverage, failures and predictions restored to source order.
   For ordinary K-fold, each row is held out once. For repeated or rolling splits include the
   split ID and mark uncovered rows. Report pooled RMSE from squared errors separately from
   the average fold RMSE. Specify undefined cases such as R² for constant targets.
4. Search over typed candidate plans with explicit optimization direction, tie-breaking and budgets.
   Refit the selected plan on all development rows. Use an untouched test set or nested validation
   for a performance estimate. Never score a silently reduced set of successful folds.

A decisive leakage test holds out `1000` from `[0, 2, 1000]`. The training scaler must have mean 1
and scale 1. Changing the held-out value must leave both and the fitted coefficients unchanged.
Repeat with a held-out-only category, duplicate column names, a missing target and a permuted row map.

## Extending the first pipeline

Use these cases to test how much of the first design generalizes before freezing the interfaces.
Each one introduces an implementation requirement that ridge alone would miss.

| Addition | Implementation choice | Test that matters |
| --- | --- | --- |
| Binary logistic regression | Reuse the [statistical fitter](../numerics/src/Axiotypic.Numerics.Regression/README.md#fit-logistic-regression) for unpenalized inference. For penalized prediction minimize stable log loss plus an explicit penalty using L-BFGS. Return logits, probabilities and labels separately. | Reference gradients and fixed scores, complete separation, extreme logits, reversed class order and threshold ties |
| Multiclass classification | Use a declared class axis and softmax loss, then add one-vs-rest composition for compatible estimators. Preserve columns for declared classes. | A training fold missing a class must follow a documented policy and never shift label IDs |
| Neighbors and k-means | Block `Distances.Cross`. Retain a bounded top-k set per query or just the closest center. Snapshot neighbor training rows. Use seeded k-means++ starts and specify empty-cluster recovery. | Ties, duplicate points, schedule-independent restarts and comparison of inertia and assignments up to label permutation |
| Trees and forests | Start with sorted numeric splits, impurity or squared-error gain and deterministic ties. Store a flat node array for scoring. Add independent bootstrap and feature streams per tree. | Hand-computed split, constant features, leaf sizes, serial/parallel equality and out-of-bag scores using only eligible trees |
| PCA | Center inside each fold, reuse a thin SVD and retain means, loadings and explained variance. Align the transform with the fitted feature order. | Compare reconstruction and projection matrices to tolerate sign changes and rotations in repeated singular subspaces |
| Sparse text | Fit a training-only vocabulary or deterministic hashing recipe. Compute document frequency inside each fold, then scale sparse rows without implicit centering. | Unknown words, repeated tokens, empty documents and equality with a small dense reference |

## F# as a release criterion

Follow the [F# component guidelines](https://learn.microsoft.com/en-us/dotnet/fsharp/style-guide/component-design-guidelines)
and the [Values companion precedent](../values/src/Axiotypic.Values.FSharp/README.md).
Keep the core usable directly from F#. Use named methods for every operator, typed options with
defaults, and array and tensor entry points. Keep spans at the synchronous boundary. The
[reference](machine-learning-reference.fsx) shows where F# needs explicit length spans and `&` for `in` arguments.
Do not require F# callers to store byref-like values in closures or sequences.

An optional `Axiotypic.Learning.FSharp` can add curried functions without wrapping the fitted types.

```fsharp
open Axiotypic.Learning.FSharp

let fit =
    Pipeline.start Transforms.standardize
    |> Pipeline.thenRegressor (Regressors.ridge 3.0)
    |> Regression.fit x y

let estimates = column [| 2. |] |> Regression.predict fit
```

Build core-only C# and F# consumers plus a companion consumer. Exchange a custom estimator and
a fitted predictor between languages. Test generic inference for `float32` and `float` in F#,
named arguments, invalid schemas, cancellation, GP composition and a custom neural step.
Compile examples against packages, including a C# application with no `FSharp.Core` dependency.
Only introduce computation expressions if they simplify a demonstrated workflow.

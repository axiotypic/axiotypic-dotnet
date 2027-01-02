# Machine learning from C# and F#

[Plan and workstreams](machine-learning-plan.md) · [Execution](machine-learning-execution.md) · [Gaussian processes](gaussian-processes.md)

The [core implementation](../learning/src/Axiotypic.MachineLearning/README.md) supports the dense regression and
validation examples below. The [numerical reference](machine-learning-reference.fsx) checks their arithmetic
independently. The [`Axiotypic.MachineLearning.Modeling`](../learning/src/Axiotypic.MachineLearning.Modeling/README.md)
package binds named columns. Keep the public vocabulary small. Configure an estimator, fit it, inspect the result and
predict. A fitted transform can change the features. A fitted predictor answers a task-specific question. Training a
neural network step by step and sampling a posterior need their own stateful APIs.

## The same fit in both languages

In an F# project, reference `Axiotypic.MachineLearning` and open that namespace. C# and F# use the same plan
and model types. The [F# sample](../learning/samples/RidgeRegression/README.md) runs from a checkout and compares
ridge with ordinary least squares. See [calling the API from F#](#f-as-a-release-criterion) for functions and reusable buffers.

The F# examples below reuse the imports and the `column` helper from the first example. Use a fresh scope for each
new data set. The first fit uses three observations, one feature and one target per row.

```csharp
using Axiotypic.MachineLearning;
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
open Axiotypic.MachineLearning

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
    bool AcceptsMissingFeatures => false;
    TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
               CancellationToken cancellationToken = default);
}

public interface IRegressionModel
{
    bool AcceptsMissingFeatures => false;
    int FeatureCount { get; }
    double[] Predict(Tensor<double> features);
    void PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);
}
```

Validation asks the plan whether it accepts missing features before it checks the rows. By default, it rejects NaN.
For a regressor that handles missing values, return `true` from `AcceptsMissingFeatures` on both the regressor and
its fitted model. The base classes `Regressor<TModel>` and `RegressionModel` then pass NaN to `FitCore` and
`PredictCore`. Validation never fills in a missing value or drops a row. A pipeline accepts missing features only if
every step does. `Standardize` requires finite values, even if the final regressor accepts NaN. Always reject infinite
features and nonfinite targets. Report the original row and, for a feature, its column.

Features that are mostly zero have separate contracts with a `SparseMatrix<double>` in place of the tensor:
`ISparseRegressor<TModel>` and `ISparseRegressionModel`. They are separate, because an estimator that needs every value
of a dense tensor cannot accept a sparse matrix without filling in the zeros. `Validation.CrossValidate` accepts either
kind of plan and runs the folds with the same code. `SparsePipeline` joins `Transforms.ScaleSparse()` to a sparse
regressor or classifier. It has its own name, because F# 11 cannot choose between two overloads of `Pipeline.Start` when
a function passes on a parameter without a type. A sparse regressor can also opt in through `AcceptsMissingFeatures`. A
stored NaN means a missing value. An unstored entry is zero. `ScaleSparse` requires finite values.

Documents are a list of strings. `Transforms.CountWords().Fit(documents)` learns the vocabulary. Its `Transform` method
returns a `SparseMatrix<double>` of counts. `TextPipeline` learns the vocabulary and counts words in one pass, then
optionally weights the words or scales the columns before fitting a sparse regressor. A separate class keeps F# 11 calls
to `SparsePipeline.Start` unambiguous when the caller passes a parameter without a type. `Validation.CrossValidate`,
`SelectBest` and `EvaluateSelection` learn the words inside each fold. See
[selection on documents](#selection-on-documents).

* **Fixed rule.** The caller cannot supply a function that splits text, because a saved file cannot hold one.
* **Same words on every machine.** .NET takes its rules for case and equal characters from the operating system, and has
  few of them with invariant globalization. The counter uses `Meziantou.Framework.Unicode`, which has its own data.
* **Pairs of words.** `Transforms.CountWordsAndPairs(minDocuments)` also counts
  [adjacent pairs](../learning/src/Axiotypic.MachineLearning/README.md#count-pairs-of-adjacent-words). It has no default
  minimum, because keeping every pair costs much more memory. During a fit, a pair is the numbers of its two words. Only
  the pairs that the fit keeps get a text. A saved file
  [lists them among the words](saved-files.md#the-fields-of-a-text-pipeline).
* **Word weights.** `Transforms.WeightWords()` is
  [one fixed form of TF-IDF](../learning/src/Axiotypic.MachineLearning/README.md#weight-words-by-how-rare-they-are). It
  has no options, because in the
  [trial](https://github.com/axiotypic/axiotypic-dotnet/issues/1499#issuecomment-8231513176) neither the weights nor the
  length of 1 did as well alone. `FittedWordWeighter` refuses a value that is not a count, because 1 + ln k is negative
  for a small k. A pipeline has word weights or column scales and not both. A saved file
  [holds the weight of each word](saved-files.md#word-weights).

Dense plans declare support for row weights through `IWeightedRegressor<TModel>` or
`IWeightedBinaryClassifier<TModel>`. Sparse plans use `IWeightedSparseRegressor<TModel>` or
`IWeightedSparseBinaryClassifier<TModel>`. Each extends the corresponding plan interface. A plan can support
weights for one kind of input only. For example, logistic regression accepts fitting weights for dense inputs.

```csharp
public interface IWeightedRegressor<out TModel> : IRegressor<TModel> where TModel : IRegressionModel
{
    bool AcceptsWeights => true;
    TModel FitWeighted(Tensor<double> features, double[] targets, double[] weights, FitOptions? options = null,
                       CancellationToken cancellationToken = default);
}
```

`AcceptsWeights` can differ between two plans of one type. `Regressor<TModel>` and `BinaryClassifier<TModel>` answer
`false` by default. A dense pipeline that standardizes its inputs follows its last step. Both base classes validate
all rows and omit rows with weight zero before calling `FitWeightedCore`. If every other weight is one, they call
`FitCore`, so those weights give the same bits as none.

`FitWeighted` and `CrossValidateWeighted` have names of their own. An overload of `Fit` would make the existing call
`Fit(x, y, null)` ambiguous between the weights and the options. F# also cannot choose between two overloads when a
function passes on a parameter without a type.

`FitOptions` supplies the worker limit and [run seed](machine-learning-execution.md#random-streams).
Memory budgets and reproducibility modes are planned. Algorithm-specific settings such as the penalty
belong to the immutable estimator. Concrete estimators provide `FitSpan` for borrowed double-precision
inputs and `FitNumeric` for checked conversion from generic numeric inputs. For dense transforms, `Fit(x)` learns
state and `Transform(x)` or `TransformInto(x, destination)` applies it. Use a dedicated supervised
transform contract for selectors depending on `y`. An immutable `Then` appends a compatible step.
Only an estimator may terminate a prediction pipeline. Reject a second estimator or incompatible
input type at compile time where possible. Check dimensionality and names before allocation.

* **Shapes.** Use `[observation, feature]` for inputs and `[observation]` for targets, scalar predictions and the
  probability of the positive label. Use `[observation, class]` for the probabilities of [several
  classes](#classifiers-for-several-classes). Reserve `[observation, output]` for multiple outputs. Preserve the batch
  axis for one row. Reject empty training data, wrong rank and inconsistent lengths. Accept zero prediction rows with
  the fitted width. Require an exact logical output shape and reject overlapping writes. Leave padding untouched.
* **Ownership.** `Tensor.Create` can wrap mutable storage. Borrow through the call only. A fitted value owns all state
  needed after return. Snapshot arrays in options, coefficients, training inputs needed for prediction, vocabularies and
  class order. A read-only view alone cannot guarantee immutability. Simultaneous predictions use separate workspaces.
* **Failures.** Throw argument exceptions with the parameter and offending coordinate for bad data.
  Use `OperationCanceledException` on cancellation. Record solver, tolerance, iterations, stopping
  reason and warnings. A failed fit cannot silently produce a usable predictor. Provide a separate
  diagnostic result for iterative runs whose best iterate may still be worth inspecting.
* **Task capabilities.** A classifier exposes labels and class order. Intervals, marginal distributions and joint draws
  are opt-in capabilities. So are the raw scores of a model with more than two classes, which always gives
  [probabilities](#classifiers-for-several-classes). A [classifier for two labels](#classifiers-for-two-labels) always
  gives both. Distinguish a logit from a probability. A clustering result can expose assignments alone.
* **Weights.** A row with weight `w` has the effect of `w` copies of that row. Require finite weights of zero or more
  with a total above zero, and name the row of a bad one. The loss is a weighted sum and not a mean, so doubling every
  weight has the effect of halving a penalty. Reject weights if any step cannot use them, and never ignore them.
  Preserve group IDs, offsets, trial counts and exposure separately.

### Classifiers for two labels

A classifier for two labels has contracts of its own. A model with [more classes](#classifiers-for-several-classes)
needs one probability per class for each row, so it cannot share them.

```csharp
public interface IBinaryClassifier<out TModel> where TModel : IBinaryClassificationModel
{
    bool AcceptsMissingFeatures => false;
    LabelRule LabelRule { get; }
    TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
               CancellationToken cancellationToken = default);
}

public interface IBinaryClassificationModel
{
    bool AcceptsMissingFeatures => false;
    int FeatureCount { get; }
    LabelRule LabelRule { get; }
    double[] PredictLogOdds(Tensor<double> features);
    double[] PredictProbabilities(Tensor<double> features);
    double[] PredictLabels(Tensor<double> features);
    // Each method also has a form that writes to a span, such as PredictProbabilitiesInto.
}
```

* **Labels.** They are two different finite doubles, 1 and 0 by default. `LabelRule` holds both, says which one is
  positive, and gives the threshold and what happens at a tie. The plan and the fitted model expose the same rule.
  `EncodeTargets` returns a new array of 1 for the positive label and 0 for the negative one. It accepts a sample
  with just one label for scoring and reports the row of any unknown label. Numeric targets convert to doubles as
  in `FitNumeric`.
* **Numeric prediction.** The dense prediction methods and their span forms accept the numeric features used for
  `FitNumeric`. Extension methods on `IBinaryClassificationModel` share the regression checks for shape, conversion,
  missing values and overlap. A matrix of doubles needs no copy.
* **Raw score.** It is always the log odds of the positive label, so a score has one meaning for every classifier. It can
  be infinite, because a tree can give a probability of exactly 0 or 1. A model whose score is something else, such as
  the distance to a boundary, needs a step that turns its score into a probability before it can use these contracts.
* **Sparse features.** `ISparseBinaryClassifier<TModel>` and `ISparseBinaryClassificationModel` have the same members with
  a `SparseMatrix<double>` in place of the tensor. One classifier can implement both contracts, and so can its model.
  `Classifiers.Logistic` does, so the kind of features does not decide the name of the plan or of the model.
* **One label.** Both labels must occur among the training rows that count toward the fit. The logistic and positive
  share classifiers accept dense row weights. Positive share accepts sparse fitting weights too. Each label needs
  positive total weight. Validation checks every fold before the first fit and names the first fold that fails.
* **Validation.** `CrossValidate` returns held-out probabilities. Metrics get 1 and 0 as targets, whatever the labels are,
  so a `RegressionMetric` can score a classifier. `CrossValidateWeighted` uses a `WeightedRegressionMetric` and the same
  weights for fitting and scoring. `WeightUse.FitOnly` gives each held-out row weight one, and `WeightUse.ScoreOnly`
  permits any dense plan. For named scores or sparse inputs, use [`WithWeights`](#weight-fits-and-scores).
  Neither the weights nor their use changes the split.
* **Overloads.** `CrossValidate` has optional parameters for a classifier but not for a regressor. If an F# 11 function
  passes on a plan without a type, the compiler prefers an overload that leaves no parameter out, so most such functions
  still get the one for a regressor.
* **Pipelines.** `Then` for a classifier is an extension method, for `Pipeline` and for `SparsePipeline`. A second
  ordinary overload would stop an F# 11 function from compiling if it passes on a regressor without a type. The compiler
  prefers an ordinary method to an extension, so such a function still gets the one for a regressor. `Then` for word
  weights is an extension for the same reason, so a function that passes on a scaler still compiles.
* **Saving.** A pipeline that ends in a classifier is read with `LoadClassifier<TModel>`. `Load<TModel>` cannot serve
  both, because C# does not allow two methods that differ only in the constraint on `TModel`. The file has
  [a format of its own](saved-files.md#the-fields-of-a-classifier), and holds the labels and the threshold. A classifier
  that takes documents has [another](saved-files.md#the-fields-of-a-text-classifier), which also holds the words.

### Classifiers for several classes

One row has one of several declared classes. An outcome where a row can have many labels at once needs another contract.

```csharp
public sealed record ClassLabels(params string[] labels); // At least two different labels. Their order matters.

public interface IMulticlassClassifier<out TModel> where TModel : IMulticlassClassificationModel
{
    bool AcceptsMissingFeatures => false;
    ClassLabels Classes { get; }
    TModel Fit(Tensor<double> features, string[] targets, FitOptions? options = null,
               CancellationToken cancellationToken = default);
}

public interface IMulticlassClassificationModel
{
    bool AcceptsMissingFeatures => false;
    int FeatureCount { get; }
    ClassLabels Classes { get; }
    Tensor<double> PredictProbabilities(Tensor<double> features); // [observation, class]
    void PredictProbabilitiesInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);
    string[] PredictLabels(Tensor<double> features);
}
```

* **Class order.** The caller declares the classes. A plan never collects them from the targets, because a fold that
  lacks a class would then move the columns after it. The plan, the model, the held-out probabilities and the confusion
  matrix use the declared order. Labels are strings and compare by their exact characters. The error for a label that is
  not declared does not repeat it, because it can hold data about a person.
* **Decisions.** The prediction is the class with the largest probability. Equal probabilities go to the class declared
  first. No tolerance decides what is equal, so rounding can break a tie that is exact on paper. The baseline adds
  weights exactly to avoid this. `PredictLabels` finds the probabilities for a batch of rows at a time, because those of
  every row can need far more memory than the features.
* **A class without a training row.** The fit fails, and so does a class whose rows all have weight 0. Validation checks
  every fold before the first fit and names the lowest fold that fails, with its missing classes. A test fold may lack a
  class.
* **Probabilities.** Each is from 0 to 1, and a row adds up to 1 within 10⁻⁶. Log loss uses the values as they are. It
  is infinite if a class occurs whose probability is 0 and the row has a positive weight. Clipping at a small number
  would let that number decide the score.
* **Weights.** They mean the same as [for other plans](#weight-fits-and-scores). The confusion matrix keeps both the
  number of rows and their weight. Accuracy uses the weight.
* **Metric names.** `MulticlassLogLoss` is not an overload of `LogLoss`. The labels have another type and the call needs
  the classes. `ValidationScore.LogLoss` serves both kinds of classifier, because its meaning is the same.
  `ValidationScore.MulticlassAccuracy` has no rule or threshold.
* **Result type.** `CrossValidationResult` holds one prediction per row, so `CrossValidate` returns a
  `MulticlassValidationResult` for several classes. It keeps a matrix, the classes and the decisions. `SelectBest`
  returns a `MulticlassPlanSelection`, whose `Best` is that result for the winner.
* **Sparse features.** `ISparseMulticlassClassifier<TModel>` and `ISparseMulticlassClassificationModel` have the same
  methods for fitting and prediction, with a `SparseMatrix<double>` in place of the tensor.
  `Classifiers.MultinomialLogistic` and its model implement both kinds of contract. A row with no entries has the
  intercepts as its scores. Neither kind of fit accepts row weights, so there is no contract for a weighted sparse fit.
  `CrossValidate` takes both kinds. For sparse features, it accepts weights for the scores and rejects weights for the
  fits before the first fit. The dense call also has an overload without options. With it, F# infers a tensor in a
  function such as `let validate x = Validation.CrossValidate(scores, plan, x, y, split)`, even if the plan fits both
  kinds of features. With options, such a function must name the type of its features in F# 11.
* **One versus rest.** `Classifiers.OneVersusRest(classes, classifier)` fits an `IBinaryClassifier<TModel>` once for each
  class, on the same rows with the same options. For separate probabilities `pₖ`, it predicts `pₖ / Σⱼ pⱼ`. This leaves
  probabilities alone that already add up to 1. It works with `log pₖ = −log(1 + exp(−sₖ))`, where `sₖ` is the log odds,
  so a row whose `pₖ` all round to 0 keeps their ratios. If every `sₖ` is negative infinity, each class gets `1 / K`.
  Dividing the odds `pₖ / (1 − pₖ)` by their total picks the same class, but changes probabilities that are already
  right. Nothing calibrates the result. A classifier with a threshold other than 0.5 is rejected, because the largest
  probability decides. If the fit for a class fails, an `InvalidOperationException` names the class and keeps the original
  error as its inner exception. The fitted type exposes the separate models and their log odds, and has no saved form.
* **Pipelines.** `Then` also takes a classifier for several classes, and the pipeline has the classes of that
  classifier. The training rows of each fold decide the means and scales.
* **Documents.** A `TextPipeline` also ends in an `ISparseMulticlassClassifier<TModel>`. `CrossValidate` and
  `SelectBest` take the resulting `TextMulticlassClassificationPipeline<TModel>` with a list of strings. Each fit learns
  its words, and any weights or scales, from its own training documents. The word counter rejects weights for the fits.
* **Types in F# 11.** `Then` for several classes is in `MulticlassPipelineExtensions`, for a `Pipeline` and for
  documents, and its parameter is `multiclassClassifier`. An F# function that passes on a classifier without a type
  therefore still gets the one for two labels. The calls of `CrossValidate` and `SelectBest` for a text regressor, and
  those of `SelectBest` for a tensor and several classes, also have overloads without options. With them, F# 11 still
  infers the documents' regression or the tensor. A function must name a type if it passes on options or a cancellation
  token. So must one that passes on its plan, features and targets to `CrossValidate`, for example `(y: string[])`. F#
  preview infers the types in both cases.
* **Named columns.** `Features.Combine(...).Then(classifier)` gives a `FrameMultinomialLogisticPlan`. Its target is a
  text column and its probabilities are a matrix, so it has methods of its own on `FrameValidation`. The fitted type does
  not implement `IFramePredictor`, whose predictions are one number per row. `CrossValidateRepeated` does not take this
  kind of plan. `CrossValidate` for two labels has an overload without options. With it, an F# function that gives no
  type for its plan, data or target still infers the ones for two labels. If the call also passes options, a split key or
  a cancellation token, F# 11 needs the type of the plan or the target. The type of the data does not help, because both
  methods take the same one. The fitted type saves to
  [a format of its own](saved-files.md#the-fields-of-a-frame-predictor).
* **Saved files.** A model alone and a pipeline have [a format of their
  own](saved-files.md#the-fields-of-a-classifier-for-several-classes). It holds the classes in order and names the rule
  for ties. A pipeline for documents has [another format](saved-files.md#the-fields-of-a-text-classifier-for-several-classes)
  with the same classes and rule. The formats for two labels did not change.

### Numerical choices that change the answer

Standardization learns each training column's mean and **population** standard deviation. The scaler and mean
regressor use compensated arithmetic to preserve small variations around a large offset. For example, an equal mix
of 10¹² and 10¹² + 1 centers at 10¹² + 0.5 and standardizes to −1 and 1. A saved transform keeps the rounding remainder
of the mean and uses scale one for a constant feature. The standardizer rejects missing values and infinities. For a
data frame, `ImputeMean()` or `ImputeMedian()` fills missing values before scaling. Both use the observed training
values and reject an all-missing column.

With intercept `b` and transformed features `Z`, minimize `||y − b − Zw||² + λ||w||²`. Use a finite positive `λ` for
ridge. By default the intercept is unpenalized, so it absorbs constant training columns. Omit those columns from the
solve and return zero for their slopes in the original feature order. If all columns are constant, predict the training
target mean. Otherwise, shift large offsets in the features and responses for the provisional QR solve. Apply the shifts
only to observations. Each slope penalty row has a zero intercept entry and a zero response.

Exactly proportional varying columns share one effect. Write the columns in a group as `sⱼ x` and let
`S = Σsⱼ²`. For an aggregate slope `w` on `x`, column `j` gets slope `sⱼ w/S`, which minimizes the
squared norm. For example, `x` and `2x` receive slopes `w/5` and `2w/5`. The test for proportionality
compares cross products exactly, because a rounded ratio can merge distinct features.

With `penalizeIntercept: true`, combine the intercept and constant columns into one effect. For
`c = (1, constant feature values)` and `D = cᵀc`, the coefficients of minimum squared norm giving a constant effect `b`
are `bc/D`. Fit this effect with penalty `λb²/D` and recover each coefficient for prediction. Equal constant columns
then receive identical slopes. If there are no varying columns, the coefficient vector is `c Σy / (nD + λ)`.

Write `W = n` and `D = 1` for an unpenalized intercept, or `W = nD + λ` when penalized. Eliminating the
intercept gives cross terms `C(x,z) = W Σxz − D (Σx)(Σz)`. If every `C(x,y)` vanishes, the varying slopes
are zero and the intercept is `Σy / W`.

With row weights `v`, the cross terms are `C(x,z) = W Σvxz − D (Σvx)(Σvz)`, with `W = Σv` or `W = DΣv + λ`. The
provisional QR solution uses rows times `√v`. The sums stay exact, so ridge can refine a weighted fit too. Rounding the
rows adds an error that grows with the square of the condition number, so a weighted fit of fewer than 32 groups is
refined from an estimated condition number of 2¹⁰. Least squares has no such refinement. In a trial with 200 random
problems of 12 rows and 3 features, its relative error stayed near 10⁻¹² for weights with ratios up to 10²⁴. It came
close to 10⁻³ at 10⁴⁰, and some designs then counted as rank-deficient.

**Refinement.** The QR solution is provisional. Ridge recomputes slopes from exact sums and products when a group's
effect is small next to the responses, when large terms cancel in the intercept, on a training row or in a new query,
when the scaled QR factor has an estimated condition number of at least 2²⁶ (2¹⁰ for a small weighted fit), or when a
value is near the limits of the double range. It refines an affected group together with every group coupled to it
through nonzero cross terms. Blocks of fewer than 32 groups use fraction-free elimination. Wider blocks first try a
scaled Cholesky solve with an exact residual bound, because the exact integers grow with the block. Until every block is
solved exactly, a model with `p` varying groups keeps O(p²) sums and products. It never keeps training rows. The
comments in [RidgeRefinement](../learning/src/Axiotypic.MachineLearning/RidgeRefinement.cs),
[RidgeNormalEquations](../learning/src/Axiotypic.MachineLearning/RidgeNormalEquations.cs) and
[RidgeCoefficients](../learning/src/Axiotypic.MachineLearning/RidgeCoefficients.cs) give the tests and error bounds.

Use `Regressors.OrdinaryLeastSquares()` for an unpenalized fit. It requires full column rank. For a
[minimum-norm solution](../numerics/Least-squares.md#minimum-norm-solutions), call `LeastSquares.SolveMinimumNorm`
directly with the full design, including any intercept column.

For wide problems, check the memory needed by the augmented matrix in dense ridge regression.
`Regressors.SparseRidge` solves the ridge problem by iteration, with a positive slope penalty and no intercept penalty.

**Lasso and elastic net.** With a penalty `λ` and a ratio `ρ` from 0 to 1, minimize
`½||y − b − Zw||² + λ[ρ||w||₁ + (1 − ρ)/2 ||w||²]`. The intercept has no penalty. With `ρ = 0` this is half the ridge
loss, so `λ` gives the same fit as in ridge. scikit-learn divides the squared residuals by the number of rows `n`, so its
penalty is `λ / n`. We keep the sum, as in ridge and logistic regression. `λ` then counts for less in each row as rows are
added. For example, a search with five folds refits the winner to 5/4 as many rows as it compared.

* **Stopping rule.** The fit reports a bound on its error, as sparse ridge does. The bound covers the root mean square
  difference from the exact training predictions, relative to the standard deviation of the targets. It comes from a
  lower limit on the loss (a dual problem), so it holds for dependent columns and for a ratio of 1. The comments in
  [ElasticNetSolver](../learning/src/Axiotypic.MachineLearning/ElasticNetSolver.cs) derive it. The default tolerance is
  10⁻⁶. With a ratio of 1, rounding can keep the bound near 10⁻⁸, because it is the square root of a sum with an error
  near 10⁻¹⁶. The error grows if large slopes offset each other. So a lasso with a tiny penalty on columns that are almost
  equal can miss the default tolerance. So can a lasso whose penalty is below about 10⁻¹¹ times the product of two norms,
  of a centered column and of the centered targets. A fit that misses its tolerance throws an exception. In a search, the
  message names the setting. The fit looks at the bound after every iteration and stops at the first that is low enough.
  So a larger iteration limit does not make a fit fail.
* **Constant columns.** They get a slope of zero, as in ridge.
* **Ties.** If columns depend on each other, a lasso can have many best fits. They share the training predictions and the
  loss but not the slopes. The fit returns one of them and makes no random choices. With a ratio below 1 the best fit is
  unique.
* **Method.** Coordinate descent finds the zeros and the signs, and conjugate gradients solve for the other slopes. With
  coordinate descent alone, nearly equal columns can need many thousands of passes. If the columns that take part in a
  round all leave it with a slope of zero, the next round lets in fewer. Each column is centered and scaled for the
  calculation only, and its penalty changes to match.
* **Memory.** With at most 500 columns, and no more columns than rows, the fit keeps the products of the `p` columns, which
  take `p²` numbers, and the residuals. Otherwise it keeps a centered copy of the features. The
  [study](../learning/benchmarks/Elastic-net.md) measures time, memory and held-out error against ridge.

**Logistic regression.** With targets of 0 and 1, weights `aᵢ` (one by default) and log odds `ηᵢ = b + zᵢ·w`, minimize
`Σ aᵢ [log(1 + exp(ηᵢ)) − yᵢ ηᵢ] + (λ/2)||w||²`. The intercept has no penalty. The half follows scikit-learn. It makes
`λ` mean the same as in ridge for errors with a variance of one, because half the ridge loss is then the negative log
likelihood plus the same penalty. The fit is iterative, and it reports a bound on its error instead of the size of the
last step. Let `g` be the gradient for the slopes at the best intercept for them. The weighted root mean square
difference from the exact training probabilities is at most `||g|| / (4√(λ Σ aᵢ))`. The comments in
[LogisticSolver](../learning/src/Axiotypic.MachineLearning/LogisticSolver.cs) prove it. The bound stays the same if a feature
changes its unit and its penalty changes to match. It relies on the penalty alone, so it is of no use for a feature
whose penalty is very weak on its own scale. Such a fit throws an exception.

The solver centers and scales each column, because L-BFGS takes far fewer steps then. Neither changes the probabilities
of the exact fit. Two rules keep that fast and sparse:

* **Centers.** Subtracting a mean from a sparse column would fill in its zeros. The solver multiplies by the stored
  values and then subtracts the part that belongs to the means. That costs digits if the values are far from zero and
  close together, as in a column of years. So the solver subtracts the mean first if it is more than two standard
  deviations from zero. More than 4/5 of the rows then have a value, and the matrix grows by less than a quarter.
* **Scales.** Only the `n / 2` columns that vary most get a scale of their own. The others share one. The rows determine
  at most `n` slopes, and the penalty alone determines the rest. Scales that differ would make L-BFGS find those one by
  one. In a [test](../learning/test/Axiotypic.MachineLearning.Tests/SparseLogisticTests.cs) with 60 rows and 300 columns,
  sharing takes 133 iterations instead of 2,797. If rounding stops such a fit too early, the solver goes on with a scale
  for each column.

**Logistic regression for several classes.** With `K` classes, scores `sᵢₖ = bₖ + zᵢ·wₖ` and the class `yᵢ` of each row,
minimize `Σᵢ [log(Σₖ exp(sᵢₖ)) − sᵢ,yᵢ] + (λ/2) Σₖ ||wₖ||²`. The loss is a sum, the penalty covers the slopes of every class
and the intercepts have none, as in scikit-learn. These choices follow:

* **Constraint.** Adding a constant to every score of a row changes no probability. The penalty then makes the slopes of
  each feature add up to zero over the classes. Nothing determines the sum of the intercepts, so the model sets it to
  zero. A reference class would make the penalty, and so the fit, depend on which class it is.
* **Two classes.** The slopes are `w/2` and `−w/2`, whose squares add up to half of `w²`. So this is binary logistic
  regression with half the penalty.
* **Error bound.** Let `g` be the gradient for all slopes at the best intercepts for them. For each row, take half the
  sum of the absolute differences from the exact probabilities. The root mean square of that over the rows is at most
  `||g|| / (4√(λn))`.
* **Search.** L-BFGS searches the slopes alone. Each step finds the best intercepts by Newton's method. On random
  problems with rare classes, searching for both together took more iterations.
* **Sparse features.** The columns get the centers and scales of the sparse fit for two labels above. Each step of the
  search multiplies the features by slopes and their transpose by residuals, and reads only the stored entries.
* **Scales.** The second derivatives for a class grow with its number of rows, so each class has its own scale for each
  column. In a [test](../learning/test/Axiotypic.MachineLearning.Tests/MultinomialLogisticClassifierTests.cs) with ten
  classes, the rarest with two of the 200 rows, that takes 141 iterations instead of 604. Subtracting the mean over the
  classes from the slopes keeps the constraint during the search.
* **Prediction.** Only the differences between the scores of a row affect its probabilities. Rounding can spoil them if
  large terms cancel, as with a column of years. If the gap between the two largest scores may have lost about half its
  digits, or a score is not finite, the model works out the differences from exact products and sums.

The comments in [MultinomialLogisticSolver](../learning/src/Axiotypic.MachineLearning/MultinomialLogisticSolver.cs) give
the reasons in full.

Mean absolute error and root mean squared error near the overflow limit are recomputed from the original
operands with exact sums.

### Principal components

Let `C` be the `n` by `p` training matrix minus its column means, and take its thin SVD, `C = UΣVᵀ`. The axes are the
first rows of `Vᵀ`, and the variance along axis `k` is `σₖ²/n`. The divisor is `n`, so the variances of standardized
columns add up to the number of columns that vary. The SVD avoids the covariance matrix `CᵀC/n`, whose rounding hides
variances below about 10⁻¹⁶ of the largest.

* **Centers.** Keep the rounding remainder of each mean, as standardization does. Subtract both parts from training rows
  and new rows.
* **Limits.** The centered rows add up to zero, so at most `min(p, n − 1)` directions have any variance. Reject a larger
  count.
* **Rank.** Count the singular values above `max(n, p) × 2⁻⁵² × σ₁`, the default of `SvdFactorization`. Reject a count
  above the rank. Any direction at right angles to the others would fit as well as the next one, so rounding would
  choose the axis. Do not return fewer components than the caller asked for, because the next step expects that number of
  columns.
* **Signs.** Make the largest entry of each axis positive. Entries within a relative 10⁻⁸ of the largest count as tied,
  and the first of them decides. Without that rule, rounding could flip an axis such as `(1, −1)/√2`.
* **Ties.** If components have equal variances, only the space that they span is determined. Reconstructions are the same
  for every valid choice of axes only if the fit keeps all of them. A fit does not report a tie that `count` splits.
* **Canceling terms.** Add the products for a component or a reconstructed value in up to three ways. Keep the plain sum
  if it is more than 2⁻²⁶ of the sum of the magnitudes, as least squares does. Otherwise start again from the original
  values, the means and their remainders. Use a compensated sum if its error bound is below 2⁻²⁶ of the result, and an
  exact sum if not. The compensated sum avoids slow exact sums for columns that agree to many digits, where every row
  cancels.
* **Range.** Reject a kept variance that is not a normal double. If a step overflows, use the exact sum of the original
  values. Do not rescale the row, because that can round its small values to zero. Throw only if the result does not
  fit.

The fit has no row weights and does not scale the new columns to equal variance. The decomposition takes no cancellation
token, so a fit checks its token before and after it.

`ProjectionPipeline.Start(transform).Then(clusterer)` fits the components and then [k-means](#k-means) to the projected
rows. It is a type of its own, because `Pipeline` takes a `Standardizer` and ends in a model that predicts a number. A
second overload of `Pipeline.Start` would also stop F# from finding the type of an argument that has none declared. The
training rows go through the same transform as new rows, so a training row keeps its cluster when it returns as a new
one. The plan does not scale the columns first. Until it can, a caller with columns in different units standardizes both
the training rows and the new ones.

## Named data

The [data frame design](data-frames.md#fit-a-recipe-on-training-rows) shows how to combine these rules in C# and F#.
The [implementation plan](data-frames-plan.md#stage-3-fit-and-reuse-a-model) covers validation and saved recipes.

Use `Series<T>` and `IReadOnlyDataFrame` as column sources. Bind predictors, response and optional metadata by
unique ordinal name and exact type, even if a frame allows duplicate names. Keep the input schema distinct from
the encoded feature layout and coefficient order. The first adapter rejects the target, split keys and weights
as predictors. Any future option to reuse a split key must explain when it is available at prediction time.

A reusable **recipe** binds a fresh `DesignMatrixBuilder` to training rows. The builder can learn centers at
registration time, so split first. Apply fitted preparation steps to each new frame before calling the schema's
`TransformInto`. Give the intercept to one component only. For example, ridge fits its own intercept, so leave
it out of the design matrix. Keep offsets separate.

Preserve the scaling policy of the step that owns the transformation. For a MachineLearning scaler,
request unscaled continuous columns from Modeling. For a recipe that specifies Modeling's
scaling, apply the fitted design schema directly. Reject two scaling requests for the same column.

| Owner | Spread | Constant column |
| --- | --- | --- |
| MachineLearning `Standardize` | Population standard deviation (divisor n) | Center and store scale one. New values are measured from the training constant. |
| MachineLearning.Modeling `ScaleByRange` | Maximum minus minimum | As for `Standardize` |
| MachineLearning.Modeling `ScaleByInterquartileRange` | Upper minus lower quartile, interpolated with `QuantileMethod.Linear` | As for `Standardize`. If the values differ but the quartiles are equal, reject the column. |
| Modeling `Scale.SampleStandardDeviation` | Sample standard deviation (divisor n − 1) | Reject a zero or undefined divisor. Report the column and training fold. |

Check both paths with `[0, 2]` (scales 1 and √2), `[3, 3]` and a single training row.
Persist the choice and learned values with the model. Never switch policies to recover a failed fold.

Retain declared category keys, order, equality and unused levels. Learn undeclared vocabularies from training rows
alone. Treat missing, unseen and reference levels distinctly. Default to an error on unseen keys. An explicit unknown
bucket must be present in the fitted schema. Reordering input columns should preserve scores. Replacing a key comparer
or changing an input type should fail. A portable model must reject a comparer it cannot serialize faithfully.

## Evaluation and search

```csharp
var options = new FitOptions { Seed = 42 };
var folds = Splits.KFold(folds: 3);
var scores = new ValidationScores(ValidationScore.RootMeanSquaredError) { KeepModels = true };
var report = Validation.CrossValidate(scores, plan, x, y, folds, options);
var outOfFold = report.Predictions;
```

`CrossValidate` keeps no models unless the request sets `ValidationScores.KeepModels`. `FoldModels` is then a read-only
list of the models that made the predictions. It follows fold number, regardless of which worker finished first. For a
held-out row `i`, use `FoldModels[FoldAssignments[i]]`. Skip rows with assignment −1. A holdout has one model.
`CrossValidateWithModels` is the same for a call with a delegate or no measure. It takes a regressor with dense or sparse
features, and `FrameValidation` has one for ridge regression. Plans for documents and classifiers use `KeepModels`.
Keep the whole fitted pipeline so the model uses the same training means and scales when it predicts again.

1. A [split](#divide-the-rows) such as `KFold` says which rows to hold out. Validation uses the run seed to split row
   indices once. Apply each selection to every aligned input. Keep stable row IDs. Reuse the same splits across
   candidates. Keep groups intact and use [forward splits](#test-on-later-time-points) where time order matters.
2. Fit the whole pipeline on the training partition. Use held-out data only for scoring.
   Generate cross-fitted encodings for target-dependent preprocessing. Reserve inner validation
   for early stopping, calibration, threshold selection and search.
3. Return per-fold scores and predictions restored to source order. A failed fold ends the run with its exception.
   For ordinary K-fold, each row is held out once. A row that no fold holds out has the assignment −1 and the prediction
   NaN. Only training scores include it. For repeated or rolling splits include the split ID. Report pooled RMSE from
   squared errors separately from the average fold RMSE. Specify undefined cases such as R² for constant targets.
4. Search over typed candidate plans with an explicit optimization direction and rule for ties. Refit the selected
   plan on all development rows. Use an untouched test set or nested validation for a performance estimate. Never score
   a silently reduced set of successful folds. Use [`SelectBest`](#compare-plans) to fit a model and
   [`EvaluateSelection`](#test-the-selection-procedure) to estimate how well the search predicts new rows.
   [Generate settings](#search-a-grid-or-sample-settings) from a grid or choose a trial limit before sampling.

A decisive leakage test holds out `1000` from `[0, 2, 1000]`. The training scaler must have mean 1
and scale 1. Changing the held-out value must leave both and the fitted coefficients unchanged.
Repeat with a held-out-only category, duplicate column names, a missing target and a permuted row map.

### Compare plans

`SelectBest` takes a list of plans, and returns the best one fitted to all rows.
[The README](../learning/src/Axiotypic.MachineLearning/README.md#compare-plans-and-keep-the-best) shows it in both languages.

| Choice | Rule | Reason |
| --- | --- | --- |
| Candidates | List the plans or build one from each setting. Use `TextRegressionPipeline<TModel>` for documents or a plan interface such as `IRegressor<TModel>` for numerical features. | Penalties need no special support, and the model keeps its type. F# has no conversion from a list of one type to a list of its interface, so F# callers give the list a type. |
| Folds | Draw them once, from the run seed. | Two plans with different folds differ by chance as well. |
| Direction | The caller specifies the direction for a delegate. A named measure includes it. | A `RegressionMetric` returns a number without saying whether smaller or larger is better. |
| Compared score | A delegate defaults to the pooled score. A named measure specifies its own rule. Both allow the mean of the fold scores. | Some metrics, such as the area under the ROC curve, compare rows with each other, and pooling mixes rows from different models. |
| Equal scores | The first plan in the list wins. | The caller can put the simplest plan first. |
| Failures | Stop at the first plan that fails or has a primary test score of NaN, and name the plan and the fold. | Leaving a plan or a fold out would change what is compared. |
| Labels | Every classifier must have the same positive and negative label. With several classes, every plan must declare the same classes in the same order. | The metric gets 1 for the positive label, or a matrix with a column per class. Other labels or another order would answer another question. |
| Memory | Keep the scores of every plan, but the predictions of the best one only. | A long list of plans and many rows would need a lot of memory. |

### Search a grid or sample settings

Suppose you want to compare three ridge penalties. For each penalty, try leaving the intercept out of the penalty
and then including it. Use `x` and `y` from [the first fit](#the-same-fit-in-both-languages). The three folds each
test on one row.

```csharp
var grid = SearchSpace.Grid<double>([0.1, 1, 10])
    .Cross([false, true], (penalty, penalize) => (penalty, penalize));
var scores = new ValidationScores(ValidationScore.MeanAbsoluteError);
var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = 4 };
var search = Validation.SelectBest(scores, grid, s => Regressors.Ridge(s.penalty, s.penalize),
    x, y, Splits.KFold(3), options);
var chosen = search.Settings[search.Result.BestIndex];
var model = search.Result.Model;
```

```fsharp
let penalties = SearchSpace.Grid [ 0.1; 1.; 10. ]
let grid = penalties.Cross([ false; true ], fun penalty penalize -> penalty, penalize)
let ridge (p, b) = Regressors.Ridge(p, b) :> IRegressor<RidgeRegressionModel>
let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 4)
let search = Validation.SelectBest(scores, grid, ridge, x, y, Splits.KFold 3, options)
let chosen = search.Settings[search.Result.BestIndex]
let winner = search.Result.Model
```

`Cross` varies the new values fastest. Positions 0 and 1 use 0.1, positions 2 and 3 use 1, and positions 4 and 5
use 10. Each pair starts with `false`. Add another `Cross` for another setting. Each list must have at least one
value. The grid copies the lists and checks that the product fits in `Array.MaxLength` before it forms any pairs.
Use immutable settings. The copies and the report keep references to objects.

Choose how many settings to try before you see the test scores.

| Call | Candidates |
| --- | --- |
| `grid` | All six in order, including any repeated values in the lists. |
| `grid.Sample(3)` | Three positions drawn uniformly without replacement. Equal settings at different positions can both appear. A limit above six gives all six in random order. |
| `SearchSpace.Sample(12, sampler)` | Twelve calls to your function, each with its own random stream. Draws can repeat and each counts toward the limit. |

For example, draw integer penalties from 1 through 10 with replacement and always penalize the intercept.
Import `Axiotypic.Numerics.RandomNumbers` for the random source.

```csharp
var draws = SearchSpace.Sample(12, random => random.NextInt32(1, 11));
var estimate = Validation.EvaluateSelection(scores, draws, p => Regressors.Ridge(p, penalizeIntercept: true),
    x, y, Splits.KFold(3), _ => Splits.KFold(2), options);
var error = estimate.Result.Outer.PooledScore;
```

```fsharp
open Axiotypic.Numerics.RandomNumbers

let draws = SearchSpace.Sample(12, fun random -> random.NextInt32(1, 11))
let makePlan p = Regressors.Ridge(float p, penalizeIntercept = true) :> IRegressor<RidgeRegressionModel>
let inner _ = Splits.KFold 2 :> ValidationSplit
let estimate = Validation.EvaluateSelection(scores, draws, makePlan, x, y, Splits.KFold 3, inner, options)
let error = estimate.Result.Outer.PooledScore
```

Both sampling methods need a positive limit. A custom sampler must fit its draws in one array. Use only the
supplied random source. Keep the settings and the plan factory independent of the data. To replay the draws
without fitting, call `draws.Draw(estimate.Seed)`. The [random streams](machine-learning-execution.md#random-streams)
keep earlier draws and partitions fixed if you increase the limit.

Both methods accept a grid or a sample with `ValidationScores` for dense and sparse regression, binary
classification and text regression. They compare and refit plans just as they would for an explicit list.

In `SelectBest`, `Settings[i]` describes `Result.Scores[i]`. In `EvaluateSelection`, every outer fold uses the same
list. Each `Result.Selections[f].BestIndex` points into it. The inner folds use only the outer training rows to
choose a plan. Only predictions on rows left out of the search contribute to the test estimate above.

The grid and sampler reject null values and nonfinite floating-point values. The factory checks limits specific
to the plan, such as a positive ridge penalty. A failed draw identifies its position. A failed fit names the
position, settings and fold. Error messages can include settings, so keep secrets out of them.

### Selection on documents

Pass the [original documents](../learning/src/Axiotypic.MachineLearning/README.md#choose-a-text-pipeline) in source
order. Each fit counts how many training documents contain each word, applies the plan's minimum and learns any word
weights or scales from the resulting sparse counts. Only then can it count known words in the test documents. An empty
vocabulary stops the search and identifies the candidate and fold.

`SelectBest` returns a `PlanSelection<FittedTextPipeline<TModel>>`. Its `Model` learns a new vocabulary from all
supplied documents. With `ValidationScores.KeepModels`, the winner's fold models each keep their own vocabulary.
In `EvaluateSelection`, the retained models are the outer refits. Each knows only the words of its outer training
documents. Saving any of these pipelines records its own word list, any fitted scales and the fitted regressor.

The scoring, seed and tie rules match sparse regression. Use `WeightUse.ScoreOnly` for scoring weights.
The word counter counts documents once each, so a request for fitting weights fails before any fit.

For a binary classifier on documents, [choose the plan and its threshold together](#choose-and-test-a-decision-threshold).

### Score the same predictions several ways

Pass [`ValidationScores`](../learning/src/Axiotypic.MachineLearning/README.md#score-the-same-predictions-several-ways)
as the first argument to `CrossValidate`, `SelectBest` or `EvaluateSelection`. This leaves calls with a delegate or
default fit options unambiguous. Only [a two-label classifier of documents comes before its
scores](#where-the-scores-go). Each `ValidationScore` names its input, direction and comparison rule. One primary measure
governs all candidates. In nested validation, each inner search uses that rule. The outer report scores the predictions
from the chosen plans with the same measures.

The runner fits each candidate once per fold. It makes one set of test predictions and builds a ranking only when
a measure needs it. Each fold has its own ranking. Pooled scores use a separate ranking in case the order across
folds differs. The runner combines folds in fold order and pools predictions in source order. It never drops a fold
with an undefined score. Each `MetricScores` reports sample counts and reasons for undefined values. An undefined
secondary score leaves the primary comparison intact. A user metric can signal an undefined value with NaN.
Exceptions still stop the run.

Training scores, timings and fold models are optional. Training sets overlap, so training scores stay separate by
fold. The clocks exclude scoring and training predictions. Fold models follow the returned predictions, so only
the winner's models survive selection. For nested validation, the optional models and times in `Outer` refer to
the outer refits. The inner reports keep scores and any requested times.

### Where the scores go

The position of `ValidationScores` differs between calls. Changing it would break callers, so it stays.

| Call | Position | Reason |
| --- | --- | --- |
| `Validation.CrossValidate` | First | `null` or `new()` after the split keeps its meaning, the fit options. |
| `Validation.CrossValidateRepeated` | After the split, optional | The method has no overload with a delegate, so `null` means the default measure. |
| Both, for a two-label classifier of documents | Second, required | An F# function that passes on a text regressor without a type still gets the regressor. |
| `FrameValidation`, for a classifier | First | The calls match `Validation.CrossValidate`. |
| `FrameValidation.CrossValidateRepeated`, for ridge | After the split, optional | The call matches `Validation.CrossValidateRepeated`. |

**Names in the report.** A call without a measure uses `ValidationScore.RootMeanSquaredError` and lists it in `Metrics`.
A delegate has no name, so `Metrics` is empty and the report says `Score`. This holds even for a built-in function such
as `Metrics.RootMeanSquaredError`, because the library does not guess a name from a delegate.

**Methods on the plan.** We compared these calls with a prototype, `plan.CrossValidate(scores, features, targets, split)`.
It had extension methods for dense, sparse, document and frame plans. Each one passed its arguments to a call above, so
the scores did not change. The order is then the same for every plan, and an editor lists only the methods that fit. We
did not add it, for three reasons:

* It still needs one method for each kind of plan, next to the existing ones.
* F# must know the type of `plan` before it can find a method on it. A function that passes on a plan without a type
  fails with FS0072. `Validation.CrossValidate` can infer a dense regressor if the call has no measure or a delegate. With
  `ValidationScores` first, a plan for dense features needs a type there too.
* It adds a second way to write each call, and the first must stay.

**Ridge regression on a data frame.** `FrameValidation.CrossValidate` takes only a delegate for this plan. An overload
with the scores first would stop some F# functions from compiling: one that passes on a classifier without a type, along
with a typed target and fit options, would match both plans (FS0041). `CrossValidateRepeated` already takes named scores.
With `Splits.Repeat(split, 1)` it uses the same folds as one ordinary run, if the assignments are fixed or both runs have
the same seed. Each call chooses a new seed by default. To repeat the folds of an existing run, pass
`new FitOptions { Seed = report.Seed }`.

### Weight fits and scores

[`ValidationScores.WithWeights`](../learning/src/Axiotypic.MachineLearning/README.md#choose-a-plan-with-row-weights)
copies the weights in source order and retains all score and reporting options. Before a weighted fit, validation
checks every candidate and identifies the step that cannot use weights. For `ScoreOnly`, no candidate needs a
weighted fitting method. For `FitOnly`, ranking measures use whole rows. When scoring weights are present, even
unit weights let a share divide a row. Custom measures can supply both delegates with `ValidationScore.FromMetrics`.

The split still uses the original rows. In nested validation the inner split numbers the outer training rows from
zero. The inner scores use weights in that same order. Fits select features, labels and fitting weights by source
index. This also applies to the outer refit. The final fit in `SelectBest` uses all development rows and any fitting
weights. A training fold with zero total fitting weight fails before fitting. A test fold with zero total scoring
weight has undefined scores. It cannot be dropped from a comparison.

### Test the selection procedure

[`EvaluateSelection`](../learning/src/Axiotypic.MachineLearning/README.md#test-the-selection-procedure) takes the same
candidate lists, metric and comparison rules as `SelectBest`. It takes two split arguments. The outer split sets aside
test rows. The inner split function runs once per outer fold. It receives a read-only list of the remaining source
indices in order. Use these indices to select group or class labels. The returned split indexes only that list.

Each search compares the candidates on the same inner folds, fits the winner to the outer training rows and predicts
the outer test rows once. Every fit includes all pipeline steps. For a tree plan with early stopping, supply a holdout
for the original rows. Each fit selects its own group labels, classes or fixed assignments before it divides its rows.
If a split becomes impossible, the run fails. It never drops a group or substitutes a different split.

`NestedValidationResult.Outer` gives the usual `CrossValidationResult` in source order. To compare a fixed baseline,
pass `Splits.FromAssignments(result.Outer.FoldAssignments)` to `CrossValidate`. Each entry in `Selections` gives the
test indices, seed, winning plan index and inner scores for one outer fold. Different folds can choose different plans.
By default the result keeps no models. Run `SelectBest` on all development rows to choose and fit a model for use.

### Test a search by permuting outcomes

[`TestPermutedOutcomes`](../learning/src/Axiotypic.MachineLearning/README.md#test-whether-a-search-beats-chance) asks how
often a procedure scores at least as well after outcomes exchange places. The caller passes a score with its
direction, the outcomes, a rule for which outcomes can exchange places, and the procedure as a function.

```csharp
var test = Validation.TestPermutedOutcomes(score, y, OutcomeExchange.BetweenGroups(child), (outcomes, run, token) =>
{
    var split = Splits.StratifiedGroupKFold(4, child, outcomes);
    var choice = Validation.SelectBest(new ValidationScores(score), plans, x, outcomes, split, run, token);
    return choice.Scores[choice.BestIndex].PooledScore;
}, permutations: 999, options: new FitOptions { Seed = 42 });
```

```fsharp
open System.Threading

// Each child has two visits and one outcome. Shuffle the outcomes between children.
let child = [| 0..15 |] |> Array.map (fun i -> i % 8)
let x = column [| 7.; 2.; 5.; 4.; 8.; 1.; 6.; 3.; 6.; 3.; 4.; 5.; 9.; 2.; 7.; 1. |]
let y = child |> Array.map (fun i -> if i % 2 = 0 then 1. else 0.)
let score = ValidationScore.BrierScore
let plans: IBinaryClassifier<_> list = [ for p in [ 0.1; 1.; 10. ] -> Classifiers.Logistic p ]

let search (outcomes: double[]) (run: FitOptions) (token: CancellationToken) =
    let split = Splits.StratifiedGroupKFold(4, child, outcomes)
    let choice = Validation.SelectBest(ValidationScores score, plans, x, outcomes, split, run, token)
    choice.Scores[choice.BestIndex].PooledScore

let test =
    Validation.TestPermutedOutcomes(
        score, y, OutcomeExchange.BetweenGroups child, search,
        permutations = 999, options = FitOptions(Seed = 42UL))
```

A function covers a fixed plan, a list or a space of plans, nested validation and a threshold search, for every kind of
feature. The test cannot look inside it. If the function uses a split or a feature that was built from the original
outcomes, the p-value is wrong and nothing reports it.

| Part | Rule |
| --- | --- |
| Hypothesis | Every order that the exchange rule allows is equally likely. The study design has to justify it: independent rows, or independent groups with one outcome each. |
| Refused designs | A group with more than one outcome, a group in two blocks, an outcome that is not finite, or no outcome that can move |
| Repeated for each permutation | Everything in the function: transforms, fits, the choice of a plan or a threshold, and splits that use the outcomes |
| The same for each permutation | Features, groups, weights, the seed, the settings drawn from a search space, and splits that ignore the outcomes |
| Tail | Scores at least as favorable in the direction of the score. Ties follow the [rule in Statistics](../numerics/Statistical-resampling.md#permutation-tests). An infinite score is the best or the worst. |
| Exact test | If all orders fit the budget, each runs once. For `b` of `B` as favorable, the p-value is `b / B`. The original order is number 0 and reuses the observed score. |
| Random draws | Otherwise draw `B` orders with replacement. The p-value is `(b + 1) / (B + 1)`. |
| Failure | A permutation that throws or scores `NaN` stays in `B`. The report gives its number and error. The p-value is `NaN`, with bounds for no failure and for every failure counting as favorable. |
| Failure on the original outcomes | Stops the test with an exception |

As in `PermutationTest.Pairings`, orders that give equal outcomes to the same rows count separately. That does not change
an exact p-value, but binary outcomes use up the budget sooner. Eight children have 40,320 orders and, with four
diagnoses, only 70 distinct results.

The p-value does not estimate the error on new data. It measures evidence against the hypothesis, which depends on the
number of rows as well as on the error. The observed score of a search is also too good, because it is the best of
several. Each permutation picks its best score in the same way, so the comparison is fair even though the score is not.
Use [nested validation](#test-the-selection-procedure) for the error.

### Divide the rows

`CrossValidate` takes any `ValidationSplit`. `KFoldSplit` derives from it and promises that every row is held out once.
A holdout and a split from your own folds can leave rows out. The five published
`CrossValidate` overloads for `KFoldSplit` forward to the ones for `ValidationSplit` so compiled callers keep working.
Their lower priority lets F# infer `ValidationSplit` in a function such as `let validate split = ...`, so the same
function accepts a holdout. A split keeps codes for each row and discards labels that could identify a person.

| Split | Rule | Reason |
| --- | --- | --- |
| By group | Give out the largest groups first, each to the fold with the fewest rows. Shuffle only to decide between groups of one size. | Folds stay near the same size even if the groups do not. |
| By class | List the rows of one class after those of another, then deal them to the folds in turn. | The counts of each class differ by at most one between folds, and so do the sizes of the folds. |
| Holdout | Round the share to the nearest row. By class, round for each class. Keep at least one row on each side. | A class cannot be missing from the training rows or from the score. |
| Holdout by group | Take groups in random order when they bring the count closer to the unrounded target. Keep a group for training. If none fits, take one of the smallest. Swap sides if that gets closer. | A small group chosen first can leave a better match on the other side. |
| By group and class | [Keep whole groups together](#keep-groups-together-while-balancing-classes) and aim to hold out the same fraction of each class. | Visits from the same person must stay on one side even if the outcome is rare. |

Number the labels in the order in which they first appear. Strings, integers and ordered categories that match in the
same rows then give the same folds. All kinds draw from the one split stream of the run, in the order that
[FoldAssignment](../learning/src/Axiotypic.MachineLearning/FoldAssignment.cs) gives. A change to that order would change
the folds that a seed gives.

### Keep groups together while balancing classes

To test on new people, give each visit a person identifier and a class label. A person's visits can have different
classes. Both rules reject missing labels and return a `StratifiedGroupSplit`. Use `Draw` to check the
counts before a fit. In a nested search, `ForRows` selects both sets of labels from the outer training rows and
numbers them again in that order.

```csharp
var outer = Splits.StratifiedGroupKFold(3, people, classes);
var inner = Splits.StratifiedGroupHoldout(1.0 / 3, people, classes);
var first = outer.Draw(42).Folds[0];
var result = Validation.EvaluateSelection(plans, x, y, outer, inner.ForRows,
    Metrics.RootMeanSquaredError, BestScore.Smallest, options: new FitOptions { Seed = 42 });
```

```fsharp
let people = [| 0; 0; 1; 1; 2; 2; 3; 3; 4; 4; 5; 5 |]
let classes = [| 0; 1; 0; 1; 0; 1; 0; 1; 0; 1; 0; 1 |]
let x = column [| 1. .. 12. |]
let y = [| 2.; 4.; 3.; 6.; 5.; 8.; 7.; 10.; 9.; 12.; 11.; 14. |]
let plans: IRegressor<_> list = [ Regressors.Ridge 1.; Regressors.Ridge 10. ]
let outer = Splits.StratifiedGroupKFold(3, people, classes)
let inner = Splits.StratifiedGroupHoldout(1. / 3., people, classes)
let first = (outer.Draw 42UL).Folds[0]
let result =
    Validation.EvaluateSelection(
        plans, x, y, outer, (fun rows -> inner.ForRows rows :> ValidationSplit),
        RegressionMetric(fun actual predicted -> Metrics.RootMeanSquaredError(actual, predicted)),
        BestScore.Smallest, options = FitOptions(Seed = 42UL))
```

In the F# example, `people` keeps each pair of visits together. The splitter balances the two visit classes,
while the model predicts the numerical target `y`. Each outer fold tests on two people. The inner rule receives
only the other four people's rows, so their data alone determine the chosen penalty.

Each fold reports the number of groups and rows on each side. `TrainingClassCounts` and `TestClassCounts` list row
counts in order of first appearance of each class in the input to this split. A zero means that side has no rows of
the class. Weights do not change the counts. `FoldAssignments` gives each row's test fold, starting at zero.
In a holdout, training rows have assignment -1.

For each group, find the largest fraction of any class it contains. A person with three of the four events accounts
for at least 75% of one class. Visit groups with the largest fractions first, then larger groups. The run seed breaks
remaining ties. With `shuffle` off, ties follow the order in which groups first appear.

The target for each class is one divided by the number of folds, or the requested holdout share. The rule adds up
the squared differences between each class's actual test fraction and its target. This gives a rare class as much
weight as a common one. The rule can miss an exact balance even when one exists.

Scores within the estimated rounding error count as ties. A holdout still takes a group for any gain that
brings one class closer to its target, makes none worse and leaves all classes in training.

* For K-fold, put the group in the fold that would remove the fewest classes from training. Then prefer the smallest
  increase in the sum of squares, fewer test rows and finally the lower fold number. With two folds and two classes,
  each fold may hold a different class. If adding the last group to either fold would remove that fold's class
  from training, put the last group alone in one fold and all earlier groups in the other.
* For a holdout, take a group only if it reduces that sum and leaves every class in training. If none qualifies,
  take the single group that removes the fewest classes from training. Break ties by the smallest sum, then visit order.

Suppose three people have five, three and two visits. All five visits from the first person are events and the
others are not. In three folds, fold 0 holds out all five events. A binary classifier then reports fold 0 and the
missing class before fitting. A half holdout takes the three visits from the second person. Both classes remain in
training, but the test rows have no events. Neither rule splits a person's visits to improve the balance.

### Repeat validation or choose both sides of a split

Use `Validation.CrossValidateRepeated` when a row can have several predictions, or when some rows must stay
out of both training and testing. It accepts dense and sparse plans for regression or binary classification
and regression pipelines for documents. Ordinary `CrossValidate` still returns at most one prediction per row.

For two draws of three folds on 12 rows, each row has two predictions from six fits. Replacing `Splits.KFold(3)`
with `Splits.Holdout(0.25)` tests three rows per draw. Some rows may have no prediction and others may have two.

```csharp
var runs = Splits.Repeat(Splits.KFold(3), 2);
var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = 3 };
var report = Validation.CrossValidateRepeated(plan, x, y, runs, options: options);
var second = report.Repetitions[1];
var firstTest = second.Splits[0].TestRows;
var score = second.Metrics[0].FoldScores[0];
```

```fsharp
let x = column [| 1. .. 12. |]
let y = [| 2.; 4.; 3.; 6.; 5.; 8.; 7.; 10.; 9.; 12.; 11.; 14. |]
let plan = Regressors.Ridge 1.
let runs = Splits.Repeat(Splits.KFold(3), 2)
let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 3)
let report = Validation.CrossValidateRepeated(plan, x, y, runs, options = options)
let second = report.Repetitions[1]
let firstTest = second.Splits[0].TestRows
let score = second.Metrics[0].FoldScores[0]
```

To specify both sides, give the source row count and the indices to use on each side. Here a mean regressor
trains on rows 0 and 1 and predicts row 3. Rows 2 and 4 contribute to neither the fit nor the score.

```csharp
var rows = Splits.FromRows([new RowSplit(5, [0, 1], [3])]);
var scores = new ValidationScores(ValidationScore.MeanAbsoluteError);
var result = Validation.CrossValidateRepeated(Regressors.Mean(), x, y, rows, scores);
```

```fsharp
let x = column [| 1. .. 5. |]
let y = [| 2.; 4.; 30.; 7.; 50. |]
let rows = Splits.FromRows [ RowSplit(5, [ 0; 1 ], [ 3 ]) ]
let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
let result = Validation.CrossValidateRepeated(Regressors.Mean(), x, y, rows, scores)
let error = result.MeanPooledScore // Predict (2 + 4) / 2 = 3. The absolute error is |7 - 3| = 4.
```

`RowSplit` copies the indices in the supplied order. Each side must have at least one row. An index must be in
range and can occur only once within a split. `FromRows` copies the list of splits. The usual data checks apply
to the whole source. Each fit selects only its training rows, including their targets and fitting weights.
Each score uses the scoring weights for the rows it measures.

* `Predictions` lists every value in repetition, split and test row order. The zero-based keys are `Repetition`,
  `Split` and `Row`. For a classifier, `Value` is the probability of the positive label. `TestCounts` gives the
  number of predictions per source row, including zero for untested rows.
* Each repetition records the seed shared by its splits. Use `TrainingRows.Count` and `TestRows.Count` on
  a split for the two sample sizes. Its index also selects its scores, optional model and timings. The default
  measure is root mean squared error. Pass [named scores](#score-the-same-predictions-several-ways) for other measures.
* Within a repetition, the pooled score uses one prediction per tested row in source order. If several explicit
  splits test the same row, the pooled score uses their mean prediction and counts the row's weight once.
  Each split's own score uses its original predictions.
* `MeanPooledScore` averages the primary pooled scores across repetitions. `MeanFoldScore` averages the primary
  split scores within each repetition, then averages those means. Each mean gives its inputs equal weight.
  An undefined score makes its mean undefined. Reusing a row does not add an independent observation.

See [random streams](machine-learning-execution.md#random-streams) for the seeds and worker limit.

### Draw validation and learning curves

A validation curve shows how error changes with one setting. A learning curve shows how error changes as a
fixed plan gets more training data. Both fit the whole pipeline at each point and keep the test rows fixed
within each split. Neither chooses a winner or refits on all rows.

Keep the final test rows aside. Use only the development features `x` and targets `y` below. First vary the
ridge penalty, then fix it at 1 and vary the fraction of each training set. The examples collect coordinates
for the first split. Use the same split index for the rows, training scores, held-out scores and optional times.

```csharp
var splits = Splits.Repeat(Splits.KFold(3), 1);
var scores = new ValidationScores(ValidationScore.MeanAbsoluteError);
var options = new FitOptions { Seed = 42 };
var penalties = SearchSpace.Grid<double>([0.1, 1, 10]);
var validation = Validation.ValidationCurve(scores, penalties, p => Regressors.Ridge(p), x, y, splits, options);
var learning = Validation.LearningCurve(scores, [0.25, 0.5, 1], Regressors.Ridge(1), x, y, splits, options);
var coordinates = learning.Points.Select(point =>
{
    var draw = point.Repetitions[0];
    var metric = draw.Metrics[0];
    return (rows: draw.Splits[0].TrainingRows.Count,
        training: metric.TrainingScores[0].Value, test: metric.FoldScores[0].Value);
}).ToArray();
```

```fsharp
let x = column [| 1. .. 12. |]
let y = [| 2.; 4.; 3.; 6.; 5.; 8.; 7.; 10.; 9.; 12.; 11.; 14. |]
let splits = Splits.Repeat(Splits.KFold 3, 1)
let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
let options = FitOptions(Seed = 42UL)
let penalties = SearchSpace.Grid [ 0.1; 1.; 10. ]
let ridge p = Regressors.Ridge p :> IRegressor<RidgeRegressionModel>
let validation = Validation.ValidationCurve(scores, penalties, ridge, x, y, splits, options)
let learning = Validation.LearningCurve(scores, [ 0.25; 0.5; 1. ], ridge 1., x, y, splits, options)
let coordinates =
    learning.Points
    |> Seq.map (fun point ->
        let draw = point.Repetitions[0]
        let metric = draw.Metrics[0]
        draw.Splits[0].TrainingRows.Count, metric.TrainingScores[0].Value, metric.FoldScores[0].Value)
    |> Seq.toArray
```

Plot the row count horizontally and error vertically, with a line each for training and test error. For the
validation curve, use `validation.Points` and plot `point.Setting` horizontally. Settings follow the
[search space](#search-a-grid-or-sample-settings) order. Use separate lines or panels for each split.
Overlapping training sets make the scores dependent. Treat an undefined score as a gap and inspect
`UndefinedReason`. MachineLearning has no dependency on Plot.

For a learning curve, `Setting` is the requested fraction. Supply strictly increasing fractions above 0 and at
most 1. Round up within each split. Two fractions can give the same subset. The report keeps both points.

| Split | Unit and order |
| --- | --- |
| Ordinary or explicit rows | Take a seeded sample of the training rows without replacement. Fit in the original training order. |
| Grouped, including stratified groups | Sample whole training groups. A fraction of the groups can give a different fraction of the rows. |
| [Forward](#test-on-later-time-points) | Count distinct times. End at the same time as the full training window and extend backward. Keep tied rows together and preserve the gap. |

Each larger set includes every row from the smaller sets. Rows outside the full training set never enter a fit.
Reusing drawn splits with `Splits.FromRows` keeps their groups and times. A new `RowSplit` made from indices alone
counts each row separately. Check `TrainingGroupCount` and `TestGroupCount` on each split for actual unit counts.

The [subset order](machine-learning-execution.md#random-streams) is independent of the targets. Stratification
applies to the original folds. A smaller subset may lack a class. A binary fit needs both classes and a weighted
fit needs positive weight for each required class. An unusable training subset stops the curve without a redraw.

Both curves always include training scores. Set `ValidationScores.IncludeTimings` to record fit and held-out
prediction times, or `KeepModels` to inspect each fitted transform. All measures use the same predictions.
If you choose the penalty from a curve, the held-out rows influenced that choice. Estimate its performance on
the untouched test rows or use [nested validation](#test-the-selection-procedure) to test the whole procedure.

### Compare plans on repeated splits

Use `SelectBestRepeated` to choose a plan and fit it to all development rows. To estimate how well this procedure
predicts new observations, use `EvaluateSelectionRepeated`. Each outer split holds its test rows out of both the choice
and the refit. Both methods take the same kinds of plans and scores as `CrossValidateRepeated`. Either level can use
`Splits.Repeat`, `Splits.FromRows` or [`Splits.Forward`](#test-on-later-time-points).

Here each search compares two ridge penalties on two draws of two folds. The outer evaluation runs six
such searches. The separate call to `SelectBestRepeated` chooses a penalty for the model to use.

```csharp
RidgeRegressor[] plans = [Regressors.Ridge(1), Regressors.Ridge(50)];
var scores = new ValidationScores(ValidationScore.MeanAbsoluteError);
var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = 3 };
var outer = Splits.Repeat(Splits.KFold(3), 2);
var inner = Splits.Repeat(Splits.KFold(2), 2);
var estimate = Validation.EvaluateSelectionRepeated(plans, x, y, outer, _ => inner, scores, options);
var error = estimate.Outer.MeanPooledScore;
var choice = Validation.SelectBestRepeated(plans, x, y, inner, scores, options);
var model = choice.Model;
```

```fsharp
let x = column [| 1. .. 12. |]
let y = [| 2.; 4.; 3.; 6.; 5.; 8.; 7.; 10.; 9.; 12.; 11.; 14. |]
let plans: IRegressor<RidgeRegressionModel>[] = [| Regressors.Ridge 1.; Regressors.Ridge 50. |]
let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
let options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 3)
let outer = Splits.Repeat(Splits.KFold(3), 2)
let inner = Splits.Repeat(Splits.KFold(2), 2)
let estimate = Validation.EvaluateSelectionRepeated(plans, x, y, outer, (fun _ -> inner), scores, options)
let error = estimate.Outer.MeanPooledScore
let choice = Validation.SelectBestRepeated(plans, x, y, inner, scores, options)
let model = choice.Model
```

Each candidate uses the same draws and fit seeds. The primary measure compares either the mean of the pooled
scores or the mean of the split averages. Each repetition has equal weight, even if grouped holdouts differ
in size. `choice.Scores[i].ComparedValue` gives the value for candidate `i`. The first candidate wins a tie.
An undefined primary test or pooled score stops the comparison. An undefined secondary or outer score stays
in the report. `choice.Best` keeps the winner's validation predictions and any requested split models.
The final fit uses all supplied rows, including any omitted from individual splits.

The inner builder runs once per outer split. It receives the source indices of just the training rows in their supplied
order. For example, with training rows `[6, 1, 4, 2]`, inner indices `[2, 0]` select source rows 4 and 6. Fits and
scores use the corresponding weights. To keep groups intact and balance classes as in the [grouped
example](#keep-groups-together-while-balancing-classes), use `rows => Splits.Repeat(rule.ForRows(rows), 2)` with a
`StratifiedGroupSplit`. In F# use `fun rows -> Splits.Repeat(rule.ForRows(rows), 2)`.

`estimate.Selections` lists choices in outer repetition then split order. For a choice `s`, look up the
rows in `estimate.Outer.Repetitions[s.Repetition].Splits[s.Split]`. Its `Scores` give the inner results by
candidate and repetition. Only the outer refits can be retained. To replay the inner draws, rebuild the
sequence from the training indices and pass `s.Seed` to its `Draw` method.

### Test on later time points

Suppose you must predict next month's sales before this month's sales are known. Leave a gap of one month between the
last month used for training and the month you predict. `Splits.KFold(3, shuffle: false)` still trains on every other
fold. If it tests on April through June, the fit can use July. `Splits.Forward` uses only the history before the gap.

Supply one time per row, in the same order as the features and targets. Times must never go backward. Use immutable
values such as dates or period numbers. Missing and nonfinite times are invalid. Use the same time for all rows that
become available together. A comparison of zero keeps them together, even at the edge of a gap. All sizes count
**distinct observed times**. If January and March are consecutive in the data, a step of one moves from January to
March. Use only features that were available when you would have made the prediction.

Here `x` and `y` have ten rows. Each test covers two time points and starts two points after the previous test.

```csharp
var times = Enumerable.Range(0, 10).ToArray();
var forward = Splits.Forward(times, initialTrainingSize: 4, testSize: 2, step: 2, gap: 1);
var report = Validation.CrossValidateRepeated(plan, x, y, forward);
var window = forward.Window(1);
var rows = report.Repetitions[0].Splits[1];
```

```fsharp
let times = [| 0..9 |]
let x = column (Array.map float times)
let y = [| 10.; 12.; 11.; 14.; 15.; 13.; 16.; 17.; 19.; 18. |]
let plan = Regressors.Ridge 1.
let forward = Splits.Forward(times, initialTrainingSize = 4, testSize = 2, step = 2, gap = 1)
let report = Validation.CrossValidateRepeated(plan, x, y, forward)
let window = forward.Window 1
let rows = report.Repetitions[0].Splits[1]
```

| Split | Growing training rows | Fixed training rows | Gap | Test rows |
| --- | --- | --- | --- | --- |
| 0 | 0 through 3 | 0 through 3 | 4 | 5 and 6 |
| 1 | 0 through 5 | 2 through 5 | 6 | 7 and 8 |

Training grows by default. Set `growing` to `false` to keep the most recent four time points. The last
test would have only row 9, so the sequence skips it. If even the first test cannot fit, the call fails.
The initial size, test size and step must be positive. The gap defaults to zero and cannot be negative.

`TrainingStart`, `TrainingEnd`, `TestStart` and `TestEnd` give the inclusive times. `TrainingRows` and `TestRows` give
the source indices. A step of one here would put row 6 in two tests. Both predictions appear in `report.Predictions`
with different split indices. The [pooled score](#repeat-validation-or-choose-both-sides-of-a-split) uses their mean.

To [test the selection procedure](#compare-plans-on-repeated-splits), build each inner sequence from the
times of the outer training rows alone. With the same ten rows, the first inner fit uses rows 0 and 1,
skips row 2 and predicts row 3. Even the last inner test must finish before the outer gap.

```csharp
var estimate = Validation.EvaluateSelectionRepeated(plans, x, y, forward, training =>
    Splits.Forward(training.Select(i => times[i]).ToArray(), 2, 1, 1, gap: 1));
```

```fsharp
let plans: IRegressor<_> list = [ Regressors.Ridge 1.; Regressors.Ridge 50. ]
let estimate =
    Validation.EvaluateSelectionRepeated(
        plans, x, y, forward,
        (fun training ->
            let history = training |> Seq.map (fun i -> times[i]) |> Seq.toArray
            Splits.Forward(history, 2, 1, 1, gap = 1) :> SplitSequence))
```

[Backtesting](../numerics/src/Axiotypic.Statistics.Forecasting/README.md#test-a-method-on-past-data) moves the end
of the training history in the same way. Use Forecasting for errors by forecast horizon, totals over several
periods or prediction interval coverage.

### Score yes-or-no predictions

[The metrics](../learning/src/Axiotypic.MachineLearning/README.md#score-yes-or-no-predictions) take spans of numbers and
can score the output of any program. `BrierScore`, `LogLoss`, `AreaUnderRocCurve`, `AveragePrecision` and `Rank` expect
1 where the event happened and 0 where it did not. Each has a form for the original labels, such as
`Metrics.BrierScoreFromLabels(targets, probabilities, model.LabelRule)`. Give `CrossValidate` and
[decision tables](#score-a-fixed-decision-rule) the original labels too. `CrossValidate` encodes them, so a metric that
you pass to it gets 1 and 0 and must not encode them again.

| Choice | Rule | Reason |
| --- | --- | --- |
| Labels | Doubles, 0 or 1. Any other value is an error that names the row. | The metrics that return one number then fit `RegressionMetric`, so `CrossValidate` can use them. |
| Original labels | Separate names that end in `FromLabels`, with the rule third and any weights last. | If 0 is the event, the original labels pass the check for 0 or 1 and give a wrong score. An overload with a rule would differ from the weighted one only in the type of its third argument. |
| Sorting | `Metrics.Rank` sorts once and returns a `ScoreRanking`. The areas, curves, first rows and groups all come from it. | A report needs several of these for the same scores, and sorting takes most of the time. |
| Equal scores | They form one threshold. A cut among them counts each place as the positive share of the tied rows, and reports how many rows are tied. | The order of the rows cannot change a result. A rule that favors one order would make a model with few different scores look better or worse than it is. |
| Area under the ROC curve | Count pairs of rows with integers, and divide once. | No rounding builds up, however many rows there are. |
| Average precision | Add precision times the increase in recall. Do not join the points with straight lines. | [Straight lines between the points are too optimistic](https://doi.org/10.1145/1143844.1143874). |
| Log loss | Return infinity if an outcome with probability 0 happened. | Moving the probability would hide the fault, and the size of the loss would depend on how far it moved. `double.LogP1` rounds 1 + x first and is wrong in the fifth digit at 10⁻¹², so the loss uses the function in Numerics. |
| Shares and calibration groups | Without weights, `TopShare` rounds to whole rows and `Divide` gives the first groups any extra rows. With weights, both cut by total weight, even for weights of 1. Leave out rows of weight 0. | Rescaling all weights must preserve precision and recall. Use `Top(count)` for a fixed number of rows. |

### Score a fixed decision rule

`Metrics.DecisionsFromLabels` and `Metrics.DecisionsFromProbabilities` return the same
[table of counts and costs](../learning/src/Axiotypic.MachineLearning/README.md#count-decisions-and-their-costs) when the
labels follow the rule. Separate names distinguish a probability of 1 from the label 1. For example, when 0 is
the positive label, a probability of 1 means the model is certain the event occurred.

Each cell keeps a row count and a sum of weights. A zero weight leaves the count intact. The sums stay separate
so a large weight in one class cannot erase a small weight in the other. Rates and mean costs divide before
rounding the totals to doubles. A zero denominator gives `NaN`. F1 uses the counts directly, so it is zero when
the rule misses every event and never raises an alarm.

In validation, a decision score uses the same probabilities as log loss. The positive and negative labels must
match the classifier's labels. The score can specify its own threshold and tie rule. Each set of predictions
needs only one table per distinct rule. Training, test and pooled scores use separate tables. A primary
decision score compares pooled predictions and follows the usual rules for undefined scores.

### Choose and test a decision threshold

Suppose a miss costs four units and a false alarm costs one. For labels `[0, 0, 1, 1]` and held-out probabilities
`[0.1, 0.4, 0.35, 0.8]`, a threshold of 0.5 misses one event. Counting ties as positive at 0.35 catches both events
and raises one false alarm. The cost falls from four to one.

Use `ThresholdSearch.Find` if you already have held-out probabilities. Give it the original labels, including when
zero means the event. To fit a classifier, pass a plan or a typed list of plans to `Validation.SelectThreshold`.
Each plan uses the same split. The search pools its held-out probabilities, sorts them once and moves all rows
with the same probability together. Trying another cutoff needs no new fit.

The objective supplies the labels and `TieIsPositive`. The search replaces its threshold. It tries the following
rules in order, skipping an exact duplicate at either endpoint.

| Threshold | Decision |
| --- | --- |
| 1 with ties negative | Flag nobody, even at probability 1. |
| Each distinct probability of positive scoring weight, highest first | Flag rows above the threshold. Include equal probabilities if `TieIsPositive` is true. |
| 0 with ties positive | Flag everybody, even at probability 0. |

The first best score wins within a plan, then the first plan with the best score wins. An undefined score appears
as `NaN` and cannot win. The search fails if a plan has no defined score. A score can be defined on the pooled
rows even if it is undefined in one fold. Use `search.WithWeights(weights, WeightUse.ScoreOnly)` to weight the
decisions without changing any fit. `FitOnly` and `FitAndScore` also weight the refit.

For example, given dense features `x` and labels `y` of 0 and 1, use an outer split to estimate the cost on new rows.
Each outer fold chooses its plan and threshold using only its training rows. Then it refits that plan on those rows and
applies the chosen rule to the outer test rows. The features in `next` are for new rows, which have no labels yet.

In C#,

```csharp
var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(), 1, 4));
var plan = Classifiers.Logistic(0.3);
var report = Validation.EvaluateThreshold(plan, x, y, Splits.KFold(5), _ => Splits.KFold(3), search);
var selected = Validation.SelectThreshold(plan, x, y, Splits.KFold(3), search);
double[] probabilities = selected.PredictProbabilities(next);
double[] decisions = selected.PredictLabels(next);
```

In F#,

```fsharp
let x = column [| 1. .. 10. |]
let y = [| 0.; 0.; 1.; 0.; 0.; 1.; 1.; 0.; 1.; 1. |]
let search = ThresholdSearch(ValidationScore.TotalCost(LabelRule(), 1., 4.))
let plan = Classifiers.Logistic 0.3
let inner _ = Splits.KFold(3, shuffle = false) :> ValidationSplit
let outer = Splits.KFold(5, shuffle = false)
let report = Validation.EvaluateThreshold(plan, x, y, outer, inner, search)
let selected = Validation.SelectThreshold(plan, x, y, Splits.KFold(3, shuffle = false), search)
let next = column [| 1.5; 3.5 |]
let probabilities = selected.PredictProbabilities next // about 0.151 and 0.296
let decisions = selected.PredictLabels next // 0 and 1
```

`report.Outer.Predictions` gives the probabilities and `report.Decisions` the labels in source order. Both give
`NaN` for rows used only for training. `report.Selections[i].LabelRule` gives the rule for outer fold `i`.
`report.Outer.PooledScore` scores all the outer decisions together, even when folds chose different thresholds.
In the F# example it is 6, which estimates the cost on ten new rows. The labels that `selected` gives for `x` cost only
4, because the same rows trained the classifier and chose its threshold.

`report.Outer.PositiveLabel` and `report.Outer.NegativeLabel` identify the event. The outer report has these two labels
instead of a `LabelRule`, because a rule would also give a threshold that the folds may not share. The refitted
selection has one chosen rule, so read its labels from `selected.LabelRule.PositiveLabel` and
`selected.LabelRule.NegativeLabel`. After `SelectBestRepeated`, both labels are on `Best`.

The separate call to `SelectThreshold` refits the winner on all development rows. Inspect each plan's cutoffs
and scores in `selected.Scores[i].Thresholds.Points`. Call `selected.PredictProbabilities`, `selected.PredictLabels`
and [`selected.Save`](saved-files.md#the-fields-of-a-classifier) on the selection. The labels and the saved file use the
chosen rule. Use `selected.ProbabilityModel` to inspect the fitted model. It gives the same probabilities but keeps the
plan's original rule.

`SelectThreshold` and `EvaluateThreshold` also take
[original documents](../learning/src/Axiotypic.MachineLearning/README.md#choose-a-text-classifier-and-its-threshold)
with one `TextClassificationPipeline<TModel>` or a list of them. Every inner fit and outer refit learns its words and
scales from its own training documents. Call `PredictProbabilities` and `PredictLabels` with documents, and
[`Save`](saved-files.md#the-fields-of-a-text-classifier), on the selection. The labels and the saved file use the chosen
rule. A file from the probability model's own `Save` holds the plan's original rule.

For documents, the outer report keeps no fitted models. To see the words behind outer fold `i`, repeat its search with
`SelectThreshold`. Let `train` hold the source indices of its training rows, in source order. Pass the documents and
labels of those rows, the same plans, the split `innerSplit(train)` and a `FitOptions.Seed` of
`report.Selections[i].Seed`. The result has the same rule and the same fitted pipeline as that fold.

If the search has weights, it holds one for each source row. Give the repeated search only the weights of `train`, in
the same order. In C#, pass `search.WithWeights(train.Select(row => weights[row]).ToArray(), WeightUse.ScoreOnly)`. In
F#, pass `search.WithWeights(train |> Array.map (fun row -> weights[row]), WeightUse.ScoreOnly)`.

For named columns, pass a list of plans to `FrameValidation.SelectThreshold` or `FrameValidation.EvaluateThreshold`.
Every inner and outer fit learns its fill values, scales and category levels from its own training rows. The search,
its order and its tie rules are the same. The nested result also keeps each fold's fitted classifier in
`ProbabilityModels`. These classifiers keep the original rule of their plan, and `Selections[i].LabelRule` gives the
chosen one. The [frame example][frame-threshold] compares two penalties in C# and F#.

[frame-threshold]: ../learning/src/Axiotypic.MachineLearning.Modeling/README.md#choose-a-penalty-and-a-decision-threshold

## Extending the first pipeline

Each addition needs something that ridge does not.

| Addition | Implementation choice | Test that matters |
| --- | --- | --- |
| Binary logistic regression | Reuse the [statistical fitter](../site/guides/regression/fit-logistic-regression.qmd) for unpenalized inference. For penalized prediction, `Classifiers.Logistic` minimizes [log loss plus a penalty](#numerical-choices-that-change-the-answer) with L-BFGS. | Reference gradients and fixed scores, complete separation, extreme logits, reversed class order and threshold ties |
| Multiclass classification | Build on the [declared class axis](#classifiers-for-several-classes). `Classifiers.MultinomialLogistic` minimizes the [softmax loss plus a penalty](#numerical-choices-that-change-the-answer). `Classifiers.OneVersusRest` fits a classifier for two labels once for each class. | Reordering the classes moves only the columns. A training fold that lacks a class fails before the first fit. Reference fits, extreme scores and rare classes. |
| Neighbors and k-means | Block `Distances.Cross`. Retain a bounded top-k set per query or just the closest center. Snapshot neighbor training rows. Use seeded k-means++ starts and specify empty-cluster recovery. | Ties, duplicate points, schedule-independent restarts and comparison of inertia and assignments up to label permutation |
| [Regression trees](#regression-trees) | Compare splits using totals for bins. Store nodes in flat arrays so prediction needs no allocation per row. | Hand-computed split, missing values, constant features, minimum leaf size and identical trees with one and eight workers |
| Forests | Give each tree independent random streams for sampling rows and features. | For each row, compute its out-of-bag score using only trees that trained without it |
| PCA | `Transforms.PrincipalComponents` [centers the training rows and takes a thin SVD](#principal-components). A `ProjectionPipeline` fits them before k-means, and [one file](saved-files.md#the-fields-of-clusters) keeps both. Next, add a scaler before them and a step before a regressor that each fold fits. | Compare reconstruction and projection matrices to tolerate sign changes and rotations in repeated singular subspaces |
| Sparse text | [Word counts](../learning/src/Axiotypic.MachineLearning/README.md#turn-documents-into-word-counts) learn their words, and any adjacent pairs and [word weights](../learning/src/Axiotypic.MachineLearning/README.md#weight-words-by-how-rare-they-are), from the training documents of each fold. A fixed number of hashed columns waits for a caller whose pairs need too much memory. In a [trial](https://github.com/axiotypic/axiotypic-dotnet/issues/1500#issuecomment-8223170496), hashing used as much memory to fit as pairs did, with a higher log loss. Scale sparse rows without implicit centering. | Unknown words, repeated tokens, empty documents and equality with a small dense reference |

### Regression trees

Fit the [first tree](machine-learning-plan.md#boosted-trees) using only the training rows in each fold. Group each
numeric column into at most 255 bins. At each node, use the counts and target sums in the bins to find the cut that
reduces squared error the most. Break ties by column order, then by the lowest cut.

Set `AcceptsMissingFeatures` on both the regressor and the fitted model. Keep missing values in their own bin.
For each cut, try sending that bin to each side and keep the better choice for prediction. If no training value
was missing at that node for the chosen column, send a missing value to the side with more training rows.

For example, a two-leaf tree with `x = [1, 2, 3, 4]` and `y = [0, 0, 10, 10]` splits between 2 and 3. Add two rows
with missing `x` and target 10. The tree should now predict 10 for a missing `x`. Change both targets to 0 and fit
again. The prediction should change to 0.

Boosted trees use the same splits. With one tree of two leaves and a learning rate of 1, the first four rows above
must give these predictions:

| Loss | Penalty | For targets of 0 | For targets of 10 |
| --- | --- | ---: | ---: |
| Squared | None | 0 | 10 |
| Squared | Second penalty of 2 | 2.5 | 7.5 |
| Squared | First penalty of 2 | 1 | 9 |
| Huber, threshold 1 | None | 4 | 6 |
| Absolute | None | 0 | 10 |

`TreeClassifiers.BoostedTrees` lowers the log loss instead. Give the same four rows the labels 0, 0, 1 and 1. The start
is 0, the log odds of one half. The same split must then give these results:

| Second penalty | Log odds for label 0 | Log odds for label 1 | Probability for label 0 | Probability for label 1 |
| ---: | ---: | ---: | ---: | ---: |
| None | -2 | 2 | 0.119203 | 0.880797 |
| 1 | -0.666667 | 0.666667 | 0.339244 | 0.660756 |

### K-means

[`Clusterers.KMeans`](../learning/src/Axiotypic.MachineLearning/README.md#divide-rows-into-clusters) is not an
`IRegressor` or a classifier, because it has no targets. `Fit(rows)` returns a `KMeansModel`, and `Assign(rows)` gives
zero-based cluster numbers as `int[]`. These rules decide each result:

* **Ties.** Calculate the squared distances in double precision and compare the results. If several are equal, the lowest
  center number wins. Rounding can therefore decide between centers that are equally close. The [saved
  file](saved-files.md#the-fields-of-clusters) fixes the order of the additions.
* **Iterations.** One iteration assigns every row and then checks whether to stop. It stops if no row changed its
  cluster, or if the sum fell by no more than `tolerance` times the previous sum. Otherwise each center moves to the mean
  of its rows. The reported sum therefore always belongs to the reported centers.
* **Starts.** Each start draws its first centers from its own [random stream](machine-learning-execution.md#random-streams).
  Leave out a start that reaches `maxIterations`. The smallest sum wins, then the earliest start. If every start reaches
  the limit, throw.
* **Empty clusters.** Move the center to the training row that is farthest from its own center, and take the first of
  several. Rows that are closer to the new center move with it, and the rule for ties applies. Repeat until every cluster
  has a row. An iteration that moves a center this way is never the last. If all rows already sit on centers, there are
  fewer different rows than clusters, so reject the features.
* **Workers.** The numbers of rows, columns and clusters alone fix the blocks and the order of every sum. The worker
  limit cannot change a bit of the result.

For example, start `[0, 2, 8, 10]` from the centers 0 and 10. The centers must become 1 and 9 with a sum of 4, and a new
row at 5 must get cluster 0. Start again from 0, 10 and 100. No row is closest to 100. The rows 2 and 8 are equally far
from their centers, so 100 moves to 2, and the fit ends with the centers 0, 9 and 2 and a sum of 2.

[One file](saved-files.md#the-fields-of-clusters) holds the centers in order, alone or after
[principal components](#principal-components). A loaded model uses the same rule for ties.

The default tolerance is 10⁻⁵. On rows without groups, five starts took 165 to 467 iterations without a tolerance and 60
to 128 with this one, for sums 0.01% to 0.2% larger. The [measurements](../learning/benchmarks/KMeans.md) also show that
the memory for distances does not grow with the rows or the clusters.

## F# as a release criterion

The [F# package consumer](../learning/test/PackageConsumers/Pipelines.FSharp.Tests/Program.fs) calls
`Axiotypic.MachineLearning` directly. The [proposed companion](machine-learning-execution.md#dependency-direction)
`Axiotypic.MachineLearning.FSharp` has no separate package or namespace to open. A local function can take the
data last so that a caller can use the F# pipe operator. Here `IRegressionModel` lets the same function predict
with a fitted pipeline or a single fitted regressor. Use the imports and `column` helper from
[the first fit](#the-same-fit-in-both-languages).

```fsharp
let predict (model: IRegressionModel) (rows: Tensor<float>) = model.Predict rows

let x = column [| -1.; 0.; 1. |]
let y = [| 1.; 4.; 4. |]
let model = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge 3.).Fit(x, y)
let predictions = column [| 0.; 2. |] |> predict model // [| 3.; 4.5 |]
```

`Predict` allocates an array for the results. To reuse storage, pass one output element per row to
`PredictInto`. The following function creates a view of the input without copying its values. The `&` passes
that view by reference. Keep the view local to the call and store the tensor or array if you need the data later.

```fsharp
let predictInto (model: IRegressionModel) (output: float[]) (rows: Tensor<float>) =
    let view = rows.AsReadOnlyTensorSpan()
    model.PredictInto(&view, Span<float>(output))

let output = Array.zeroCreate<float> 2
column [| 0.; 2. |] |> predictInto model output // Writes 3 and 4.5
```

Use separate input and output storage. The [numerical reference](machine-learning-reference.fsx) also shows
how to pass a tensor view to a solver.

When adding overloads, check the [F# tests](../learning/test/Axiotypic.MachineLearning.FSharp.Tests) for
`float32` and `float` inference, named arguments and cancellation. Keep named methods for operators and ordinary
array and tensor entry points. Compile examples against packages and check that the
[C# consumer](../learning/test/PackageConsumers/Pipelines.Tests) still works without a dependency on `FSharp.Core`.
Test exchanging custom estimators and fitted predictors between languages, invalid schemas and composition
with Gaussian processes.

For a future companion, build a separate consumer and keep the core usable directly. Follow the
[F# component guidelines](https://learn.microsoft.com/en-us/dotnet/fsharp/style-guide/component-design-guidelines)
and the [Values companion](../values/src/Axiotypic.Values.FSharp/README.md) when adding functions over existing
types. Test a custom neural step if that extension becomes available. Introduce computation expressions only
when they simplify a demonstrated workflow.

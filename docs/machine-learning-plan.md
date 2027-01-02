# A plan for machine learning in Axiotypic

The [MachineLearning family](../learning/src/Axiotypic.MachineLearning/README.md) provides managed .NET training and
prediction on CPUs. It covers standardization, mean and ordinary least squares regression, dense and sparse ridge and
logistic regression, word counts from text, validation, model selection and exact Gaussian process (GP) regression. The
[C#](../learning/test/Axiotypic.MachineLearning.Tests) and
[F#](../learning/test/Axiotypic.MachineLearning.FSharp.Tests/LearningTests.fs) tests exercise the APIs. A fitted
pipeline can be [saved and loaded](../learning/src/Axiotypic.MachineLearning/README.md#save-and-load-a-pipeline). GP
regression, [SHAP explanations](../learning/src/Axiotypic.MachineLearning.Explainability/README.md),
[named features](../learning/src/Axiotypic.MachineLearning.Modeling/README.md), [explanations across posterior
draws](../learning/src/Axiotypic.MachineLearning.Bayesian/README.md) and [SHAP
figures](../learning/src/Axiotypic.MachineLearning.Explainability.Plot/README.md) have packages of their own. Trees and
the ML.NET and ONNX adapters are in the repository without a package. Fitting GP parameters is future work.

Build neural training on the [shared derivative checks](machine-learning-execution.md#sharing-derivatives).
Reserve a separate milestone for a trainable multilayer network. Making a general graph compiler a
prerequisite for every estimator would delay the most useful early releases.

| Read next | Decision |
| --- | --- |
| [API and model lifecycle](machine-learning-api.md) | What C# and F# callers write, how a fit owns its data and how to avoid leakage |
| [Model selection and evaluation](#model-selection-and-evaluation) | How to choose a model and test the choice on new data |
| [CPU execution and integration](machine-learning-execution.md) | What to optimize, how to share derivatives and how ML.NET and ONNX fit |
| [Gaussian processes](gaussian-processes.md) | How to go from exact regression to Bayesian curves and scalable approximations |
| [Explaining predictions with SHAP](shap-plan.md) | How much each input contributes to a prediction and how uncertain that contribution is |
| [Feature priorities](#feature-priorities) | Which parts of the reference libraries to implement first |
| [Parallel workstreams](#parallel-workstreams) | Which changes can start now and what must be agreed first |

## A check we can run today

Fit `x = [−1, 0, 1]`, `y = [1, 4, 4]` and predict at 2. The [F# reference](machine-learning-reference.fsx) uses
the existing tensor reductions, pivoted QR, Cholesky and dot products. It checks the arithmetic
independently of the MachineLearning API.

| Model | Expected result | What a discrepancy would reveal |
| --- | --- | --- |
| Ordinary least squares with intercept | Mean 6 | Wrong feature order or intercept |
| Standardize with population scale √(2/3), minimize sum of squared residuals plus 3 times squared standardized slope | Mean 4.5 | Sample scaling, averaging the loss or penalizing the intercept |
| Raw predictors, unit penalty on both intercept and slope | Mean 17/4 | Wrong penalty mask or scale |
| Zero-mean GP with `k(a,b) = 1 + ab` and unit noise variance | Mean 17/4, latent variance 19/12, new observation variance 31/12 | Wrong covariance, solve or noise handling |

The last two cases also give the posterior mean under independent standard normal coefficient
priors and unit observation variance. This makes a useful shared test for the Bayesian migration.
Only the GP and Bayesian calculations in this comparison supply posterior variances.
The script also checks [a two-point GP](gaussian-processes.md#a-two-point-check) with correlated predictions.

```shell
dotnet build Axiotypic.slnx --configuration Release
dotnet fsi --warnaserror+ --exec docs/machine-learning-reference.fsx
```

The [full CI build](../.github/workflows/build.yml) runs the same script against the Release
test output. A family build can omit Numerics, so the script runs only for the full solution.

## What to build on

Check the modeling APIs again before adding project references.

| State | Available work | Consequence for MachineLearning |
| --- | --- | --- |
| In this tree | Series, frames, ordered categories, NA values, [tensor reductions](../numerics/Tensor-reductions.md), random streams, distributions, tests, simple regression, distances and hierarchical clustering | Use frames at the boundary, tensors for computation and Philox for repeatable work. Reuse clustering results without promising prediction for new rows. |
| In this tree | [Double precision QR, LU, Cholesky, SVD, symmetric eigenproblems and triangular solves](../numerics/Linear-algebra.md) | Use augmented QR for ridge, Cholesky for GP regression and SVD for PCA. Add reusable numerical operations in Numerics. |
| In this tree | [Least squares and multiple linear regression](../numerics/Least-squares.md) with pivoting, rank checks, inference and [minimum-norm solutions](../numerics/Least-squares.md#minimum-norm-solutions) | Use `LeastSquares` for augmented designs and adapt `MultipleLinearRegression` for unpenalized prediction. |
| In this tree | [L-BFGS, L-BFGS-B and Levenberg–Marquardt](../numerics/Optimization.md), [interpolation and smoothing](../numerics/Interpolation.md) and [resampling](../numerics/Statistical-resampling.md) | Use the optimizers for penalized logistic regression and GP parameters. Coordinate row selection with resampling. Use separate validation rules for splits and bootstrap replicates. |
| In this tree | [Modeling](../numerics/src/Axiotypic.Statistics.Modeling/README.md) builds immutable designs, training schemas, coding, offsets and contrasts. [Regression](../numerics/src/Axiotypic.Statistics.Regression/README.md) owns schema-bound fits and term tests. [Bayesian](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md) has a differentiable scalar log density, NUTS and named posterior draws. | Fit designs inside folds. Keep the Bayesian density API and compare derivatives before sharing internals. The first dense fit requires none of these assemblies. |
| In this tree | [Matrix products, symmetric updates, batched solves and log determinants](../numerics/Linear-algebra.md#matrix-products) | Reuse the same Cholesky factor for log likelihood and batched GP predictions. |
| In this tree | [Sparse matrices](../numerics/Sparse-matrices.md) with products, row selection and column scaling | [Ridge](../learning/src/Axiotypic.MachineLearning/README.md#fit-features-that-are-mostly-zero), [logistic regression](../learning/src/Axiotypic.MachineLearning/README.md#classify-features-that-are-mostly-zero), scaling, cross-validation and [saved files](saved-files.md#the-fields-of-a-sparse-pipeline) accept them. [Word counts](../learning/src/Axiotypic.MachineLearning/README.md#turn-documents-into-word-counts) make them from documents. Do not center the columns. |
| In this tree | [SGD and Adam](../numerics/Optimization.md#stochastic-gradient-updates) | Accumulate one gradient per parameter, then apply one update per mini-batch. |
| In this tree | [Half-squared error and binary and multiclass cross-entropy](../numerics/Optimization.md#batch-losses) | Propagate the score gradients through the design or layer. Use the actual batch size for the mean. |
| Development assembly | [Reverse-mode differentiation](../numerics/src/Axiotypic.Numerics.AutomaticDifferentiation/README.md) | Compile fixed-shape matrix operations and feed the resulting parameter derivatives to SGD or Adam. |

### NetMC migration

The [statistical modeling plan](statistical-modelling-plan.md#netmc-migration) owns the
[NetMC](https://github.com/frankbuckley/netmc) compatibility cases, provenance checks, posterior formats and migration
milestones. MachineLearning uses independently derived reference calculations and has no dependency on NetMC.

Bayesian owns the curve model, priors, posterior files and updates. It uses the same Gaussian process
kernel and basis functions as MachineLearning. The optional MachineLearning bridge exposes predictive
distributions and keeps weights aligned with joint draws. Check [curve predictions](gaussian-processes.md#bayesian-curves)
against the shared covariance functions without requiring a MachineLearning package for migration.

## What to take from other libraries

| Reference | Useful design | Axiotypic decision |
| --- | --- | --- |
| scikit-learn [estimators](https://scikit-learn.org/stable/developers/develop.html), [pipelines and leakage](https://scikit-learn.org/stable/common_pitfalls.html) | A small vocabulary for transformations, prediction and model selection, with conformance checks | Keep `Fit`, `Transform` and `Predict`. Return a fresh fitted value. Search over typed configurations and reuse the same plan in every fold. |
| ML.NET [tasks](https://learn.microsoft.com/en-us/dotnet/machine-learning/resources/tasks), [transforms](https://learn.microsoft.com/en-us/dotnet/machine-learning/resources/transforms) and [estimator contracts](https://github.com/dotnet/machinelearning/blob/main/src/Microsoft.ML.Core/Data/IEstimator.cs) | Explicit input/output schema, lazy row access, estimator to transformer, interoperable scoring columns | Borrow the lifecycle. Keep cursors, column names and package dependencies in an adapter. |
| PyTorch [modules](https://docs.pytorch.org/docs/stable/nn.html), [data loaders](https://docs.pytorch.org/tutorials/beginner/basics/data_tutorial.html), [autograd](https://docs.pytorch.org/docs/stable/notes/autograd.html) and [optimizers](https://docs.pytorch.org/docs/stable/optim.html) | Composable modules, direct training loops, parameter groups and per-operation reverse rules | Give callers a visible step and inspectable state. Start with eager numerical operations and an explicit reusable graph for gradients. Defer recording arbitrary .NET control flow. |
| TensorFlow [functional models](https://www.tensorflow.org/guide/keras/functional_api), [training](https://www.tensorflow.org/guide/keras/training_with_built_in_methods), [datasets](https://www.tensorflow.org/guide/data) and [tracing](https://www.tensorflow.org/guide/function) | Shared layers, branches, batching, convenient fit and custom steps | Let sequential and functional composition build the same plan. Validate shapes up front and allow a variable batch length. Avoid implicit retracing. |
| pytensor-ml [model](https://github.com/pymc-devs/pytensor-ml/blob/main/pytensor_ml/model.py), [parameters](https://github.com/pymc-devs/pytensor-ml/blob/main/pytensor_ml/params.py), [optimizers](https://github.com/pymc-devs/pytensor-ml/tree/main/pytensor_ml/optim) and [PyMC bridge](https://github.com/pymc-devs/pytensor-ml/blob/main/pytensor_ml/pymc.py) | Layers construct expressions. Optimizer and state updates belong to a training step. Inference uses a separate pass. Priors can replace weights. | Split parameters, buffers and step state. Bind priors by validated parameter identity, shape and type. Treat the pre-alpha API as inspiration. |
| Infer.NET [ranges](https://github.com/dotnet/infer/blob/main/src/Tutorials/LearningAGaussianWithRanges.cs), [predictor](https://github.com/dotnet/infer/blob/main/src/Learners/Core/IPredictor.cs), [F# wrapper](https://github.com/dotnet/infer/tree/main/src/FSharpWrapper) and [algorithms](https://github.com/dotnet/infer/tree/main/src/Compiler/Infer/Algorithms) | Named repeated structure, observed data, point and distribution queries, inference choices | Keep dimensions and distributions explicit. Expose small capabilities. Expectation propagation and variational message passing would need factor-specific rules and scheduling, so put them on a separate research track. |
| PTGP [models](https://github.com/pymc-devs/ptgp/tree/main/ptgp/gp), [objectives](https://github.com/pymc-devs/ptgp/blob/main/ptgp/objectives.py) and [fitting](https://github.com/pymc-devs/ptgp/blob/main/ptgp/optim/api.py) | Separate mean, covariance, likelihood, approximation, objective and prediction preparation | Make exact Gaussian regression the reference for approximations. Use direct structured solves in .NET and expose numerical diagnostics. |

## Feature priorities

Use the [scikit-learn catalog](https://scikit-learn.org/stable/user_guide.html) and ML.NET task coverage
as a backlog. Read each row from left to right. The last column needs separate demand and cost estimates.

| Area | First useful capability | Next additions | Longer term or integrate first |
| --- | --- | --- | --- |
| Data and preprocessing | Dense and sparse batches, standardization, [word counts](../learning/src/Axiotypic.MachineLearning/README.md#turn-documents-into-word-counts) with optional [TF-IDF](../learning/src/Axiotypic.MachineLearning/README.md#weight-words-by-how-rare-they-are), and mean or median imputation, range and robust scaling and category coding by [named column](../learning/src/Axiotypic.MachineLearning.Modeling/README.md) | Polynomial and interaction terms | Text hashing, image transforms, large streaming datasets |
| Supervised | Constant baselines, including one for [several classes](machine-learning-api.md#classifiers-for-several-classes), ridge, lasso, elastic net, ordinary least squares, logistic regression for two or more classes, and one-versus-rest classification | Nearest neighbors, naive Bayes, kernel ridge and linear SVM | Nonlinear SVM, discriminant analysis, multilabel and multioutput models |
| Trees and ensembles | [One regression tree](machine-learning-api.md#regression-trees) and [boosted trees](#boosted-trees) for numbers and for two classes, or for more with [one versus rest](../learning/src/Axiotypic.MachineLearning.Trees/README.md#predict-several-classes), all with missing values and categories | Classification with a single tree, boosted trees that fit several classes together, bootstrap forests and out-of-bag estimates | Voting, stacking with out-of-fold features, ranking |
| Unsupervised | Existing hierarchy and cuts, [k-means](machine-learning-api.md#k-means) with k-means++ starts, and [principal components](machine-learning-api.md#principal-components) | Random projection, density clustering and Gaussian mixtures | Manifold methods, novelty detection, semi-supervised models |
| [Model selection and evaluation](#model-selection-and-evaluation) | Grouped, stratified and repeated splits, held-out predictions, regression and binary scores, comparison of typed plans, nested validation, row weights, decision thresholds, permutation tests | Forward splits, grid and random search | MachineLearning and validation curves |
| Model inspection | [SHAP values](shap-plan.md) and [tree importance](../learning/src/Axiotypic.MachineLearning.Trees/README.md#see-which-columns-matter) | Compare fitted models on the same rows | Feature selection, permutation importance, partial dependence, resource-bounded AutoML |
| Probabilistic | Exact GP marginals and joint predictions, [one estimated length scale](gaussian-processes.md#one-length-scale), HSGP migration | Optimization of several kernel parameters, posterior integration, inducing points, predictive log scores | Non-Gaussian and multi-output GPs, approximate inference |
| Neural | Dense layers, activations, logits losses, gradients, SGD and Adam, training checkpoints | Dropout, normalization, embeddings, convolutions, pooling, residual connections | Recurrent networks, attention and transformers, pretrained weights, mixed precision |
| Special tasks | Interoperate with existing ML.NET models and ONNX predictors | Lagged features and rolling evaluation, anomaly scores | Native forecasting, survival, recommendation, vision and language models where justified |

A separate [plan](forecasting-plan.md) covers forecasts of one series over time, and tests of them on past data.

### Boosted trees

[Decision #447](https://github.com/axiotypic/axiotypic-dotnet/issues/447) calls for a separate package,
`Axiotypic.MachineLearning.Trees`. Use managed .NET for training and prediction so both work on Arm64 without a native
LightGBM library. The two implementations can choose different splits and give different predictions. Importing saved
LightGBM models is a separate decision.

Boosting fits many trees in sequence, so the cost of fitting one tree matters. One tree on 2.4 million rows and 48
columns should take at most 1.5 times as long to train as with LightGBM, on the same hardware with the same limits. If
it takes longer, review the design. The [comparison](../learning/benchmarks/Regression-tree.md) gives the times and the
peak memory.

For regression, offer three losses. Squared error and Huber loss start from the mean of the training targets, and
absolute error starts from their median. The caller supplies the Huber threshold, in the units of the targets. A
helper suggests 1.345 × 1.4826 × the median distance from the median. If that distance is 0, it uses 1.345 × the mean
distance from the median and reports that.

For early stopping, the caller chooses the rows to hold out, by group if rows belong together. Score them after each
tree and keep the number of trees with the best score. The first metric decides and the others are recorded. The
held-out rows must never affect a tree that is already fitted, or the bins. Report every score. The [package
guide](../learning/src/Axiotypic.MachineLearning.Trees/README.md#boost-many-trees) shows the calls.

A [test](../learning/test/Axiotypic.MachineLearning.Trees.Tests/BoostedTreesReferenceTests.cs) compares boosting with LightGBM
on made-up data with 54 groups of four rows and some extreme targets. Our mean held-out error over 30 seeds can be at
most 2% above that of LightGBM.

For a [yes-or-no outcome](../learning/src/Axiotypic.MachineLearning.Trees/README.md#predict-a-yes-or-no-outcome), start
from the log odds of the share of positive rows, after any weights, and lower the log loss with each tree. Keep the raw
score, the probability and the label separate. Early stopping watches average precision, log loss or both, and reports
which one ended the fit. The caller can give positive rows more weight. The guide says that the probabilities are then
too high.

A [second test](../learning/test/Axiotypic.MachineLearning.Trees.Tests/ReferenceValues/README.md#boosted-classification-of-a-rare-outcome)
compares this with LightGBM on made-up data with 1 positive row in 1,000. Over 30 seeds, our mean average precision can
be at most 5% below that of LightGBM, and our mean log loss at most 1% above.

A split can send [any set of categories](../learning/src/Axiotypic.MachineLearning.Trees/README.md#split-on-categories)
to one side. Learn the categories from the training rows alone, and treat a new one as missing. A [third
test](../learning/test/Axiotypic.MachineLearning.Trees.Tests/ReferenceValues/README.md#splits-on-categories) compares this
with LightGBM on made-up data with 40 categories. Over 30 seeds, our mean held-out log loss can be at most 1% above that
of LightGBM.

[TreeSHAP](shap-plan.md#trees-and-figures) explains regressions and the log odds of classifiers, with either kind of
split.

For [tens of millions of rows](../learning/src/Axiotypic.MachineLearning.Trees/README.md#train-on-tens-of-millions-of-rows),
take one typed column at a time and keep one byte per value. Every fold reads the same table. The
[comparison](../learning/benchmarks/Large-trees.md) gives the time and peak memory beside those of LightGBM.

## Model selection and evaluation

Suppose we want to predict a child's next reading score. If the child is new, keep all visits by that child together.
If we already know the child and want to predict a later visit, train only on information available before that visit.
The two questions call for different tests even if they use the same data and model.

Use the [scikit-learn guide](https://scikit-learn.org/stable/model_selection.html) to compare the questions a caller
can answer. Keep the [MachineLearning contracts](machine-learning-api.md#evaluation-and-search) for C# and F#. The
[MachineLearning stream](https://github.com/axiotypic/axiotypic-dotnet/issues/36) holds the tasks and their order.

### Test the selection procedure

[`CrossValidate`](../learning/src/Axiotypic.MachineLearning/README.md#validate-a-plan) tests a fixed plan.
[`SelectBest`](../learning/src/Axiotypic.MachineLearning/README.md#compare-plans-and-keep-the-best) compares a list of plans
on the same folds. It fits the winner to all rows supplied. A candidate can win partly by chance, so its score can
overstate how well the choice will work on new data. Even a holdout passed to `SelectBest` helps choose the winner.

If there are enough children, set some aside before the search and test the fitted winner on them once. Otherwise, use
[nested cross-validation][nested]. Divide the children into sets called outer folds. `Validation.EvaluateSelection`
repeats these steps for each outer fold.

1. Set aside the children in that fold. Give the inner split rule only the source indices of the remaining rows.
   Use those indices to keep the visits of each remaining child together in the inner folds too.
2. Compare the candidates on the same inner folds. Learn all transforms afresh inside each fit. Keep choices about
   early stopping, calibration and decision thresholds inside the outer training data.
3. Fit the chosen plan on the outer training rows. Predict reading scores for the children set aside in step 1.
   Compare the errors with those from predicting the mean reading score of the training rows for every child.

Return the outer predictions and scores separately from the settings, seeds and inner scores that explain each choice.
Each outer fold can choose a different plan. The outer results estimate the performance of the procedure at that
training size. To get a model for use, repeat the search on all development rows.

### Score the same predictions several ways

Choose one primary score before the search. Let each score say which predictions it needs, whether smaller or larger
is better and how to combine folds. For example, minimize pooled log loss and also report the Brier score and the
mean of the within-fold areas under the ROC curve. The area measures how often a positive row ranks above a negative
one, with half credit for ties. Pooling ranks compares rows that different models scored. In [one example][ranking],
each model gives a constant probability within its fold. The area is 0.50 in every fold and 0.44 after pooling.

Reuse predictions and the sorted ranking within each fold. Report an undefined secondary score with the reason.
Keep the [failure and tie rules](machine-learning-api.md#compare-plans) for the primary score. Make training scores,
timings and retention of fitted models optional.

Keep [weights for fitting and scoring](../learning/src/Axiotypic.MachineLearning/README.md#weight-the-rows) separate. Carry
them by source row through selection and refitting. Reject a weighted fit if a step cannot use the weights.

A split by child keeps visits together. A mean loss per visit still gives a child with four visits four times the
influence of a child with one visit. To give each child equal influence, give each visit a scoring weight of `1 / n`,
where `n` is that child's number of visits.

Compare [text pipelines](../learning/src/Axiotypic.MachineLearning/README.md#validate-a-plan-on-documents) on the original
documents. Each fit learns its own words and scales. A word seen only in the test documents must have no effect on the
choice of model.

### Choose a decision threshold

A classifier predicts a probability. The [label rule](machine-learning-api.md#classifiers-for-two-labels) turns it
into a decision. Changing the threshold leaves log loss unchanged. Score the decisions by counting true and false
positives and negatives, with optional weights. These counts give accuracy, sensitivity, specificity, precision,
balanced accuracy, F1 and the cost of errors.

Suppose the labels are `[0, 0, 1, 1]` and the probabilities are `[0.1, 0.4, 0.35, 0.8]`. A miss costs four units and
a false alarm costs one. At 0.5 we miss one event and pay four. At 0.35, with ties counted as positive, we catch both
events and pay one for a false alarm.

To minimize cost, compare plans and thresholds on inner predictions. Visit tied probabilities together in rank order.
Include the decisions to flag everyone or no one. Apply the chosen rule unchanged to the outer rows. Save the event
label, threshold and tie rule with the fitted classifier.

### Keep groups and time in the split

[`StratifiedGroupKFold`](machine-learning-api.md#keep-groups-together-while-balancing-classes) balances class counts
while it keeps groups whole, and reports the counts. If all events belong to one child, no split by child can put events
on both sides. [`Splits.Repeat` and
`Splits.FromRows`](machine-learning-api.md#repeat-validation-or-choose-both-sides-of-a-split) hold out a row more than
once, or name the training and test rows separately.

Forward tests must leave future rows out of training, even when those rows are outside the current test set. Allow a gap
before the test period and a fixed or growing training window. [Forecasting](forecasting-plan.md) owns forecasts by
horizon and totals over several periods.

### Search settings and compare curves

Generate typed plans from combinations of settings or a fixed number of seeded draws. Record their order. Keep the
same folds for every candidate and one [worker limit and run seed](machine-learning-execution.md#parallel-execution)
for the whole search. Reserve separate random streams for sampling settings and splitting rows.

| Question | What varies | What stays fixed |
| --- | --- | --- |
| How does the penalty affect error? | One setting on a validation curve | Training and test rows in each fold |
| Would more training data help? | Training size on a learning curve | Settings and test rows in each fold |

Return training and held-out scores, row counts and optional timings for each point. Plot can draw the curves without
a dependency from MachineLearning to Plot. A choice made from a curve also needs a separate test.

### Test whether a search can find a pattern by chance

A [permutation test](../numerics/Statistical-resampling.md#permutation-tests) asks how often the same procedure
would score at least as well if we could exchange outcomes under the hypothesis being tested. Repeat every choice,
including any split that depends on the labels, for each shuffle. State which units can exchange outcomes. For
example, a single outcome per child can move between comparable children. Shuffling individual visits would break
the link between visits from one child. The test answers a different question from estimating error on new children.

[nested]: https://scikit-learn.org/stable/auto_examples/model_selection/plot_nested_cross_validation_iris.html
[ranking]: ../learning/src/Axiotypic.MachineLearning/README.md#score-yes-or-no-predictions

## Parallel workstreams

The arrows show the first integration points. Independent prototypes can begin as soon as the
example inputs and expected results are agreed.

```mermaid
flowchart LR
    N["Numerics"] --> R["Ridge"]
    N --> K["Statistics GP kernels and basis functions"]
    K --> GP["Fixed GP"]
    K --> C["Posterior curve checks"]
    N --> M["Matrix kernels"]
    P["Fitted transforms"] --> V["Validation and scoring"]
    R --> V
    V --> H["ML.NET and ONNX parity"]
    GP --> O["GP optimization"]
    D["Derivatives and optimizers"] --> O
    D --> F["Neural training"]
    M --> F
    B["Bayesian migration"] --> C
```

Give each row its own tests and a small public contract. Have one integrator own solution filters,
central versions and the shared examples. Agree on the shapes, output meanings, ownership, random
stream IDs and test vectors in [the API review](machine-learning-api.md) before parallel implementation.

| Stream | Responsibility | Needs before integration | First acceptance check |
| --- | --- | --- | --- |
| A. Numerics and CPU | Keep the [benchmarks](../learning/benchmarks/Learning-performance.md) current. Measure the cost of numerical retries. | GP and neural matrix shapes, stream replay cases, stride and allocation budgets | Padded and contiguous results agree on x64 and Arm64. Bayesian replay vectors stay unchanged. |
| B. Data and pipelines | Dense tensor plan, immutable transforms, row selection and conformance suite | Modeling only for the later named design adapter | Holding out an extreme row cannot alter a fitted scaler |
| C. Estimators and evaluation | Fit and compare plans, score predictions and [test the selection procedure](#test-the-selection-procedure) | B for fitting transforms inside each fold | A manual nested search gives the same predictions and choices with one or several workers |
| D. GP | Maintain exact conditioning in MachineLearning. Extend the kernels of Statistics.GaussianProcesses with spectral densities and Hilbert space GP (HSGP) basis functions. | A for efficient batching, B for pipeline use, E for optimization | Linear GP agrees with ridge and the analytic posterior. G can evaluate a curve without MachineLearning. |
| E. Differentiation and optimization | Compare scalar and batched gradients before adding automatic differentiation in the [Numerics projects](machine-learning-execution.md#dependency-direction). Supply those gradients to the existing optimizers. | Coordinate with G before extracting shared rules, A for faster products | Logistic and Gaussian gradients pass finite differences and shared-use tests |
| F. Neural | Layer shapes, batching, hand-derived forward and backward fixtures | E for training and A for throughput | A tiny dense model learns, resumes and exports the same scores |
| G. Bayesian | Continue the NetMC compatibility checks, HSGP curve model and sampler | D's basis and spectral functions for curves. E only after derivative parity. | Saved curve reconstruction and sequential updates work without MachineLearning |
| H. Interoperability | Decide whether to publish the [ML.NET](machine-learning-execution.md#mlnet) and [ONNX](machine-learning-execution.md#onnx) trials | B and C for end-to-end fitted state | Dense and sparse cursor scores and independent ONNX execution agree |
| I. C#, F# and packaging | Compile example consumers, build fixtures and test clean package restore | Every stream supplies examples alongside APIs | Both languages exchange a fitted model and produce identical outputs and errors |

### Merge and release order

1. **Always.** B + C + I keep the [saved pipeline format](saved-files.md) and its exchange tests between C# and F#
   working. The [package checks](../learning/eng/README.md) train, save, load and predict from packages in both
   languages, also trimmed and with Native AOT. Refresh the CPU measurements in A.
2. **Next.** E + F use the existing batch losses, SGD and Adam to train and resume a small dense model. D + E extend [GP
   parameter fitting](gaussian-processes.md#further-parameters) beyond one length scale. G continues the [Bayesian curve
   checks](gaussian-processes.md#bayesian-curves) on its own. Share the derivative engine only after both give the same
   results.
3. **Later.** Prioritize forests and VFE, then minibatch SVGP, larger neural models and wider exchange coverage
   using measured accuracy, throughput and memory. Revisit [GPU work](machine-learning-execution.md#gpu-execution) after
   profiling these jobs and specifying device transfer and precision tests.

With three teams, group B/C/I, A/D and E/F/G. The highest-risk decisions to settle early are
[shared differentiation](machine-learning-execution.md#sharing-derivatives) and
[external model persistence](machine-learning-execution.md#mlnet).

### Shipping a family

Follow the [family layout](development.md#layout-of-a-family) with `learning/learning.slnf`, `src/`,
`test/*.Tests/` and `benchmarks/*.Benchmarks/`. Add projects and dependencies to the filter and
[solution](../Axiotypic.slnx). Put versions in [Directory.Packages.props](../Directory.Packages.props).

All MachineLearning projects, including adapters, take the [shared version](versioning.md), and each release
[publishes every packable project](../.github/workflows/publish.yml) in the repository. `Axiotypic.MachineLearning`,
`Axiotypic.MachineLearning.GaussianProcesses`, `Axiotypic.MachineLearning.Explainability`,
`Axiotypic.MachineLearning.Modeling`, `Axiotypic.MachineLearning.Bayesian` and
`Axiotypic.MachineLearning.Explainability.Plot` are packable. Keep `IsPackable` set to `false` on unfinished projects.
Enable each package once its prerequisites have shipped and its acceptance checks pass. Each release republishes every
package at the new version, so an adapter fix also advances core.

A package can ship only when the Axiotypic packages it needs are packable too. The Bayesian adapter needs
Statistics.Bayesian and the plotting adapter needs Plot, and both are. Include unfinished projects in build and test
checks, but keep them out of the dependency graph of packable projects.
Inspect the package IDs and versions and restore clean consumers before tagging.

Run the [repository build and tests](../CONTRIBUTING.md#build-and-test) and the corresponding family checks,
with warnings as errors. Require independently derived cases, public XML documentation, clean C# and F#
package consumers and Release measurements for new kernels. Follow the existing
[reference fixture process](development.md#update-the-python-reference-values) for external comparisons.
Pin generators with uv, `pyproject.toml` and `uv.lock` and commit small reviewed fixtures.
Building and testing the libraries must work without Python.

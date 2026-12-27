# A plan for machine learning in Axiotypic

The [Learning family](../learning/src/Axiotypic.Learning/README.md) provides managed .NET training and prediction on
CPUs. The first implementation covers standardization, mean, ordinary least squares, ridge regression on dense or sparse
features, word counts from text, K-fold validation and fixed-parameter exact Gaussian process (GP) regression. The
[C#](../learning/test/Axiotypic.Learning.Tests) and
[F#](../learning/test/Axiotypic.Learning.FSharp.Tests/LearningTests.fs) tests exercise the APIs. A fitted pipeline can
be [saved and loaded](../learning/src/Axiotypic.Learning/README.md#save-and-load-a-pipeline). `Axiotypic.Learning` is a
package. GP regression is in a [second package](../learning/src/Axiotypic.Learning.GaussianProcesses/README.md).
Adapters and trainable GP parameters are future work.

Build neural training on the [shared derivative checks](machine-learning-execution.md#sharing-derivatives).
Reserve a separate milestone for a trainable multilayer network. Making a general graph compiler a
prerequisite for every estimator would delay the most useful early releases.

| Read next | Decision |
| --- | --- |
| [API and model lifecycle](machine-learning-api.md) | What C# and F# callers write, how a fit owns its data and how to avoid leakage |
| [CPU execution and integration](machine-learning-execution.md) | What to optimize, how to share derivatives and how ML.NET and ONNX fit |
| [Gaussian processes](gaussian-processes.md) | How to go from exact regression to Bayesian curves and scalable approximations |
| [Explaining predictions with SHAP](shap-plan.md) | How much each input contributes to a prediction and how uncertain that contribution is |
| [Feature priorities](#feature-priorities) | Which parts of the reference libraries to implement first |
| [Parallel workstreams](#parallel-workstreams) | Which changes can start now and what must be agreed first |

## A check we can run today

Fit `x = [−1, 0, 1]`, `y = [1, 4, 4]` and predict at 2. The [F# reference](machine-learning-reference.fsx) uses
the existing tensor reductions, pivoted QR, Cholesky and dot products. It checks the arithmetic
independently of the Learning API.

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

| State | Available work | Consequence for Learning |
| --- | --- | --- |
| In this tree | Series, frames, ordered categories, NA values, [tensor reductions](../numerics/Tensor-reductions.md), random streams, distributions, tests, simple regression, distances and hierarchical clustering | Use frames at the boundary, tensors for computation and Philox for repeatable work. Reuse clustering results without promising prediction for new rows. |
| In this tree | [Double precision QR, LU, Cholesky, SVD, symmetric eigenproblems and triangular solves](../numerics/Linear-algebra.md) | Use augmented QR for ridge, Cholesky for GP regression and SVD for PCA. Add reusable numerical operations in Numerics. |
| In this tree | [Least squares and multiple linear regression](../numerics/Least-squares.md) with pivoting, rank checks, inference and [minimum-norm solutions](../numerics/Least-squares.md#minimum-norm-solutions) | Use `LeastSquares` for augmented designs and adapt `MultipleLinearRegression` for unpenalized prediction. |
| In this tree | [L-BFGS, L-BFGS-B and Levenberg–Marquardt](../numerics/Optimization.md), [interpolation and smoothing](../numerics/Interpolation.md) and [resampling](../numerics/Statistical-resampling.md) | Use the optimizers for penalized logistic regression and GP parameters. Coordinate row selection with resampling. Use separate validation rules for splits and bootstrap replicates. |
| Development assemblies in this tree | [Modeling](../numerics/src/Axiotypic.Modeling/README.md) builds immutable designs, training schemas, coding, offsets and contrasts. [Regression](../numerics/src/Axiotypic.Numerics.Regression/README.md) owns schema-bound fits and term tests. [Bayesian](../bayesian/src/Axiotypic.Bayesian/README.md) has a differentiable scalar log density, NUTS and named posterior draws. | Fit designs inside folds. Keep the Bayesian density API and compare derivatives before sharing internals. The first dense fit requires none of these assemblies. |
| In this tree | [Matrix products, symmetric updates, batched solves and log determinants](../numerics/Linear-algebra.md#matrix-products) | Reuse the same Cholesky factor for log likelihood and batched GP predictions. |
| In this tree | [Sparse matrices](../numerics/Sparse-matrices.md) with products, row selection and column scaling | [Sparse ridge](../learning/src/Axiotypic.Learning/README.md#fit-features-that-are-mostly-zero), scaling, cross-validation and [saved files](saved-files.md#the-fields-of-a-sparse-pipeline) accept them. [Word counts](../learning/src/Axiotypic.Learning/README.md#turn-documents-into-word-counts) make them from documents. Next, accept them in a classifier. Do not center the columns. |
| In this tree | [SGD and Adam](../numerics/Optimization.md#stochastic-gradient-updates) | Accumulate one gradient per parameter, then apply one update per mini-batch. |
| In this tree | [Half-squared error and binary and multiclass cross-entropy](../numerics/Optimization.md#batch-losses) | Propagate the score gradients through the design or layer. Use the actual batch size for the mean. |
| Development assembly | [Reverse-mode differentiation](../numerics/src/Axiotypic.Numerics.AutomaticDifferentiation/README.md) | Compile fixed-shape matrix operations and feed the resulting parameter derivatives to SGD or Adam. |

### NetMC migration

The [statistical modeling plan](statistical-modelling-plan.md#netmc-migration) owns the
[NetMC](https://github.com/frankbuckley/netmc) compatibility cases, provenance checks, posterior formats and migration
milestones. Learning uses independently derived reference calculations and has no dependency on NetMC.

Bayesian owns the curve model, priors, posterior files and updates. It uses the same Numerics
kernel and basis functions as Learning. The optional Learning bridge exposes predictive
distributions and keeps weights aligned with joint draws. Check [curve predictions](gaussian-processes.md#bayesian-curves)
against the shared covariance functions without requiring a Learning package for migration.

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
| Data and preprocessing | Dense batches, feature selection by column, finite checks, standardization, explicit mean imputation | Learned categorical encoding, column composition, min/max and robust scaling, sparse rows, [word counts](../learning/src/Axiotypic.Learning/README.md#turn-documents-into-word-counts), polynomial and interaction terms | Text hashing, TF-IDF, image transforms, large streaming datasets |
| Supervised | Constant baseline, ridge and ordinary least squares adapter | Binary then multinomial logistic, elastic net, nearest neighbors, naive Bayes, kernel ridge and linear SVM | Nonlinear SVM, discriminant analysis, multilabel and multioutput models |
| Trees and ensembles | [One regression tree](machine-learning-api.md#regression-trees) that handles missing values | [Histogram boosting](#boosted-trees), standalone classification trees, bootstrap forests and out-of-bag estimates | Voting, stacking with out-of-fold features, ranking |
| Unsupervised | Existing hierarchy and cuts, k-means++ using blocked distances | PCA, random projection, density clustering and Gaussian mixtures | Manifold methods, novelty detection, semi-supervised models |
| Validation and selection | Holdout, K-fold, out-of-fold predictions, MAE, RMSE, R² | Stratified, group and forward splits, log loss, confusion, ROC/PR, calibration, typed grid and random search | Nested search, feature selection, permutation importance, partial dependence, resource-bounded AutoML |
| Probabilistic | Exact GP marginals and joint predictions, HSGP migration | Optimized kernels, posterior integration, inducing points, predictive log scores | Non-Gaussian and multi-output GPs, approximate inference |
| Neural | Dense layers, activations, logits losses, gradients, SGD and Adam, training checkpoints | Dropout, normalization, embeddings, convolutions, pooling, residual connections | Recurrent networks, attention and transformers, pretrained weights, mixed precision |
| Special tasks | Interoperate with existing ML.NET models and ONNX predictors | Lagged features and rolling evaluation, anomaly scores | Native forecasting, survival, recommendation, vision and language models where justified |

A separate [plan](forecasting-plan.md) covers forecasts of one series over time, and tests of them on past data.

### Boosted trees

[Decision #447](https://github.com/axiotypic/axiotypic-dotnet/issues/447) calls for a separate package,
`Axiotypic.Learning.Trees`. Use managed .NET for training and prediction so both work on Arm64 without a native
LightGBM library. The two implementations can choose different splits and give different predictions. Importing saved
LightGBM models is a separate decision.

Boosting fits many trees in sequence, so the cost of fitting one tree matters. Before adding boosting,
[compare one regression tree](https://github.com/axiotypic/axiotypic-dotnet/issues/449) with LightGBM. Use the same
hardware, tree limits and synthetic data with 2.4 million rows and 48 columns. Measure training time and peak memory for
both. If the managed tree takes more than 1.5 times as long to train as LightGBM, pause and review the design.

For regression, offer three losses. Squared error and Huber loss start from the mean of the training targets, and
absolute error starts from their median. The caller supplies the Huber threshold, in the units of the targets. A
helper suggests 1.345 × 1.4826 × the median distance from the median. If that distance is 0, it uses 1.345 × the mean
distance from the median and reports that.

For early stopping, the caller chooses the rows to hold out, by group if rows belong together. Score them after each
tree and keep the number of trees with the best score. The first metric decides and the others are recorded. The
held-out rows must never affect a tree that is already fitted, or the bins. Report every score. The [package
guide](../learning/src/Axiotypic.Learning.Trees/README.md#boost-many-trees) shows the calls.

Compare boosting with LightGBM on made-up data with 54 groups of four rows and some extreme targets. Our mean held-out
error over 30 seeds can be at most 2% above that of LightGBM. Extend boosting to binary classification, then to splits
on categories and training on tens of millions of rows.

## Parallel workstreams

The arrows show the first integration points. Independent prototypes can begin as soon as the
example inputs and expected results are agreed.

```mermaid
flowchart LR
    N["Numerics"] --> R["Ridge"]
    N --> K["Numerics GP kernels and basis functions"]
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
| C. Estimators and evaluation | Augmented QR ridge, mean predictor, metrics and split indices using Numerics | B for composition and out-of-fold scoring | Reference predictions and serial/parallel fold results agree |
| D. GP | Maintain exact conditioning in Learning. Extend the Numerics kernels with spectral densities and Hilbert space GP (HSGP) basis functions. | A for efficient batching, B for pipeline use, E for optimization | Linear GP agrees with ridge and the analytic posterior. G can evaluate a curve without Learning. |
| E. Differentiation and optimization | Compare scalar and batched gradients before adding automatic differentiation in the [Numerics projects](machine-learning-execution.md#dependency-direction). Supply those gradients to the existing optimizers. | Coordinate with G before extracting shared rules, A for faster products | Logistic and Gaussian gradients pass finite differences and shared-use tests |
| F. Neural | Layer shapes, batching, hand-derived forward and backward fixtures | E for training and A for throughput | A tiny dense model learns, resumes and exports the same scores |
| G. Bayesian | Continue the NetMC compatibility checks, HSGP curve model and sampler | D's Numerics basis and spectral functions for curves. E only after derivative parity. | Saved curve reconstruction and sequential updates work without Learning |
| H. Interoperability | ML.NET cursor prototype and ONNX test graph from known coefficients | B and C for end-to-end fitted state | Dense and sparse cursor scores and independent ONNX execution agree |
| I. C#, F# and packaging | Compile example consumers, build fixtures and test clean package restore | Every stream supplies examples alongside APIs | Both languages exchange a fitted model and produce identical outputs and errors |

### Merge and release order

1. **Before the first core release.** B + C + I keep the [saved pipeline format](saved-files.md) and its
   exchange tests between C# and F# working. The [package checks](../learning/eng/README.md) train, save, load and
   predict from packages in both languages, also trimmed and with Native AOT. Refresh the CPU measurements in A.
2. **Parallel follow-ups.** D + I can check fixed GP means, latent and observation variances, joint covariances
   and log marginal likelihoods against independent fixtures before enabling the GP packages. H can test
   [ML.NET](machine-learning-execution.md#mlnet) cursor scoring and [ONNX](machine-learning-execution.md#onnx) export
   against the same fitted ridge pipeline. E + F can use the existing batch losses, SGD and Adam to train and resume a
   small dense model. G can continue the [Bayesian curve checks](gaussian-processes.md#bayesian-curves) independently.
3. **Second set.** Integrate the named schema adapter. Add classification,
   k-means, a tree and grouped validation. D + E add [GP parameter fitting](gaussian-processes.md#learning-parameters).
   G continues on its own compatibility criteria. Share the derivative engine only after equivalence.
4. **Expansion.** Prioritize forests and boosting, sparse input, VFE, then minibatch SVGP, larger neural
   models and wider exchange coverage using measured accuracy, throughput and memory. Revisit
   [GPU work](machine-learning-execution.md#gpu-execution) after profiling these jobs and specifying
   device transfer and precision tests.

With three teams, group B/C/I, A/D and E/F/G. Start H as a short compatibility investigation with
the first team, then separate the two adapters as capacity allows. With fewer people, finish the
dense pipeline and exact GP before scaling up neural training. The highest-risk decisions to settle
early are [schema reuse](machine-learning-api.md#named-data), [shared differentiation](machine-learning-execution.md#sharing-derivatives)
and [external model persistence](machine-learning-execution.md#mlnet).

### Shipping a family

Follow the [family layout](development.md#layout-of-a-family) with `learning/learning.slnf`, `src/`,
`test/*.Tests/` and `benchmarks/*.Benchmarks/`. Add projects and dependencies to the filter and
[solution](../Axiotypic.slnx). Put versions in [Directory.Packages.props](../Directory.Packages.props).

All Learning projects, including adapters, take the [shared version](versioning.md), and each release
[publishes every packable project](../.github/workflows/publish.yml) in the repository. `Axiotypic.Learning` and
`Axiotypic.Learning.GaussianProcesses` are packable. Keep `IsPackable` set to `false` on unfinished projects. Enable
each package once its prerequisites have shipped and its acceptance checks pass. Each release republishes every package
at the new version, so an adapter fix also advances core.

A package can ship only when the Axiotypic packages it needs are packable too. The bridge needs Bayesian, which is.
Include unfinished projects in build and test checks, but keep them out of the dependency graph of packable projects.
Inspect the package IDs and versions and restore clean consumers before tagging.

Run the [repository build and tests](../CONTRIBUTING.md#build-and-test) and the corresponding family checks,
with warnings as errors. Require independently derived cases, public XML documentation, clean C# and F#
package consumers and Release measurements for new kernels. Follow the existing
[reference fixture process](development.md#update-the-python-reference-values) for external comparisons.
Pin generators with uv, `pyproject.toml` and `uv.lock` and commit small reviewed fixtures.
Building and testing the libraries must work without Python.

# Managed execution and integration

[Plan and workstreams](machine-learning-plan.md) · [API](machine-learning-api.md) · [Gaussian processes](gaussian-processes.md)

## Dependency direction

Keep CPU training, scoring and model loading usable in a .NET process without a Python installation, native BLAS, a
device runtime or an ML.NET context. Use the [pinned SDK](../global.json),
[net11.0 and AOT checks](../Directory.Build.props) and [central tensor package](../Directory.Packages.props). Create an
assembly when it has a tested consumer or isolates an optional dependency. `Axiotypic.MachineLearning.Neural`, `.FSharp`
and `.OnnxRuntime` are proposals. The other components exist, though not with every feature named here.

| Component | Direct dependencies and responsibility |
| --- | --- |
| `Axiotypic.Numerics` | Numerical primitives, reusable matrix operations, solver diagnostics and the [shared stream registry](#random-streams). The [optimizers](../numerics/Optimization.md) include parameter blocks, SGD and Adam in `Axiotypic.Numerics.Optimization`. |
| `Axiotypic.Statistics.GaussianProcesses` | Numerics. Stream D owns kernels, spectral densities, basis evaluation and spectral scaling for both Bayesian and MachineLearning. |
| [`Axiotypic.Numerics.AutomaticDifferentiation`](../numerics/src/Axiotypic.Numerics.AutomaticDifferentiation/README.md) | Numerics. Stream E's development assembly implements dense operation plans and reverse-mode rules. |
| `Axiotypic.MachineLearning` | Content, DataFrames, Numerics, Statistics and Meziantou.Framework.Unicode. Plans, fitted transforms, estimators, evaluation, CPU options and native model state. Penalized logistic regression uses L-BFGS. |
| `Axiotypic.MachineLearning.Explainability` | Content and MachineLearning. [SHAP values](shap-plan.md) for fitted regressors and classifiers. Keep formula and posterior adapters in the integration projects below. |
| `Axiotypic.MachineLearning.Explainability.Plot` | MachineLearning.Explainability, MachineLearning.Modeling and Plot. Charts of SHAP contributions. |
| `Axiotypic.MachineLearning.GaussianProcesses` | MachineLearning, Numerics and Statistics.GaussianProcesses. Exact conditioning and prediction with fixed parameters, or with [one estimated length scale](gaussian-processes.md#one-length-scale). Approximation and fitting of other parameters are proposed. |
| `Axiotypic.MachineLearning.Trees` | MachineLearning and MachineLearning.Explainability. Train and score [boosted trees](machine-learning-plan.md#boosted-trees) in managed .NET. Only the comparison benchmark needs LightGBM. |
| `Axiotypic.MachineLearning.Neural` | MachineLearning, Numerics and Numerics.AutomaticDifferentiation. Layers, batches, training steps, inference snapshots and checkpoints. |
| `Axiotypic.MachineLearning.Modeling` | MachineLearning, MachineLearning.Explainability, Statistics.Modeling and Statistics.Regression. Bind named feature recipes. Adapt schema-aware fits from `Axiotypic.Statistics.Regression`. |
| `Axiotypic.MachineLearning.Bayesian` | MachineLearning.Modeling and Bayesian. Explain predictions across posterior draws and summarize their contributions. |
| `Axiotypic.MachineLearning.FSharp` (proposed) | Optional functions over MachineLearning and FSharp.Core. [F# callers use the core package directly](machine-learning-api.md#f-as-a-release-criterion). |
| `Axiotypic.MachineLearning.MLNet`, `.Onnx`, `.OnnxRuntime` | Separate adapters for ML.NET, ONNX graph interchange and optional runtime execution. Only the last needs ONNX Runtime. |

Place the two numerical extensions in `numerics/src/`. Each references the base library. Keep all Numerics projects free
of MachineLearning and Bayesian dependencies. Bayesian calls the numerical GP operations directly for curves and can use
the optimizers for MAP estimation. Only the optional MachineLearning bridge needs both model families.

For mini-batches, pass the accumulated gradient to [`OptimizerState.Step`](../numerics/Optimization.md#stochastic-gradient-updates).
The training loop owns batch order and the learning rate schedule. Copy the optimizer state
alongside that information to resume a run.

The full-batch gradient solvers request a scalar objective and a gradient in a buffer that they supply. The caller
can provide analytic gradients, a compiled Bayesian target or an automatic differentiation plan.
This lets GP and logistic fitting use L-BFGS before the derivative engine is shared. The caller
owns the likelihood, penalty, parameter transforms and sign of the objective.

## Tensor and precision policy

* Use [`Tensor<T>`](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.tensors.tensor-1?view=net-11.0-pp)
  or array-backed memory to retain a batch. Pass `ReadOnlyTensorSpan<T>` and `TensorSpan<T>` to
  synchronous kernels. Specialize contiguous paths, preserve logical order on strided views and
  pack once when a reused tile merits it. Check products, lengths, strides and overlap before writing.
* Use [generic math](https://learn.microsoft.com/en-us/dotnet/standard/generics/math) with the narrowest operation
  constraints. Use `INumberBase<T>` and checked conversion at numeric input boundaries, `IFloatingPointIeee754<T>` for
  kernels needing IEEE floating-point operations and narrower interfaces for simple arithmetic. Checked conversion can
  still round. Document the tested types separately from the generic constraint.
* Start with `double` for statistical fits, GP factors, log densities and metrics. Test `float` and
  `double` for dense products and neural models. Accumulate sensitive loss statistics in `double`.
  Require explicit narrowing for export. Keep class IDs integral. Defer half precision and quantization
  until accuracy, accumulation and overflow policies are specified.
* The installed `System.Numerics.Tensors` 11.0.1 supplies
  [`TensorPrimitives`](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.tensors.tensorprimitives)
  for dot products, multiply-add, norms, elementary functions and activations. Use the span operations
  for contiguous rows. A flattened softmax mixes samples, so normalize on the class axis. Use a
  max-shifted log-sum-exp and a direct loss from logits. Check logits ±1000 and tied maxima.
* Use [Numerics matrix products](../numerics/Linear-algebra.md#matrix-products) for
  `C = α op(A) op(B) + β C`, matrix-vector products and symmetric updates. Measure
  representative training layouts against the [dense benchmarks](../numerics/benchmarks/Dense-operations-performance.md)
  before adding specialized kernels. Retain a portable fallback.
* Use [`SparseMatrix<T>`](../numerics/Sparse-matrices.md) for high-dimensional inputs that are mostly zero, such as
  text.
  [`Regressors.SparseRidge`](../learning/src/Axiotypic.MachineLearning/README.md#fit-features-that-are-mostly-zero),
  both classifiers and validation accept it. Centering can destroy sparsity, so `Transforms.ScaleSparse()` only scales.
  Do not make a dense matrix unless the caller asks for one.

## Parallel execution

Pass an immutable execution policy and cancellation token per call. Use one worker and memory budget
for the entire operation. Prefer independent folds, candidates, trees or chains. For a single large fit,
assign disjoint matrix or kernel tiles to workers. Give each child a share of the budget or run it
serially. Do not enable nested unrestricted `Parallel.For` calls. Benchmark the serial crossover for
each kernel. Stop on cancellation between batches, blocks or iterations and reclaim rented buffers.

A [ref struct](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/ref-struct) cannot
safely be kept in a task closure. Partition owned arrays, memory or tensors. Construct spans inside each worker. Run
borrowed span calls synchronously, or copy to owned scratch under an explicit policy. Keep prediction scratch private.
Offer workspace sizing and caller-provided buffers where profiling warrants it. Bound prefetch, return rentals in
`finally` and never expose a pool buffer through a fitted object.

Keep fixed logical blocks and a fixed merge order in deterministic mode. Repeatable draws and
splits do not guarantee bitwise floating-point agreement across hardware or runtime versions.

### Random streams

Use `FitOptions.Seed` as the seed for a MachineLearning run. When the caller omits it, generate it once and record it
with the results. `CrossValidate` and `SelectBest` use it to split the rows and pass it to every fit. The worker limit
applies to the folds, so each fold's fit gets a limit of one. The final fit of `SelectBest` runs alone and can use every
worker. A standalone ridge fit can use several workers.

For a [search over settings](machine-learning-api.md#search-a-grid-or-sample-settings), draw the candidates once
in order, before splitting rows. Use the run seed and operation 260 with job `i` for zero-based trial `i`. Run 0
supplies the caller's sampler. Run 1 samples a finite grid without replacement. At step `i`, exchange position
`i` with a uniform position from `i` through `Count - 1` and take the new value at `i`. Store only the swaps that
affect later draws. A short sample uses space in proportion to the number of trials plus the input lists.

Each trial starts its own stream. How many numbers the sampler consumes cannot change a later trial or a row
split. All outer folds use the same settings in the same order. Repeat the run with the reported seed, the same
input order and the same functions to reproduce the candidates and partitions.

In [nested validation](machine-learning-api.md#test-the-selection-procedure), only outer folds run in parallel.
`Outer.Seed` controls the outer split as in `CrossValidate` (operation 256, run 0, job 0). For outer fold `i`, take the
first `NextUInt64()` from operation 256 with the same seed, run 1 and job `i`. Record it in `Selections[i].Seed`. Use it
as the seed for that search, including its inner split, all candidate fits and the refit. The fold number determines
the seed even when workers start in a different order.

For [repeated validation](machine-learning-api.md#repeat-validation-or-choose-both-sides-of-a-split), repetition 0
uses the original run seed. For repetition `r` above zero, `SplitSequence.SeedFor(seed, r)` takes the first
`NextUInt64()` from operation 256 with the original seed, run 2 and job `r`. Use that value for both the split
and every candidate fit in that repetition. `SelectBestRepeated` draws the sequence once for all candidates
and uses the original run seed for the final fit on all rows.

[Validation and learning curves](machine-learning-api.md#draw-validation-and-learning-curves) share each repetition's
splits and fit seed across points. For a learning curve, use that seed with operation 256, run 3 and job `i` for
split `i`. Shuffle the integer ranks of the training rows or groups, numbered in order of first appearance.
Keep ranks below the requested count. For forward splits take the latest whole time points without shuffling.
Changing the fractions or worker count leaves the ranks fixed. The report can reconstruct a subset on demand
without storing a copy of every training window.

`EvaluateSelectionRepeated` uses the outer repetition's seed to start each search. For split `i` in that repetition, use
operation 256, run 1 and job `i` as in ordinary nested validation. The first `NextUInt64()` is the seed recorded with
that choice. It controls the outer refit and the first inner draw. Later inner draws apply `SeedFor` to this search
seed. With one repetition at each level, the seeds match ordinary nested validation.

A [permutation test of a search](machine-learning-api.md#test-a-search-by-permuting-outcomes) passes the run seed
unchanged to the procedure for the original outcomes and for every permutation. Each call gets the same candidates and
the same outcome-independent splits. Random permutation `i` uses operation 261 with run 0 and job `i`. Number the rows
or groups, and then the blocks, in order of first appearance. In each block, exchange position `j`, from 1 up, with
position `j - NextInt32(j + 1)`. An exact test uses the digits of the permutation number in place of the draws. The
worker limit applies to the permutations, and each call of the procedure has one worker.

Each start of k-means uses operation 262 with the fit seed, run 0 and the zero-based start as job. The first draw
chooses a row uniformly. Each later center takes one `NextDouble()` for its position in the running sum of squared
distances. Adding starts therefore keeps the earlier ones unchanged.

To inspect the rows without fitting, call `sequence.Draw(rowCount, seed, r)` with the original seed. A fixed rule
repeats its rows even when the fit seed changes. Repetitions run in order. Only splits within a repetition run in
parallel. Each split fit has one worker, and scores combine in a fixed order after the workers finish. A progress
monitor counts all candidate splits for a standalone comparison. For nested selection it counts outer splits and lists
their searches in repetition then split order.

[RandomStreamOperation](../numerics/src/Axiotypic.Numerics/RandomNumbers/RandomStreamOperation.cs) lists the permanent
operation IDs. [PhiloxStreams](../numerics/src/Axiotypic.Numerics/RandomNumbers/PhiloxStreams.cs) validates each field.
[Bayesian inference](../bayesian/src/Axiotypic.Statistics.Bayesian/InferenceStreams.cs) uses the same factory and keeps
its original replay vectors. K-fold validation uses the split operation once per run and reports its seed. Assign each
new operation a permanent ID.

| Field | Bayesian | MachineLearning |
| --- | --- | --- |
| Seed bits 0–63 | User seed | `FitOptions.Seed` |
| Bits 64–95 | Update number | Run index, zero for the initial run |
| Bits 96–127 | Fit 1, update 2, move 3, prior 4, predict 5, resample 6, update prediction 7, new-group draws 8, new-group observation noise 9, Gaussian process predictions 10 | Split 256, boosted tree rows 257, boosted tree columns 258, SHAP permutations 259, candidate settings 260, outcome permutations 261 |
| Philox child index | Chain or prediction row | Stable logical job index within the operation |

The [resampling](../numerics/Statistical-resampling.md#use-several-processor-cores) in Statistics uses operation 512 for
a bootstrap and 513 for a permutation test. The child index is the replicate, and bits 64–95 are zero.

Assign child indices by a checked enumeration of the relevant dimensions, such as fold,
candidate, tree, epoch and batch. Exclude candidate and fold from the initial split operation so
all candidates use the same partitions. Record the scheme, dimensions and index order. Reject
overflow. Test distinct operations, worker counts, scheduling permutations and resumed runs.

### Performance checks

Start from the [existing factorization measurements](../numerics/benchmarks/Linear-algebra-performance.md).
Measure Release builds on Windows and Linux, x64 and Arm64, at one worker and a bounded parallel
setting. Record CPU, ISA, runtime, precision, layout, elapsed time, allocations, peak workspace,
throughput and error against the serial result. Separate setup, fit, first prediction and warm reuse.

| Job | Representative experiment | Decision |
| --- | --- | --- |
| Dense kernels | 32×32, 256×256, 4096×32 times 32×64, padded and transposed, both precisions | Choose layout, packing and worker thresholds per shape |
| Regression | 10,000×16 and 1,000×256, repeated folds and batch sizes 1 and 512 | Compare transform cost with solver cost. Target no per-row allocations in warm dense scoring. |
| GP | 128, 512, 2,048 training rows, 1 and 256 queries, marginal vs joint | Separate covariance construction, factorization, solves and retained memory |
| Training | Fixed batches for a two-layer network and repeated log-density evaluations | Track samples per second, gradient error, peak saved activations and optimization progress |

Publish results before enabling a fast path by default. Avoid wall-clock pass/fail tests on
shared CI. Add allocation and correctness tests for steady-state hot paths. Run trimmed and
[Native AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/) smoke consumers for the managed core.
The root build sets `IsAotCompatible` on libraries. Test each adapter in a trimmed and AOT-published consumer before
claiming support. If a dependency prevents support, set `IsAotCompatible` to `false` only in the affected adapter
project, document the specific blocker there and publish the tested deployment modes. Keep the core checks enabled.

## GPU execution

**Recommendation: do not add a GPU package yet.** Every library here runs on the CPU. A trial looked at
[ILGPU](https://github.com/m4rs-mt/ILGPU), which compiles C# methods, called kernels, into GPU code. It fits one of our
interfaces well. But the released version does not work with Native AOT, and the next version is not on NuGet.

### What the ILGPU trial covered

| | ILGPU 1.5.3 | ILGPU 2.0 |
| --- | --- | --- |
| Source | [NuGet](https://www.nuget.org/packages/ILGPU/1.5.3), July 2025 | Built from a [commit of December 2026](https://github.com/m4rs-mt/ILGPU/tree/136c544e20928ee8936ae25e32c16bf4d3df2432) |
| Compiles kernels | While the program runs | When you build |
| .NET 11 with JIT compilation | Works | Works if the kernels are in a `net10.0` library written in C# 13. The kernel compiler cannot read a `net11.0` project. |
| Native AOT | Publishes with warnings, then throws `PlatformNotSupportedException` at startup, because it generates code at run time | Works on its CPU backend. OpenCL was not tried. |
| Devices | NVIDIA through CUDA, and OpenCL | The same, with AMD through ROCm and Apple through Metal. For NVIDIA and AMD, the build needs the vendor's compiler or a compile service. |

**No GPU was available.** The kernels ran on Linux x64, on ILGPU's CPU backend and on an OpenCL driver that uses the CPU.
The trial therefore says nothing about speed or rounding on a GPU. It showed this:

* **Random numbers.** Both versions gave the same 400,000 words as `Philox`. By default, version 2.0 lets GPU compilers
  assume that integers never overflow, and `Philox` relies on overflow. Build it with `--signed-overflow Wrap`.
* **Log density.** A logistic log density and its gradient, for 20,000 rows and 16 features, agreed with a loop in C# to
  a relative difference of 1e-14.
* **CPU backend.** That gradient took 20 to 30 ms on ILGPU's CPU backend and 0.8 ms in the loop. Use the backend to find
  faults in kernels. Our own code must stay the CPU path.

### Where a GPU could help

| Work | Expectation |
| --- | --- |
| Log densities of large regression models | Good. The data stays on the GPU, and each step moves only the position and the gradient. In [tests of Stan](https://arxiv.org/abs/1907.01063) against a laptop CPU, logistic regression with four chains ran 10 to 14 times faster for more than a million rows and 10 features. It ran 19 to 30 times faster for 10,000 rows and 2,000 features. |
| Neural training | Good, because `float` is enough. |
| Small models | Poor. Starting each kernel and moving data can cost more than the work itself. |
| Exact Gaussian processes | Not with ILGPU alone. It has no Cholesky factorization, and it does not wrap NVIDIA's cuSOLVER library, which has one. |

Precision limits the rest. Statistical fits here use `double`. A consumer GPU can be slow at it: the
[NVIDIA AD102](https://images.nvidia.com/aem-dam/Solutions/geforce/ada/nvidia-ada-gpu-architecture.pdf) runs `double` at
1/64 of the rate of `float`. [Metal](https://developer.apple.com/metal/Metal-Shading-Language-Specification.pdf) has no
`double`. Ridge and Gaussian process fits also change to exact arithmetic when rounding matters, and that code must stay
on the CPU.

### How it would fit the libraries

| Existing API | Fit |
| --- | --- |
| [`ILogDensity`](../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/ILogDensity.cs) | Best. An adapter can implement it, and `NutsSampler` needs no change. Chains call it at the same time, so each call needs its own queue and buffers. The draws have no parameter names, because names come only from a `CompiledModel`. |
| `DifferentiationPlan<T>` | Good, but later. It has six operations and plans its memory in advance. Its results are views of CPU memory, so a GPU needs its own evaluation type. |
| `Matrix` operations on spans | Poor. Each call would copy its data to the GPU and back. |
| `Kernel` for Gaussian processes | None. Another assembly cannot derive from it. |
| `IRegressor<TModel>` | Possible, within the precision limits above. |

Follow these rules in any design:

* Put it in an adapter assembly of its own. The core libraries must not refer to it.
* Give GPU memory its own types, which the caller creates and disposes. Do not hide a copy inside a span method.
* Let the caller choose the device. Never change the device silently, because the last digits of a result differ.
* Keep the meaning, shape and element type of an operation the same on every device.
* Keep the NUTS sampler on the CPU. Its chains take different numbers of steps. If a GPU runs them together, each waits
  for the slowest, unless the sampler is [rewritten to avoid that](https://arxiv.org/abs/2503.17405).

### When to look again

Look again when ILGPU 2.0 is on NuGet, its compiler reads `net11.0` projects and a user has a model that is too slow on
the CPU. NuGet lists one maintainer for ILGPU, so check its activity too. Then write one logistic `ILogDensity`, and time
it on a real GPU against all cores of a CPU. Go further only if it is faster at the sizes that users have.

If neural training is the main reason, compare [TorchSharp](https://www.nuget.org/packages/TorchSharp) first. It has GPU
operations and automatic differentiation, but it needs the native LibTorch libraries.

## Sharing derivatives

The Bayesian graph evaluates a scalar log density over double positions. It handles scalar/vector operations,
broadcasting, gathers and products with fixed matrices. Neural training needs two variable operands, multidimensional
shapes, reusable batch inputs and mutable optimizer state. Exact GP conditioning at fixed parameters needs no graph.

1. Keep `ILogDensity.Evaluate(position, gradient)` and its rejection behavior stable. The
   [comparison tests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/LossGradientTests.cs) use one
   design for Gaussian and binary logistic models. They compare the negated graph value and
   gradient with [summed Numerics losses](../numerics/Optimization.md#batch-losses), standard
   normal priors and central differences. Both coefficients use the identity transform.
   The [dense layer check](../numerics/test/Axiotypic.Numerics.Tests/Optimization/LossTests.cs)
   covers derivatives of the inputs, weights and shared bias for multiclass logits.
2. The [prototype](../numerics/src/Axiotypic.Numerics.AutomaticDifferentiation/README.md)
   interprets fixed-shape operations with precomputed workspace offsets. A compiled plan can
   serve multiple batches and reverse passes. Tied weights share one parameter slot.
3. [Tests](../numerics/test/Axiotypic.Numerics.AutomaticDifferentiation.Tests) cover repeated gathers, broadcasting,
   shared parameters, random graphs, invalid inputs, parallel execution and directional derivatives. The
   [dense benchmark](../numerics/benchmarks/Differentiation-performance.md) checks `dX = dY Wᵀ`, `dW = Xᵀ dY`
   and the bias gradient against a direct implementation. Use analytic GP gradients before adding general
   solve and Cholesky reverse rules.
4. Measure scalar densities separately before sharing the Bayesian evaluator's operations and rules.
   If the general plan penalizes small densities, retain the specialized evaluator and share the rules.
   The probabilistic frontend owns priors, constraints and sampling. Training owns optimizer state.
   Neither frontend should depend on the other's execution loop.

### First neural training step

Proposed C# and F# calls below use the same types. `batches` supplies owned features `[B,4]` and
integer class labels `[B]`. The network infers input widths once. The last layer returns two logits.

```csharp
var network = Networks.Sequential<float>(4, Layers.Dense(8), Layers.Relu(), Layers.Dense(2));
var options = new FitOptions { Seed = 7 };
var training = network.Train(Losses.CrossEntropyFromLogits(), Optimizers.Adam(0.001), options);
foreach (var batch in batches)
    training.Step(batch);
var predictor = training.Snapshot();
```

```fsharp
let layers = [| Layers.Dense(8); Layers.Relu(); Layers.Dense(2) |]
let network = Networks.Sequential<float32>(4, layers)
let options = FitOptions(Seed = 7UL)
let training = network.Train(Losses.CrossEntropyFromLogits(), Optimizers.Adam(0.001), options)
for batch in batches do
    training.Step(batch) |> ignore
let predictor = training.Snapshot()
```

* Start with a deterministic shuffled batch source, explicit final short batch, dense, bias,
  ReLU, stable squared and cross-entropy losses, SGD and Adam. Expose loss reduction and metric counts.
  A higher-level `Fit` should use the same step with validation, early stopping and progress callbacks.
* A step computes gradients, checks finiteness, clips if requested and applies scheduled updates once per parameter.
  Advance running statistics, random state and step counter consistently. Keep full-batch line search separate from
  stochastic update rules. Share parameter blocks, freezing and convergence diagnostics with GP optimization.
* Add branches, shared layers and multiple heads through explicit inputs and outputs. Require
  train/evaluation tests for dropout and normalization. Scoring snapshots freeze buffers and omit
  training-only operations. Compare one update to hand calculations and overfit a tiny fixed dataset.
  Check an interrupted and resumed run against an uninterrupted one, including the next batch.
* For a Bayesian network, bind selected parameter slots to priors in the optional bridge and
  evaluate the same forward expression for a specified weight draw. Reject incompatible stochastic
  training operations. Test a single linear layer against the analytic Gaussian case first.

## Persistence

Pipelines, sparse models, models for documents or data frames, classifiers, boosted trees and posteriors each use a
format in [Rules for saved files](saved-files.md). A file holds only data, and `Load` creates only the types that it
knows. Training checkpoints are a proposal.

Keep files for prediction, training checkpoints and posteriors separate. Checkpoints add optimizer moments, scheduler
and step state, RNG state, data ordering and batch position. Score-only files exclude them. A GP or nearest-neighbor
predictor may retain observations or information derived from them. Describe retained data before saving. Test a
clean-process reload and prediction in both languages. Require an explicit export capability check for each target
format.

## ML.NET

A [trial project](../learning/src/Axiotypic.MachineLearning.MLNet) moves data and scores between ML.NET and a fitted pipeline.
It is not a package. `Axiotypic.MachineLearning` has no dependency on ML.NET.

**Recommendation: do not publish an adapter yet.** The conversions work, and the scores are equal bit for bit. But ML.NET
cannot save our stage through its public API. [Two files](#what-survives-a-save-and-a-load) do that job, and they need
little code. The [reasons](#why-not-publish-an-adapter) are below.

### What the trial covers

| Item | Result |
| --- | --- |
| Versions | [Microsoft.ML 6.0.0](https://www.nuget.org/packages/Microsoft.ML/6.0.0), a stable release with the MIT license, on .NET 11.0.1 |
| Platforms run for this page | Linux x64, with and without SIMD instructions |
| Platforms in CI | Linux and Windows, each on x64 and Arm64. The tests use only managed code from ML.NET, so none is skipped for want of a native file. |
| Not run | macOS, and trimmed or Native AOT programs. The ML.NET assemblies are not marked as trimmable, and two of them use `System.Reflection.Emit`. |

The [tests](../learning/test/Axiotypic.MachineLearning.MLNet.Tests) show these rules:

* **Reading.** One cursor reads only the columns in use, into batches of a fixed size. The reader copies each row,
  because ML.NET fills the same buffer again. It checks for cancellation before each row. A view need not know its
  number of rows. A fit reads the view once and holds all of its rows.
* **Vectors.** Single and Double vectors with a fixed length work. An entry that a sparse row leaves out is zero. A
  value that is not finite is an error that names the row and the slot.
* **Keys.** ML.NET key 0 is missing and becomes `null`. Key 1 is the first label. Labels must be distinct and non-null.
  The reader refuses keys as numeric features or labels. Turn a key into slots with `OneHotEncoding` or
  `MapKeyToVector` first. A missing key then gives a row of zeros.
* **Least squares and slots.** If every row has a kind, its slots add up to 1. `OrdinaryLeastSquares` has an intercept,
  so it refuses such columns. Ridge accepts them.
* **Labels.** A view made from a matrix keeps Double labels, so a fit to it uses the original targets. The evaluator
  needs Single, and `WithSingleLabel` adds a rounded copy for it. A label that Single cannot hold is an error.
* **Names.** A model uses slots by position. A caller can bind it to the slot names of the training view. The adapter
  then refuses a view with other names, another order or no names before it reads a row. Names must be distinct and
  nonempty.
* **Scores.** `Score` is Single, because the ML.NET regression evaluator needs that type. A score that Single cannot
  hold is an error. The view computes a score when a cursor asks for it, one row at a time, and keeps the other columns
  and the row ids. `Predict` reads batches and gives Double.
* **Stages.** An estimator and a transformer can use public APIs only. They work in an ML.NET pipeline, in
  cross-validation and in a `PredictionEngine`. The constructor of a
  [schema column](https://github.com/dotnet/machinelearning/blob/6eff5ccedce81728c927bfa0155284aadd38531d/src/Microsoft.ML.Core/Data/IEstimator.cs#L62)
  is internal, so the estimator takes its `Score` column from a custom mapping of ML.NET.

### What survives a save and a load

Each test saved in one process and loaded in another. A combination survives if every score has the same bits. The ML.NET
stages before ours were one-hot encoding and concatenation.

| Combination | Save | Load | Survives |
| --- | --- | --- | --- |
| The ML.NET stages in an ML.NET file, and a ridge, least squares or mean pipeline in [its own file](../learning/src/Axiotypic.MachineLearning/README.md#save-and-load-a-pipeline) | Works | The program loads both and appends our stage | Yes |
| Our stage in an ML.NET file: alone, last, or before another ML.NET stage | Our stage throws `NotSupportedException`. The [writer](https://github.com/dotnet/machinelearning/blob/6eff5ccedce81728c927bfa0155284aadd38531d/src/Microsoft.ML.Core/Data/ModelSaveContext.cs) that ML.NET passes has no public members for content. | | No |
| A stage of our own that writes nothing | ML.NET throws `InvalidOperationException` | | No |
| A custom mapping without a contract name | ML.NET throws `InvalidOperationException` | | No |
| A custom mapping with a contract name, which reads our pipeline file, with ML.NET stages on both sides | Works. The ML.NET file holds the contract name and not the pipeline. | Works if the program has the assembly of the mapping, and the mapping finds our file | Yes, on that condition |
| A stage of our own that passes the save to two ML.NET stages: an expression that holds the pipeline as Base64 text, and a custom mapping that reads it | Works, in one file | Works if the program has the assembly of the mapping. It gives the two ML.NET stages, and not our type. | Yes, on that condition |

**The assembly of a mapping.** The ML.NET file holds the full name of that assembly, and
[ML.NET 6.0.0 loads it by that name](https://github.com/dotnet/machinelearning/blob/6eff5ccedce81728c927bfa0155284aadd38531d/src/Microsoft.ML.Transforms/LambdaTransform.cs).
The program need not register it. It must have an assembly of the same name, and of the same version or a newer one.
Otherwise the load fails, even if the program registers another assembly with the same contract name.

To use two files, save each part with its own library. Then put them together:

```csharp
var transforms = context.Model.Load("transforms.zip", out _);
using var file = File.OpenRead("ridge.pipeline");
var stage = new FittedRegressionStage(Pipeline.Load<RidgeRegressionModel>(file));
var scores = transforms.Append(stage).Transform(rows);
```

### Why not publish an adapter

* **The main gain is missing.** An adapter should let one ML.NET file hold a whole model. No public API lets our stage
  write to that file.
* **The ways around it are fragile.** Both mappings fix the input type when they are compiled, and tie each file to an
  assembly name and version. The Base64 text also needs a number column that it does not use.
* **They break our rules for files.** A pipeline file can name only [steps on a closed list](saved-files.md). An ML.NET
  file can name an assembly, and ML.NET loads it.
* **An adapter has a cost.** ML.NET adds six packages, and it would hold us to its releases.

Decide again if someone asks for the adapter, or if ML.NET makes its model writer public. An
[ONNX stage](https://learn.microsoft.com/en-us/dotnet/api/microsoft.ml.onnxcatalog.applyonnxmodel?view=ml-dotnet) is
another way to put a model into one ML.NET file. This trial did not test it.

A published adapter would also need several cursors with stable row ids, binary classification with `PredictedLabel` and
`Probability`, and a measured cost for each row.

## ONNX

Treat [graph interchange](https://onnx.ai/onnx/repo-docs/IR.html) and
[ONNX Runtime execution](https://onnxruntime.ai/docs/get-started/with-csharp.html) as separate features.

| Direction | Scope | Boundary test |
| --- | --- | --- |
| Export | Lower a fitted numeric scaler and ridge to standard-domain `Sub`, `Div`, [`MatMul`](https://onnx.ai/onnx/operators/onnx__MatMul.html) and `Add`. Next add `Sigmoid` for logistic probabilities and `Relu` for dense networks. | Run the exported file in an independent CPU runtime. Test one row, many rows, constant columns and extreme values. |
| Score external files | Optional ONNX Runtime adapter with a reusable session, explicit input and output names and owned [`OrtValue` lifetimes](https://onnxruntime.ai/docs/tutorials/csharp/basic_csharp.html) | Take an independently produced model, validate names, types and dimensions, dispose outputs and compare with recorded scores. This path adds native binaries. |
| Import for managed scoring | Later recognize the documented subset of graphs and lower it to the existing kernels | Test an independently authored graph and a round trip. Reject unsupported domains, opsets, external data, control flow and dynamic features before execution. |

Start interoperability tests with IR 8 and default-domain opset 13. The [export trial](#export-trial) uses both.
Confirm [version compatibility](https://onnxruntime.ai/docs/reference/compatibility.html) for the selected packages and
record the actual tested versions, CPU architectures and operators. Use input `[N,P]`, center and scale `[P]`, weights
`[P,1]`, bias `[1]` and output `[N,1]`. Flatten the final axis explicitly in the adapter. Support a variable batch
size with fixed feature order. Check binary64 first, then an explicit binary32 profile for consumers requiring it. For
the small well-conditioned fixtures start with absolute plus relative tolerances of `1e-12` and `1e-5` respectively
and test threshold decisions separately.

Run the same rows through native prediction, reloaded prediction, ML.NET conversion and ONNX
Runtime. Check individual intermediates before folding transforms into weights. If an encoder, GP
uncertainty query, custom operator or preprocessing step is unsupported, identify it and stop export.
An explicitly requested numeric-only submodel must describe the encoded input it requires.
Keep training graphs, posterior draws and arbitrary ONNX execution outside this interchange subset.

### Export trial

[`Axiotypic.MachineLearning.Onnx`](../learning/src/Axiotypic.MachineLearning.Onnx/OnnxExporter.cs) exports a
standardizer and a ridge model as one graph, in double or single precision. It has no package. The usual call takes
`FittedPipeline<RidgeRegressionModel>`, so a pipeline with another model does not compile. An overload takes
`FittedPipeline<IRegressionModel>`, for a loaded pipeline, and checks the model when it runs. The
[tests](../learning/test/Axiotypic.MachineLearning.Onnx.Tests/OnnxExporterTests.cs) compare the pipeline, a copy that
was saved and loaded, and the graph in ONNX Runtime.

| Tried | Version or platform |
| --- | --- |
| Format | IR version 8, opset 13 of the standard domain. Operators `Sub`, `Div`, `MatMul` and `Add` |
| Runtime | `Microsoft.ML.OnnxRuntime` 1.32.0 on the CPU, with all graph optimizations and with none |
| Independent check | `onnx` 1.24.0 for Python, with its full checker and its reference evaluator. See the [script](../learning/test/Axiotypic.MachineLearning.Onnx.Tests/ReferenceValues/README.md). |
| Platform of the results below | Linux x64 |
| Other platforms | The runtime package has native files for Windows and Linux on x64 and Arm64, and for macOS on Arm64. It has none for macOS on x64 or for Linux with musl, so the tests skip there. |

**Shape of the graph.** The input is `features`, `[N,P]`, and the output is `predictions`, `[N,1]`. The graph repeats the
operations of the standardizer in the same order. It has a second `Sub` if one number cannot hold the mean, and a `Div`
before the first `Sub` if a scale is subnormal. A single precision graph nearly always has the second `Sub`, because
rounding a large mean would otherwise move every standardized value.

**Protobuf.** The exporter writes the bytes itself, with an encoder of about 50 lines. An ONNX file needs only two of
the encodings in protobuf. `Google.Protobuf` would add a dependency and a large generated file for the same bytes.

#### What agreed

The error is `|graph - pipeline| / (1 + |pipeline|)`. For a single precision graph, the pipeline gets the same rounded
rows. The loaded copy gave the same bits as the original.

| Cases | Largest error, double | Largest error, single |
| --- | --- | --- |
| Limit | 1e-12 | 1e-5 |
| 1, 5 and 10,000 rows of four features | 1.4e-16 | 7.4e-8 |
| Some or all columns constant | 0 | 6.2e-8 |
| Extreme values | 1.9e-16 | 9.1e-8 |

A case is extreme if a value lies close to a limit of the number format:

* a mean of 2⁵³ with a scale near 2, or 2²⁴ in single precision
* scales from subnormal numbers up to about 1e307, or from about 1e-36 to 1e37 in single precision
* targets of 1e-300 and 1e300, or 1e-36 and 1e36 in single precision. For small targets, the 1 in the error becomes the
  size of the targets.
* rows 1e150 scales from the mean, or 1e18 in single precision

These cases stay within the limits because the terms of each prediction do not cancel.

#### What did not agree

| Case | Pipeline | Graph |
| --- | --- | --- |
| Terms that cancel | Solves again with exact arithmetic | Can keep a rounding error in proportion to the terms, not the result. On x64, with terms near 2e6 and a result of 1, the error was 1.2e-10. With terms near 2.5e30, it was 1.4e14. On Arm64 the first error was 0, because the products rounded to values that cancel exactly. |
| A slope that a double cannot hold in full, because it is subnormal or rounds to zero | Keeps the fraction | Uses the rounded slope. The error is at most 2⁻⁵¹ for each feature, which matters only if the targets are tiny. For the targets ±4.9e-324 and a row at 2¹⁰²³, the pipeline gave 1.5e-16 and the graph gave 0. |
| A prediction that overflows | Throws | Gives an infinity |
| A row so far from the mean that the subtraction overflows | Scales first and gives a finite result | Gives an infinity or NaN |
| A NaN in the input | Throws | Gives NaN |
| A mean with more digits than two numbers in single precision can hold | Keeps the digits | Loses them. With a mean of 1.4e-42, a scale of 4.7e-38 and a slope of 5e9, the prediction for a row near the mean was 0 instead of -37. |
| Rows that differ by less than single precision can hold | Tells them apart | Gives them one prediction, because the caller rounded them |

The exporter refuses ordinary least squares, the mean model, a nested pipeline and any other model. It also refuses
single precision if a mean, scale or coefficient does not fit, or is not zero but would round to zero. In either
precision, it refuses a saved unit multiplier whose reciprocal it cannot store. Each message names the step, and nothing
is exported.

#### Recommendation

Do not publish the exporter yet. The approach works, and a small package without native files is possible. These points
come first:

1. **A user who needs it.** The trial covers one kind of model. The native file already covers other .NET programs.
2. **A public way to read the standardizer.** The exporter reads internal state, because the public means and scales are
   rounded. Two packages must not share internal members, since their versions could differ. Put the exporter in
   `Axiotypic.MachineLearning`, or make that state public.
3. **A documented difference.** A user must know that the graph has no exact solve and no checks. A graph cannot report
   an error, so a caller must check the input and the output.

When someone needs it, publish double precision first. Offer single precision only to a caller that asks for it.

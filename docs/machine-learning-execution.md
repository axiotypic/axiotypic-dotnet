# Managed execution and integration

[Plan and workstreams](machine-learning-plan.md) · [API](machine-learning-api.md) · [Gaussian processes](gaussian-processes.md)

## Dependency direction

Keep CPU training, scoring and model loading usable in a .NET process without a Python installation,
native BLAS, a device runtime or an ML.NET context. Use the [pinned SDK](../global.json),
[net11.0 and AOT checks](../Directory.Build.props) and
[central tensor package](../Directory.Packages.props). Treat these as proposed boundaries.
Create an assembly when it has a tested consumer or isolates an optional dependency.

| Proposed component | Direct dependencies and responsibility |
| --- | --- |
| `Axiotypic.Numerics` | Numerical primitives, reusable matrix operations, solver diagnostics and the [shared stream registry](#random-streams). The [optimizers](../numerics/Optimization.md) include parameter blocks, SGD and Adam in `Axiotypic.Numerics.Optimization`. |
| `Axiotypic.Numerics.GaussianProcesses` | Numerics. Stream D owns kernels, spectral densities, basis evaluation and spectral scaling for both Bayesian and Learning. |
| [`Axiotypic.Numerics.AutomaticDifferentiation`](../numerics/src/Axiotypic.Numerics.AutomaticDifferentiation/README.md) | Numerics. Stream E's development assembly implements dense operation plans and reverse-mode rules. |
| `Axiotypic.Learning` | Numerics. Plans, fitted transforms, estimators, evaluation, CPU options and native model state. Use L-BFGS for penalized logistic regression. |
| `Axiotypic.Learning.GaussianProcesses` | Learning, Numerics and Numerics.GaussianProcesses. Conditioning, approximation algorithms, diagnostics and probabilistic predictions. Use L-BFGS and L-BFGS-B for hyperparameter fitting. |
| `Axiotypic.Learning.Neural` | Learning, Numerics and Numerics.AutomaticDifferentiation. Layers, batches, training steps, inference snapshots and checkpoints. |
| `Axiotypic.Learning.Modeling` | Learning and Modeling. Bind named feature recipes. Adapt schema-aware fits from `Axiotypic.Numerics.Regression`. |
| `Axiotypic.Learning.Bayesian` | Learning, Bayesian and the requisite model packages. Map priors, posterior predictions and compatible parameters. |
| `Axiotypic.Learning.FSharp` | Learning and FSharp.Core. Optional functional helpers. Keep direct F# access to all extensions. |
| `Axiotypic.Learning.MLNet`, `.Onnx`, `.OnnxRuntime` | Separate adapters for ML.NET, ONNX graph interchange and optional runtime execution. Only the last needs ONNX Runtime. |

Place the two numerical extensions in `numerics/src/`. Each references the base library.
Keep all Numerics projects free of Learning and Bayesian dependencies. Bayesian calls the
numerical GP operations directly for curves and can use the optimizers for MAP estimation.
Only the optional Learning bridge needs both model families.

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
* Use [generic math](https://learn.microsoft.com/en-us/dotnet/standard/generics/math) with the narrowest
  operation constraints. Use `INumberBase<T>` and checked conversion at numeric input boundaries,
  `IFloatingPointIeee754<T>` for kernels needing IEEE floating-point operations and narrower
  interfaces for simple arithmetic. Checked conversion can still round. Document the tested types
  separately from the generic constraint.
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
* Add compressed sparse rows once high-dimensional inputs justify them. Require sorted column
  indices and explicit duplicate and zero rules. Centering can destroy sparsity. Offer scale-only
  transforms, report conversion costs and refuse implicit unbounded densification.

## Parallel execution

Pass an immutable execution policy and cancellation token per call. Use one worker and memory budget
for the entire operation. Prefer independent folds, candidates, trees or chains. For a single large fit,
assign disjoint matrix or kernel tiles to workers. Give each child a share of the budget or run it
serially. Do not enable nested unrestricted `Parallel.For` calls. Benchmark the serial crossover for
each kernel. Stop on cancellation between batches, blocks or iterations and reclaim rented buffers.

A [ref struct](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/ref-struct)
cannot safely be kept in a task closure. Partition owned arrays, memory or tensors. Construct spans
inside each worker. Run borrowed span calls synchronously, or copy to owned scratch under an explicit
policy. Keep prediction scratch private. Offer workspace sizing and caller-provided buffers where
profiling warrants it. Bound prefetch, return rentals in `finally` and never expose a pool buffer
through a fitted object.

Keep fixed logical blocks and a fixed merge order in deterministic mode. Repeatable draws and
splits do not guarantee bitwise floating-point agreement across hardware or runtime versions.

### Random streams

Use `FitOptions.Seed` as the single seed for a Learning run. Validation passes the same options
to splitting and training. Standalone fits and neural training take the same options. When the
seed is omitted, generate it once at the outer call and record it with the results.

[PhiloxStreams](../numerics/src/Axiotypic.Numerics/PhiloxStreams.cs) owns the versioned operation
registry and validates each field. [Bayesian inference](../bayesian/src/Axiotypic.Bayesian/InferenceStreams.cs)
uses the same factory and keeps its original replay vectors. K-fold validation uses the split
operation once per run and reports its seed. Assign each new operation a permanent ID.

| Field | Bayesian | Learning |
| --- | --- | --- |
| Seed bits 0–63 | User seed | `FitOptions.Seed` |
| Bits 64–95 | Update number | Run index, zero for the initial run |
| Bits 96–127 | Fit 1, update 2, move 3, prior 4, predict 5, resample 6, update prediction 7, new-group draws 8, new-group observation noise 9, Gaussian process predictions 10 | Split 256. Proposed initialization 257, shuffle 258, bootstrap 259, dropout 260 |
| Philox child index | Chain or prediction row | Stable logical job index within the operation |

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

Publish results before enabling a fast path by default. Avoid wall-clock pass/fail tests on shared CI.
Add allocation and correctness tests for steady-state hot paths. Run trimmed and
[Native AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/) smoke consumers
for the managed core. The root build sets `IsAotCompatible` on libraries. Test each adapter in a
trimmed and AOT-published consumer before claiming support. If a dependency prevents support,
set `IsAotCompatible` to `false` only in the affected adapter project, document the specific blocker
there and publish the tested deployment modes. Keep the core checks enabled.

For future GPUs keep operation semantics, shape and dtype independent of CPU scheduling. Revisit
buffer placement, transfers, asynchronous completion and precision together once real workloads
justify it.

## Sharing derivatives

The Bayesian graph evaluates a scalar log density over double positions.
It handles scalar/vector operations, broadcasting, gathers and products with fixed matrices.
Neural training needs two variable operands, multidimensional shapes, reusable batch inputs and mutable
optimizer state. Exact GP conditioning at fixed parameters needs no graph.

1. Keep `ILogDensity.Evaluate(position, gradient)` and its rejection behavior stable. The
   [comparison tests](../bayesian/test/Axiotypic.Bayesian.Tests/LossGradientTests.cs) use one
   design for Gaussian and binary logistic models. They compare the negated graph value and
   gradient with [summed Numerics losses](../numerics/Optimization.md#batch-losses), standard
   normal priors and central differences. Both coefficients use the identity transform.
   The [dense layer check](../numerics/test/Axiotypic.Numerics.Tests/Optimization/LossTests.cs)
   covers derivatives of the inputs, weights and shared bias for multiclass logits.
2. The [prototype](../numerics/src/Axiotypic.Numerics.AutomaticDifferentiation/README.md)
   interprets fixed-shape operations with precomputed workspace offsets. A compiled plan can
   serve multiple batches and reverse passes. Tied weights share one parameter slot.
3. [Tests](../numerics/test/Axiotypic.Numerics.AutomaticDifferentiation.Tests) cover repeated gathers,
   broadcasting, shared parameters, invalid inputs, parallel execution and directional derivatives.
   The [dense benchmark](../numerics/benchmarks/Differentiation-performance.md) checks
   `dX = dY Wᵀ`, `dW = Xᵀ dY` and the bias gradient against a direct implementation.
   Use analytic GP gradients before adding general solve and Cholesky reverse rules.
4. Measure scalar densities separately before sharing the Bayesian evaluator's operations and rules.
   If the general plan penalizes small densities, retain the specialized evaluator and share the rules.
   The probabilistic frontend owns priors, constraints and sampling. Training owns optimizer state.
   Neither frontend should depend on the other's execution loop.

### First neural training step

Proposed C# and F# calls below use the same types. `batches` supplies owned features `[B,4]` and
integer class labels `[B]`. The network infers input widths once. The last layer returns two logits.

```csharp
var network = Networks.Sequential<float>(4, Layers.Dense(8), Layers.Relu(), Layers.Dense(2));
var options = new FitOptions(seed: 7);
var training = network.Train(Losses.CrossEntropyFromLogits(), Optimizers.Adam(0.001), options);
foreach (var batch in batches)
    training.Step(batch);
var predictor = training.Snapshot();
```

```fsharp
let layers = [| Layers.Dense(8); Layers.Relu(); Layers.Dense(2) |]
let network = Networks.Sequential<float32>(4, layers)
let options = FitOptions(seed = 7)
let training = network.Train(Losses.CrossEntropyFromLogits(), Optimizers.Adam(0.001), options)
for batch in batches do
    training.Step(batch) |> ignore
let predictor = training.Snapshot()
```

* Start with a deterministic shuffled batch source, explicit final short batch, dense, bias,
  ReLU, stable squared and cross-entropy losses, SGD and Adam. Expose loss reduction and metric counts.
  A higher-level `Fit` should use the same step with validation, early stopping and progress callbacks.
* A step computes gradients, checks finiteness, clips if requested and applies scheduled updates
  once per parameter. Advance running statistics, random state and step counter consistently.
  Keep full-batch line search separate from stochastic update rules. Share parameter blocks, freezing
  and convergence diagnostics with GP optimization.
* Add branches, shared layers and multiple heads through explicit inputs and outputs. Require
  train/evaluation tests for dropout and normalization. Scoring snapshots freeze buffers and omit
  training-only operations. Compare one update to hand calculations and overfit a tiny fixed dataset.
  Check an interrupted and resumed run against an uninterrupted one, including the next batch.
* For a Bayesian network, bind selected parameter slots to priors in the optional bridge and
  evaluate the same forward expression for a specified weight draw. Reject incompatible stochastic
  training operations. Test a single linear layer against the analytic Gaussian case first.

## Persistence

Version a data-only native format. Store schema, transform order, learned constants, class order,
dtype, shapes and model state. Start with an explicit manifest and named tensor payloads. Reject
unsupported versions, unknown steps, inconsistent dimensions, excessive lengths and arbitrary
type activation. Load only registered implementations. Test truncation and forward incompatibility.

Separate scoring snapshots, resumable training checkpoints and posterior archives. Checkpoints add
optimizer moments, scheduler and step state, RNG state, data ordering and batch position. Score-only
files exclude them. A GP or nearest-neighbor predictor may retain observations or information derived
from them. Describe retained data before saving. Test a clean-process reload and prediction in both
languages. Require an explicit export capability check for each target format.

## ML.NET

A [trial project](../learning/src/Axiotypic.Learning.MLNet) moves data and scores between ML.NET and a fitted pipeline.
It is not a package. `Axiotypic.Learning` has no dependency on ML.NET.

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

The [tests](../learning/test/Axiotypic.Learning.MLNet.Tests) show these rules:

* **Reading.** One cursor reads only the columns in use, into batches of a fixed size. The reader copies each row,
  because ML.NET fills the same buffer again. It checks for cancellation before each row. A view need not know its
  number of rows. A fit reads the view once and holds all of its rows.
* **Vectors.** Single and Double vectors with a fixed length work. An entry that a sparse row leaves out is zero. A
  value that is not finite is an error that names the row and the slot.
* **Keys.** ML.NET key 0 is a missing key, and becomes `null`. Key 1 is the first label. A key is not a quantity, so
  the reader refuses a key as a feature or a label. Turn it into slots with `OneHotEncoding` or `MapKeyToVector` first.
  A missing key then gives a row of zeros.
* **Least squares and slots.** If every row has a kind, its slots add up to 1. `OrdinaryLeastSquares` has an intercept,
  so it refuses such columns. Ridge accepts them.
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
| The ML.NET stages in an ML.NET file, and a ridge, least squares or mean pipeline in [its own file](../learning/src/Axiotypic.Learning/README.md#save-and-load-a-pipeline) | Works | The program loads both and appends our stage | Yes |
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
`Probability`, slot names that are checked against the training columns, and a measured cost for each row.

## ONNX

Treat [graph interchange](https://onnx.ai/onnx/repo-docs/IR.html) and
[ONNX Runtime execution](https://onnxruntime.ai/docs/get-started/with-csharp.html) as separate features.

| Direction | Initial scope | Boundary test |
| --- | --- | --- |
| Export | Lower a fitted numeric scaler and ridge to standard-domain `Sub`, `Div`, [`MatMul`](https://onnx.ai/onnx/operators/onnx__MatMul.html) and `Add`. Next add `Sigmoid` for logistic probabilities and `Relu` for dense networks. | Run the exported file in an independent CPU runtime. Test one row, many rows, constant columns and extreme values. |
| Score external files | Optional ONNX Runtime adapter with a reusable session, explicit input and output names and owned [`OrtValue` lifetimes](https://onnxruntime.ai/docs/tutorials/csharp/basic_csharp.html) | Take an independently produced model, validate names, types and dimensions, dispose outputs and compare with recorded scores. This path adds native binaries. |
| Import for managed scoring | Later recognize the documented subset of graphs and lower it to the existing kernels | Test an independently authored graph and a round trip. Reject unsupported domains, opsets, external data, control flow and dynamic features before execution. |

Start interoperability tests with IR 8 and default-domain opset 13 as a candidate profile.
Confirm [version compatibility](https://onnxruntime.ai/docs/reference/compatibility.html) for the
selected packages and record the actual tested versions, CPU architectures and operators.
Use input `[N,P]`, center and scale `[P]`, weights `[P,1]`, bias `[1]` and output `[N,1]`.
Flatten the final axis explicitly in the adapter. Support a variable batch size with fixed feature
order. Check binary64 first, then an explicit binary32 profile for consumers requiring it.
For the small well-conditioned fixtures start with absolute plus relative tolerances of `1e-12`
and `1e-5` respectively and test threshold decisions separately.

Run the same rows through native prediction, reloaded prediction, ML.NET conversion and ONNX
Runtime. Check individual intermediates before folding transforms into weights. If an encoder, GP
uncertainty query, custom operator or preprocessing step is unsupported, identify it and stop export.
An explicitly requested numeric-only submodel must describe the encoded input it requires.
Keep training graphs, posterior draws and arbitrary ONNX execution outside this interchange subset.

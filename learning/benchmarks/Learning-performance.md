# Regression and Gaussian process benchmarks

Unless a section says otherwise, these are single-worker measurements from 23 December 2026 on a shared
virtual machine (four cores of an Intel Xeon at 2.1 GHz, Linux, .NET SDK 11.0.101 and .NET 11.0.1). Each case used
three launches, each with five warmup iterations and ten measurement iterations targeting 200 ms each. No build or
test ran at the same time, but the host is shared, and some cases varied a lot between iterations. Compare the
medians, because a few slow iterations raise some of the means.

Use longer runs on the target hardware before deciding when to parallelize.

The [regression tree comparison](Regression-tree.md) measures training time and peak memory against LightGBM on Arm64.
The [large comparison](Large-trees.md) does so for boosted trees on 33.5 million rows.
The [principal components comparison](PrincipalComponents.md) measures them against a fit from the covariance matrix.
The [elastic net study](Elastic-net.md) compares held-out error, time and memory with ridge.

## Standardized ridge

[RegressionBenchmarks](Axiotypic.MachineLearning.Benchmarks/RegressionBenchmarks.cs) generates eight contiguous
double-precision features per row using Philox seed 42. FitRidge uses the raw features. FitPipeline learns the column
means and population scales, transforms the matrix and fits ridge. Both use penalty 3. Prediction reuses the fitted
pipeline and scores the full input batch. The scaler uses compensated summation for the means. Ridge scores the
intercept and features together with a tensor dot product and a single scratch row reused across the batch.

| Method | Training rows | Mean (µs) | Median (µs) | StdDev (µs) | Allocated (bytes) |
| --- | ---: | ---: | ---: | ---: | ---: |
| FitStandardizer | 32 | 1.5 | 1.5 | 0.2 | 248 |
| FitRidge | 32 | 38.9 | 37.6 | 7.8 | 15552 |
| FitPipeline | 32 | 38.8 | 39.2 | 4.6 | 18456 |
| Predict | 32 | 3.4 | 3.3 | 0.9 | 280 |
| PredictInto | 32 | 2.4 | 2.5 | 0.4 | 0 |
| FitStandardizer | 1024 | 34.6 | 34.7 | 5.4 | 248 |
| FitRidge | 1024 | 520.3 | 505.4 | 68.0 | 166672 |
| FitPipeline | 1024 | 678.3 | 659.0 | 109.4 | 232856 |
| Predict | 1024 | 77.8 | 79.0 | 12.5 | 8216 |
| PredictInto | 1024 | 79.2 | 74.5 | 19.9 | 0 |

At 1,024 rows, `PredictInto` took about 75 µs and allocated no managed memory after warmup. All eight columns here vary
and are distinct, and the intercept is unpenalized. The fit writes the observation and penalty rows into the scaled QR
design. It checks the provisional coefficients and fitted training rows for cancellation.

For `n` rows and `p` varying groups, the fit splits the representative columns and the targets into significands
and exponents. They occupy rented buffers of 10 bytes per value. Computing exact products adds O(np²) work. If
`FitOptions.MaxDegreeOfParallelism` is above 1, the workers share these products once `n × p²` reaches 131,072. The
rest of the fit, including QR, runs on one thread. A model with unrefined slopes retains O(p²) sums and products for
predictions that need higher precision. It caches the refined coefficients and releases the products once every block is
solved exactly. This benchmark does not exercise the first retry or the exact fallback for a wide block.

For a block of `k` connected effects, including any large ones, the fit can form
O(k²) exact entries and perform O(k³) elimination steps. The size of the integers
can also grow with `k`. [The wider block solver](../../docs/machine-learning-api.md#numerical-choices-that-change-the-answer)
tries iterative refinement first to limit this cost.

The fitted standardizer stores an optional reference for columns with subnormal spreads,
which adds eight bytes on x64. Only those fits need the additional scaling arrays.

## Linear SHAP

[LinearShapBenchmarks](Axiotypic.MachineLearning.Benchmarks/LinearShapBenchmarks.cs) fits standardized ridge with
penalty 1 on 16 reference rows. The training matrix repeats eight distinct columns to keep the fit small. Each column
has its own slope and gets a separate contribution. Philox with seed 42 supplies the training values and new query
values.

Each timed call applies the fitted standardizer, scores both matrices, computes the reference means and returns all
contributions and predictions. Setup fits the model and checks that the starting value plus the contributions matches
each prediction to within 10⁻¹². All queries in a call share the same reference calculation.

```sh
dotnet run --project learning/benchmarks/Axiotypic.MachineLearning.Benchmarks -c Release -- \
  --filter '*LinearShapBenchmarks*' --launchCount 1 --warmupCount 3 --iterationCount 7 --iterationTime 200
```

Both runs on 27 December 2026 used an Apple M3 Max on macOS Arm64, .NET SDK 11.0.101 and .NET 11.0.1.
Each run used one launch per case, three warmup iterations and seven measured iterations targeting 200 ms each.
Other work shared the machine. For one query with 64 columns, the first run took about four times as long as the second.
Both runs reported the same managed allocations to the precision shown. All figures are per call.

| Columns | Queries | First mean (µs) | Second mean (µs) | Allocated (KiB) |
| ---: | ---: | ---: | ---: | ---: |
| 8 | 1 | 10.74 | 4.18 | 2.13 |
| 8 | 64 | 71.06 | 19.01 | 9.56 |
| 64 | 1 | 67.60 | 16.85 | 12.41 |
| 64 | 64 | 334.88 | 117.93 | 68.41 |
| 512 | 1 | 420.45 | 155.26 | 94.66 |
| 512 | 64 | 3,503.57 | 2,574.29 | 539.42 |

## Sampled SHAP

[PermutationShapBenchmarks](Axiotypic.MachineLearning.Benchmarks/PermutationShapBenchmarks.cs) explains one predicted
probability from logistic regression with eight columns and 16 reference rows. Setup fits the model and checks the
number of predictions and the sum of contributions against the fitted probability within 10⁻¹². The timed call
includes all predictions, order generation with seed 42, contributions and any standard errors.

```sh
dotnet run --project learning/benchmarks/Axiotypic.MachineLearning.Benchmarks -c Release -- \
  --filter '*PermutationShapBenchmarks*' --launchCount 1 --warmupCount 3 --iterationCount 7 --iterationTime 200
```

The run on 27 December 2026 used an Apple M3 Max on macOS Arm64, .NET SDK 11.0.101 and .NET 11.0.1.
Each case used one launch, three warmup iterations and seven measured iterations targeting 200 ms each.

| Pairs | Worker limit | Rows scored | Mean (µs) | Allocated (KiB) |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 1 | 241 | 7.19 | 4.20 |
| 1 | 4 | 241 | 7.16 | 4.20 |
| 8 | 1 | 1,809 | 46.68 | 13.63 |
| 8 | 4 | 1,809 | 20.88 | 22.82 |
| 64 | 1 | 14,353 | 360.02 | 88.45 |
| 64 | 4 | 14,353 | 160.89 | 128.16 |

Every call scores 17 rows once and another 224 per pair. A single pair uses one worker at either limit.
At 64 pairs, four workers took about 45% of the time and allocated about 45% more than one worker on this machine.
Each worker reuses a batch buffer. Allocations count all managed memory allocated over the call, including new
random streams and scheduling costs. They do not measure peak memory.

## Compare SHAP methods

[ShapComparison](Axiotypic.MachineLearning.Benchmarks/ShapComparison.cs) fits one logistic regression per width with
a penalty of 1. The 16 training rows are also the reference. Each column is a separate input. Philox with seed 42
generates the inputs and one new query. A row has label 1 if the first two columns sum to more than 1, otherwise 0.
Each call explains the same query on the specified scale. Sampling uses seed 42 and one worker.

Run this command from the repository root six times. Each invocation measures repeated calls in a new process.

```sh
dotnet run --project learning/benchmarks/Axiotypic.MachineLearning.Benchmarks -c Release -- --shap
```

The runs on 28 December 2026 used an Apple M3 Max on macOS Arm64, .NET SDK 11.0.101 and .NET 11.0.1.
They used the Release JIT defaults with `DOTNET_PROCESSOR_COUNT=4`. Each process checks the prediction sum to
within 1e-12, then doubles the warmup batch until it takes at least 100 ms. For each case it reports the median
of nine more batches at that size, divided by the call count. The table gives the median across processes and
the range of their times. Builds and tests shared the machine. Use the score counts to compare prediction work.
The times varied too much to infer speed differences between methods with overlapping ranges.

| Inputs | Scale | Method | Rows scored | Array bytes | Allocated bytes | Median (µs) | Range (µs) |
| ---: | --- | --- | ---: | ---: | ---: | ---: | ---: |
| 8 | Log odds | Exact | 4,081 | 3,436 | 26,496 | 566.56 | 276.57 to 2365.18 |
| 8 | Log odds | Linear | 17 | 620 | 1,296 | 9.63 | 1.37 to 17.32 |
| 8 | Probability | Exact | 4,081 | 3,436 | 26,496 | 351.31 | 176.24 to 2354.73 |
| 8 | Probability | 8 pairs | 1,809 | 2,004 | 13,920 | 354.37 | 300.98 to 785.06 |
| 8 | Probability | 64 pairs | 14,353 | 2,004 | 90,528 | 2214.75 | 386.32 to 3039.12 |
| 64 | Log odds | Linear | 17 | 3,980 | 5,552 | 112.72 | 61.82 to 199.23 |
| 64 | Probability | 8 pairs | 16,145 | 14,996 | 558,250 | 3693.33 | 919.20 to 10460.92 |
| 64 | Probability | 64 pairs | 129,041 | 14,996 | 4,348,032 | 77107.00 | 7333.70 to 114006.27 |

Array bytes give the peak budget for working arrays and the result. Before timing, the program finds the smallest
`ShapLimits.MaxBytes` that allows each call. This excludes object headers, caller data and storage inside the model.
These measurements predate the use of running totals by subset size and the retention of rounding remainders in
sampled orders. At 64 inputs both sampled calls used 13,448 bytes of working space and 1,548 bytes for the result.
The result holds column indices and offsets, the prediction, contributions and standard errors. Allocated bytes
count all managed allocations on the calling thread during a call, including short-lived objects in the predictor.
Increasing the pair count can raise that total while the same working arrays serve every pair.

### Accuracy on the same query

At eight inputs, linear and enumerated contributions differed by at most 1.388e-17 on the log odds scale.
The table compares sampled probability contributions with enumeration. It gives the largest absolute difference
and largest estimated standard error across inputs. They can belong to different inputs. At 64 inputs,
enumeration would need `2^64` subsets, so only the estimates are available.

| Inputs | Pairs | Largest absolute difference | Largest standard error |
| ---: | ---: | ---: | ---: |
| 8 | 8 | 1.628e-4 | 1.922e-4 |
| 8 | 64 | 1.183e-4 | 6.503e-5 |
| 64 | 8 | Unavailable | 7.711e-4 |
| 64 | 64 | Unavailable | 2.331e-4 |

At eight inputs, 64 pairs scored more rows than enumeration and still had some error. At 64 inputs the larger
sample reduced the largest estimated standard error at the same array budget. These errors measure variation
from the random orders for a fixed model, reference and query. They are estimates, so a difference can exceed
its standard error. See [how to choose a method](../src/Axiotypic.MachineLearning.Explainability/README.md#choose-a-method).

## Sparse ridge

[SparseRidgeBenchmarks](Axiotypic.MachineLearning.Benchmarks/SparseRidgeBenchmarks.cs) fits the same 2,000 rows with
`Regressors.Ridge` from a dense tensor and with `Regressors.SparseRidge` from a sparse matrix. The setup checks that the
slopes agree to 10⁻⁶. Both use penalty 1, and the sparse fit uses its default tolerance.

These figures are indicative only. They come from a shared virtual machine (four cores of an Intel Xeon at 2.3 GHz,
Linux, .NET 11.0.1), with one launch, two warmup iterations and ten measurement iterations.

| Features | Not zero | Dense mean (ms) | Sparse mean (ms) | Dense allocated (KiB) | Sparse allocated (KiB) |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 50 | 1% | 4.9 | 0.21 | 1728 | 51 |
| 50 | 10% | 7.8 | 0.39 | 1768 | 51 |
| 50 | 100% | 11.8 | 2.3 | 1776 | 51 |
| 500 | 1% | 516.2 | 1.1 | 23793 | 81 |
| 500 | 10% | 564.0 | 4.7 | 27777 | 81 |
| 500 | 100% | 1,056.1 | 51.0 | 28744 | 81 |

The sparse fit was faster in every case, even with no zeros, but the two do different work. The dense fit does not stop
at a tolerance. It also keeps exact sums, so that it can predict accurately when large terms cancel. The columns here
are independent and on one scale, so the sparse fit needs few iterations. Its time grows with the number of iterations,
which similar columns or a smaller penalty can raise many times over.

[WideSparseRidgeBenchmarks](Axiotypic.MachineLearning.Benchmarks/WideSparseRidgeBenchmarks.cs) has the shape of a small
collection of documents: 10,000 rows, 100,000 columns and 839,391 entries, with a few common columns and many rare ones.
A dense tensor would need 8 GB.

| Method | Penalty | Iterations | Mean (ms) | StdDev (ms) | Allocated (bytes) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Fit | 0.1 | 206 | 808.2 | 56.1 | 7840608 |
| Fit | 1 | 138 | 552.1 | 23.6 | 7840608 |
| Fit | 10 | 58 | 255.7 | 12.8 | 7840608 |
| PredictInto | 0.1 | | 1.2 | 0.1 | 0 |
| PredictInto | 1 | | 1.1 | 0.2 | 0 |
| PredictInto | 10 | | 1.0 | 0.05 | 0 |

## Exact Gaussian process

[GaussianProcessBenchmarks](Axiotypic.MachineLearning.Benchmarks/GaussianProcessBenchmarks.cs) fits a sine curve on a
one-dimensional grid with squared exponential variance 1, length scale 0.2 and noise variance 0.01. Fitting uses scaled
diagonal pivoting. Prediction reuses the training factor and evaluates 64 queries. PredictInto computes only the mean.
PredictLatent also solves for the marginal variances. [Another trial](LengthScale.md) times a search for the length scale.

| Method | Training rows | Mean (µs) | Median (µs) | StdDev (µs) | Allocated (bytes) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Fit | 32 | 35.7 | 37.3 | 10.1 | 20392 |
| PredictInto | 32 | 34.4 | 32.0 | 9.0 | 0 |
| PredictLatent | 32 | 81.3 | 73.9 | 21.1 | 1112 |
| Fit | 256 | 2,068.5 | 2,041.0 | 375.1 | 1059061 |
| PredictInto | 256 | 227.9 | 225.9 | 47.0 | 0 |
| PredictLatent | 256 | 1,235.0 | 1,154.0 | 402.0 | 1112 |

In the ridge and Gaussian process benchmarks above, warmed-up `PredictInto` reused a caller-supplied output buffer and
rented scratch storage. These measurements exclude the first rental. Extreme scales and severe cancellation can require
temporary integer storage. With noise variance 0.01 the squared exponential benchmark does not exercise the additional
solves used to refine a nearly canceled mean or posterior covariance, including cases where a projection underflows
during the triangular solve. A [mean near zero](#means-near-zero) requires them even with this noise, and [smaller
noise](#little-noise) requires them for the variance at every query. For a small mean, an extra triangular solve can
distinguish a distant query from a prediction that needs higher precision. The GP fit retains the ordered responses for
those mean retries, adding one double per training row. It holds two dense square matrices and one permutation of the
row indices during factorization. In these cases the noise variance establishes the required lower bound on correlation
eigenvalues. Fits with little or no noise can require additional checks of the correlation matrix using the same
storage. For small pivots or eigenvalues, the higher precision likelihood calculation also uses three temporary doubles
per training row. `GaussianProcessRegressors.EstimateExactFitBytes` includes space for optional weight exponents and
excludes object headers and arithmetic temporaries. It also excludes the training covariances that a model keeps after a
refined prediction.

### Little noise

[RefinedGaussianProcessBenchmarks](Axiotypic.MachineLearning.Benchmarks/RefinedGaussianProcessBenchmarks.cs) fits the same
curve with noise variance 10⁻⁷ and predicts at 10 points. The training covariance is then close to singular, so the
model refines every variance at high precision. A variance needs this if the noise variance is less than `n` × 2⁻²⁶ of
the largest training variance, for `n` training rows. That is about 1.5 × 10⁻⁶ at 100 rows. These means are not close to
zero, so they need no refinement and `PredictInto` costs the same as with more noise. Every mean needs it once the noise
variance is below about 1.5 × 10⁻⁸ of the kernel variance. The first prediction evaluates each pair of training rows to
more than 1,000 bits. The model keeps the results, so later predictions take less time. FitAndPredictLatent includes the
fit.

These figures are indicative only. They come from a shared virtual machine (four cores of an Intel Xeon at 2.3 GHz, .NET
11.0.1) on 28 December 2026, with one launch, one warmup iteration and three measurement iterations.

| Method | Training rows | Mean (ms) | StdDev (ms) | Allocated (MiB) |
| --- | ---: | ---: | ---: | ---: |
| Fit | 32 | 0.017 | 0.00003 | 0.02 |
| FitAndPredictLatent | 32 | 44.4 | 0.13 | 38.4 |
| PredictLatent | 32 | 20.5 | 0.08 | 20.6 |
| Fit | 100 | 0.131 | 0.0009 | 0.16 |
| FitAndPredictLatent | 100 | 364.8 | 2.54 | 328.8 |
| PredictLatent | 100 | 111.7 | 0.13 | 151.8 |

The cost grows with the square of the number of rows. In single runs on the same machine, one query took 2.7 s at 300
rows for the first prediction and 0.07 s for the next. At 750 rows the two took 14 s and 0.4 s. A model keeps at most 64
MiB of training covariances. Beyond about 750 rows it evaluates the rest again for each prediction, so at 900 rows the
second query still took 11 s. With noise variance 10⁻⁴ the variances needed no refinement, and one query took 0.3 ms at
400 rows.

`PredictJointLatent` refines most pairs of queries even with more noise, because distant queries are almost independent.
The pairs of one query share its corrections. With 100 rows of five uniform random features, length scale 0.2 and noise
variance 0.01, one joint prediction at 100 queries took about 4 s and allocated 2 GiB on another shared machine.

### Means near zero

[NearZeroMeanBenchmarks](Axiotypic.MachineLearning.Benchmarks/NearZeroMeanBenchmarks.cs) fits a sine curve on both sides
of zero with noise variance 0.01, which is ordinary noise. It predicts at one point. At 0.25 the mean is almost 1 and
needs no refinement. At 10⁻⁹ the mean is about 6 × 10⁻⁹, below the threshold for refinement, so the model calculates it
again at high precision. The first such prediction evaluates each pair of training rows. The model keeps the results for
later ones. A distant query can have a much smaller mean and need none of this work. At 3, with 100 rows, the mean is
about 3 × 10⁻²² and took less than 1 ms. FitAndPredictNearZero includes the fit.

These figures are indicative only. They come from a shared virtual machine (four cores of an Intel Xeon at 2.8 GHz, .NET
11.0.1) on 1 January 2027, with one launch, one warmup iteration and three measurement iterations.

| Method | Training rows | Mean (ms) | StdDev (ms) | Allocated (MiB) |
| --- | ---: | ---: | ---: | ---: |
| Fit | 32 | 0.026 | 0.001 | 0.02 |
| PredictOrdinaryMean | 32 | 0.0013 | 0.00003 | 0.00003 |
| FitAndPredictNearZero | 32 | 42.6 | 0.58 | 23.4 |
| PredictNearZero | 32 | 5.6 | 0.15 | 3.7 |
| Fit | 100 | 0.189 | 0.0003 | 0.16 |
| PredictOrdinaryMean | 100 | 0.0027 | 0.00003 | 0.00003 |
| FitAndPredictNearZero | 100 | 403.6 | 9.5 | 215 |
| PredictNearZero | 100 | 23.7 | 0.57 | 19.6 |

In single runs on the same machine with 500 rows, the first prediction took 9.5 s and the next took 0.28 s. With a token
that requested cancellation after 200 ms, the first prediction stopped after 206 ms.

### Covariance matrices

[CovarianceKernelBenchmarks](Axiotypic.MachineLearning.Benchmarks/CovarianceKernelBenchmarks.cs) fills a 100 × 100
matrix from one feature on an even grid, with length scale 0.2. Over a range of 1 all the covariances are ordinary
numbers. Over a range of 40 most of the squared exponentials round to zero or lose digits near the smallest double.
Exact arithmetic would allocate memory and take hundreds of milliseconds, so any allocation here shows that a case has
started to use it. CrossAndMultiply also multiplies each row by a vector of weights. A sum evaluates a second
exponential for each distant pair, to keep the digits that its terms would lose separately.

A squared exponential alone measures the distances to several rows at once, with one row in each lane of a vector. A sum
still takes one pair at a time. The figures below, and those for the Gaussian process above, do not include that gain.
It is small for one feature, where the exponentials take most of the time, and grows with the number of features.

These figures are indicative only. They come from a shared virtual machine (four cores of an Intel Xeon at 2.1 GHz,
Linux, .NET 11.0.1), with one launch, three warmup iterations and three measurement iterations.

| Method | Range | Mean (µs) | StdDev (µs) | Allocated (bytes) |
| --- | ---: | ---: | ---: | ---: |
| SquaredExponential | 1 | 64 | 3.5 | 0 |
| ConstantPlusSquaredExponential | 1 | 114 | 9.5 | 0 |
| ConstantPlusLinear | 1 | 67 | 5.3 | 0 |
| CrossAndMultiply | 1 | 103 | 18.5 | 0 |
| SquaredExponential | 40 | 76 | 8.4 | 0 |
| ConstantPlusSquaredExponential | 40 | 230 | 69.8 | 0 |
| ConstantPlusLinear | 40 | 65 | 2.1 | 0 |
| CrossAndMultiply | 40 | 160 | 28.0 | 0 |

## Reproduce

Run from the repository root. Change the filter to `"*GaussianProcessBenchmarks*"` or `"*CovarianceKernelBenchmarks*"`
or `"*NearZeroMeanBenchmarks*"` for the GP cases, or to `"*SparseRidgeBenchmarks*"` for both sparse ones.

```shell
dotnet run -c Release --project learning/benchmarks/Axiotypic.MachineLearning.Benchmarks -- --filter "*RegressionBenchmarks*" --iterationCount 10 --warmupCount 5 --launchCount 3 --iterationTime 200
```

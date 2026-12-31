# When to use interventional TreeSHAP

Use [`TreeShap.Exact`](../src/Axiotypic.MachineLearning.Trees/README.md#explain-a-prediction-with-treeshap) when you
need exact contributions from a fitted regression tree or boosted ensemble and listing all subsets costs too much. Check
the cost on your own trees. The number of inputs, tree shape and size of the reference population all matter.

- For 16 complete trees of depth six, eight inputs and 16 reference rows, TreeSHAP visited 31,375 nodes. Enumeration
  visited 1,822,912. Median CPU time per repeated call was 4.52 ms for TreeSHAP, 30.76 ms for enumeration and 9.55 ms
  for eight pairs of sampled orders. Sampling missed one contribution by 0.270 prediction units.
- At 64 inputs and 64 reference rows, enumeration of all columns together was infeasible. TreeSHAP used 16.72 ms of CPU
  time per call. Sampling used 73.70 ms. Enumerating each tree's active inputs separately checked all 256 contributions.
- For the fitted two-input tree, enumeration used 11.71 µs of CPU time per call and TreeSHAP used 25.06 µs.
  With one input, enumeration needs only the original scores. Walking every pair added 10,192 node visits.
  TreeSHAP took less time on the first call in both cases.

Use [`Shap.Exact`](../src/Axiotypic.MachineLearning.Explainability/README.md) for a small number of inputs.
Use `Shap.Permutation` when you can accept sampling error and need a fixed number of orders. Both general
methods can keep columns together and explain a fitted pipeline. TreeSHAP treats each column as one input.

## What the calculation explains

Start at the mean prediction over the reference rows. Choose a subset of columns from the query and take
the rest together from one reference row at a time. All three methods use the same prediction scale,
rows and column order. Missing values follow the fitted directions. Using the fractions of training rows
that took each branch would answer a different question.

The [tree walk](../src/Axiotypic.MachineLearning.Trees/TreeShapWalk.cs) uses the
[path calculation for interventional TreeSHAP](https://arxiv.org/abs/2209.15123).
If both rows take the same branch, visit only that child. When they disagree, explore both choices and
remember which row supplied the column. Every later split on that column must use the same source.

Suppose a path already requires `q` columns from the query and `r` from the reference. Put `d = q + r`. For the next
column to change this path, the `q` must precede it and the `r` must follow it in a random order. There are `q! × r!`
such orders out of `(d + 1)!`. The walk multiplies the difference between the two branch means by this probability. It
updates the probability by ratios and keeps a separate power of two when the weight gets small.

The walk returns two means from each branch. For an earlier column taken from the query, the new column
can precede it in `q` of the `d + 1` positions. For an earlier column taken from the reference it can
precede it in `q + 1` positions. These counts give the weights for combining the child means. Each mean
retains its rounding error so small changes can survive a large common offset. The total for each column also keeps
what the subtraction and the product with the weight round away, so small changes survive when large leaves cancel.

Sum the trees and average across reference rows. The boosting start contributes to the mean and prediction
once. It cancels from the changes. A stack entry records each distinct column where the paths first disagree.
Its capacity cannot exceed either the number of columns or half the number of nodes. A long chain of
repeated cuts need not grow the call stack.

## Reproduce the study

From the repository root, run this command three times with .NET SDK 11.0.101.

```sh
DOTNET_PROCESSOR_COUNT=4 dotnet run --file learning/benchmarks/TreeShapStudy.cs -c Release --
```

[TreeShapStudy.cs](TreeShapStudy.cs) starts one fresh process per method and case. Each prints one line in
the column order of the [measurements](TreeShap-results.csv), excluding the run number. To run one case,
append its zero-based index (0 through 9 in table order) and `Exact`, `Permutation` or `Tree`.
Skip `Exact` for case 6. The CSV marks the unavailable comparison with all 64 columns as `NaN`.

The [fixture](../test/Axiotypic.MachineLearning.Trees.Tests/TreeShapWorkload.cs) constructs complete trees with a
distinct column at each level. Philox seed 41 sets thresholds, missing directions and leaf values. The
ensemble starts at 5. A single tree includes 5 in its leaves. Each tree starts at a different column
when the width permits. Seeds 42 and 43 generate the reference and four queries. Shorter matrices use
the same leading rows or columns. Each value has a 1 in 16 chance of being missing.

The fitted cases train on 256 synthetic rows from `BoostedTreesTests.MakeData` with seed 450. The first two
columns determine the signal. The fit allows up to 11 leaves and six splits per path. The tests check that
the fitted paths have different lengths. Both shapes use the same generator for reference and query rows.

### Time and peak memory

The measurements on 28 December 2026 used an Apple M3 Max with 16 cores and 48 GiB of memory, macOS 27.3.1
on Arm64 and .NET 11.0.1. The Release JIT used its default settings. Each method used one worker. First call
is elapsed time in a fresh process after creating the inputs and model. It includes compilation on first use.
It excludes process startup and fitting. Sample uses eight pairs of orders with seed 42.

For repeated calls the program doubles the batch size until a warmup batch uses at least 25 ms of CPU time.
It takes the median of seven further batches at that size and divides by the number of calls. The table shows
the median of each time across three processes. Builds and tests shared the machine. Elapsed time includes
waiting for a core. CPU time includes runtime work such as compilation and garbage collection. For example,
enumeration on the eight-input complete ensemble of depth six with 16 reference rows used between 12.53
and 40.24 ms of CPU time per call across the three runs. Small differences in time are hard to interpret.

The times for enumeration come from a version of `Shap.Exact` that copied the reference rows one value at a time. On a
4-core x64 machine the current version takes 23.1 ms where that one took 29.4 ms, for ten inputs, 100 reference rows, two
queries and 20 boosted trees. Run the study again before you compare close cases.

Both memory columns give the highest peak resident set in MiB among the three processes, first after one call
and then through the repeated calls. They include the runtime, data, model and any fitting. The program reads
them before checking the results against another method. Depth is the limit for fitted trees.

| Shape | Inputs | Depth | Trees | Reference rows | Method | First (ms) | Repeat (µs) | Repeat CPU (µs) | First peak | Repeat peak |
| --- | ---: | ---: | ---: | ---: | --- | ---: | ---: | ---: | ---: | ---: |
| Complete | 2 | 2 | 1 | 16 | Exact | 6.27 | 90.21 | 47.85 | 42.1 | 50.8 |
| Complete | 2 | 2 | 1 | 16 | Sample | 9.51 | 224.96 | 85.42 | 42.8 | 54.0 |
| Complete | 2 | 2 | 1 | 16 | Tree | 2.83 | 31.89 | 19.22 | 42.1 | 50.9 |
| Complete | 8 | 2 | 1 | 16 | Exact | 17.96 | 10328.65 | 10205.50 | 42.1 | 46.1 |
| Complete | 8 | 2 | 1 | 16 | Sample | 11.04 | 1928.85 | 1905.00 | 42.8 | 48.7 |
| Complete | 8 | 2 | 1 | 16 | Tree | 2.74 | 108.88 | 52.74 | 42.1 | 50.2 |
| Complete | 8 | 6 | 1 | 16 | Exact | 26.15 | 18641.60 | 15294.00 | 42.4 | 46.1 |
| Complete | 8 | 6 | 1 | 16 | Sample | 13.16 | 3088.53 | 1431.00 | 42.8 | 45.9 |
| Complete | 8 | 6 | 1 | 16 | Tree | 3.22 | 217.75 | 158.21 | 42.1 | 50.1 |
| Complete | 8 | 2 | 16 | 16 | Exact | 40.17 | 22811.70 | 22302.00 | 42.6 | 46.2 |
| Complete | 8 | 2 | 16 | 16 | Sample | 18.17 | 8374.25 | 7471.50 | 43.2 | 47.4 |
| Complete | 8 | 2 | 16 | 16 | Tree | 3.20 | 364.08 | 251.39 | 42.1 | 45.5 |
| Complete | 8 | 6 | 16 | 16 | Exact | 48.87 | 34799.10 | 30755.00 | 42.6 | 46.2 |
| Complete | 8 | 6 | 16 | 16 | Sample | 26.80 | 5909.40 | 9546.50 | 43.2 | 46.5 |
| Complete | 8 | 6 | 16 | 16 | Tree | 7.78 | 4606.31 | 4517.75 | 42.0 | 45.8 |
| Complete | 8 | 6 | 16 | 64 | Exact | 181.71 | 35184.30 | 28730.00 | 43.2 | 46.9 |
| Complete | 8 | 6 | 16 | 64 | Sample | 78.58 | 35253.40 | 23007.00 | 44.5 | 47.5 |
| Complete | 8 | 6 | 16 | 64 | Tree | 22.58 | 17861.40 | 9271.50 | 42.1 | 45.9 |
| Complete | 64 | 6 | 16 | 64 | Sample | 431.57 | 123081.10 | 73704.00 | 45.3 | 47.9 |
| Complete | 64 | 6 | 16 | 64 | Tree | 20.07 | 16717.50 | 16722.50 | 42.2 | 46.0 |
| Fitted | 2 | 6 | 1 | 16 | Exact | 3.37 | 18.96 | 11.71 | 47.0 | 56.0 |
| Fitted | 2 | 6 | 1 | 16 | Sample | 6.47 | 234.53 | 144.83 | 47.3 | 54.5 |
| Fitted | 2 | 6 | 1 | 16 | Tree | 2.14 | 68.40 | 25.06 | 46.7 | 55.3 |
| Fitted | 8 | 6 | 16 | 16 | Exact | 38.90 | 25412.00 | 25412.00 | 48.2 | 50.5 |
| Fitted | 8 | 6 | 16 | 16 | Sample | 16.60 | 8459.67 | 7265.25 | 48.5 | 50.4 |
| Fitted | 8 | 6 | 16 | 16 | Tree | 3.14 | 389.75 | 389.78 | 47.9 | 54.0 |
| Complete | 1 | 1 | 16 | 64 | Exact | 6.95 | 42.82 | 13.76 | 42.7 | 56.0 |
| Complete | 1 | 1 | 16 | 64 | Sample | 8.79 | 38.93 | 38.93 | 42.9 | 54.1 |
| Complete | 1 | 1 | 16 | 64 | Tree | 3.28 | 902.65 | 446.16 | 41.7 | 48.6 |

### Work and numerical agreement

TreeSHAP scores the reference and queries once. Its visit count includes splits and leaves on those paths
and on each paired walk. For the general methods, each prediction visits `(depth + 1) × trees` nodes on
complete trees. On fitted trees a second run after timing counts the nodes on each prediction path.
A paired visit does more work than following one branch during prediction.

Array bytes give the smallest accepted `MaxBytes` for result and working arrays in these runs, found outside the timer.
The runs predate the use of running totals by subset size in enumeration and two-part means in sampling.
The largest difference is the maximum absolute difference in any signed contribution from enumeration.
At 64 inputs it compares sampling with TreeSHAP. The baseline matched the reference for every case.

| Shape | Inputs | Depth | Trees | Reference rows | Method | Rows scored | Node visits | Array bytes | Largest difference |
| --- | ---: | ---: | ---: | ---: | --- | ---: | ---: | ---: | ---: |
| Complete | 2 | 2 | 1 | 16 | Exact | 148 | 444 | 556 | Reference |
| Complete | 2 | 2 | 1 | 16 | Sample | 1,044 | 3,132 | 732 | 0 |
| Complete | 2 | 2 | 1 | 16 | Tree | 20 | 375 | 278 | 2.220e-16 |
| Complete | 8 | 2 | 1 | 16 | Exact | 16,276 | 48,828 | 3,652 | Reference |
| Complete | 8 | 2 | 1 | 16 | Sample | 7,188 | 21,564 | 2,412 | 0 |
| Complete | 8 | 2 | 1 | 16 | Tree | 20 | 375 | 724 | 2.220e-16 |
| Complete | 8 | 6 | 1 | 16 | Exact | 16,276 | 113,932 | 3,652 | Reference |
| Complete | 8 | 6 | 1 | 16 | Sample | 7,188 | 50,316 | 2,412 | 9.981e-2 |
| Complete | 8 | 6 | 1 | 16 | Tree | 20 | 2,180 | 1,004 | 2.082e-16 |
| Complete | 8 | 2 | 16 | 16 | Exact | 16,276 | 781,248 | 3,652 | Reference |
| Complete | 8 | 2 | 16 | 16 | Sample | 7,188 | 345,024 | 2,412 | 2.220e-16 |
| Complete | 8 | 2 | 16 | 16 | Tree | 20 | 5,706 | 1,004 | 3.608e-16 |
| Complete | 8 | 6 | 16 | 16 | Exact | 16,276 | 1,822,912 | 3,652 | Reference |
| Complete | 8 | 6 | 16 | 16 | Sample | 7,188 | 805,056 | 2,412 | 2.697e-1 |
| Complete | 8 | 6 | 16 | 16 | Tree | 20 | 31,375 | 1,004 | 4.441e-16 |
| Complete | 8 | 6 | 16 | 64 | Exact | 65,092 | 7,290,304 | 7,108 | Reference |
| Complete | 8 | 6 | 16 | 64 | Sample | 28,740 | 3,218,880 | 5,868 | 1.649e-1 |
| Complete | 8 | 6 | 16 | 64 | Tree | 68 | 122,098 | 1,004 | 4.441e-16 |
| Complete | 64 | 6 | 16 | 64 | Sample | 258,116 | 28,908,992 | 43,052 | 2.013e-1 |
| Complete | 64 | 6 | 16 | 64 | Tree | 68 | 120,124 | 7,780 | Reference |
| Fitted | 2 | 6 | 1 | 16 | Exact | 148 | 675 | 556 | Reference |
| Fitted | 2 | 6 | 1 | 16 | Sample | 1,044 | 4,770 | 732 | 0 |
| Fitted | 2 | 6 | 1 | 16 | Tree | 20 | 636 | 278 | 2.220e-16 |
| Fitted | 8 | 6 | 16 | 16 | Exact | 16,276 | 1,136,364 | 3,652 | Reference |
| Fitted | 8 | 6 | 16 | 16 | Sample | 7,188 | 501,930 | 2,412 | 7.584e-3 |
| Fitted | 8 | 6 | 16 | 16 | Tree | 20 | 9,685 | 1,004 | 3.331e-16 |
| Complete | 1 | 1 | 16 | 64 | Exact | 68 | 2,176 | 1,128 | Reference |
| Complete | 1 | 1 | 16 | 64 | Sample | 68 | 2,176 | 1,220 | 0 |
| Complete | 1 | 1 | 16 | 64 | Tree | 68 | 12,368 | 157 | 4.441e-16 |

## Numerical checks

Run the [comparison tests](../test/Axiotypic.MachineLearning.Trees.Tests/InterventionalTreeShapTests.cs) from the root.

```sh
dotnet test --project learning/test/Axiotypic.MachineLearning.Trees.Tests -c Release --output Detailed -- \
  --filter-class Axiotypic.MachineLearning.Trees.InterventionalTreeShapTests
```

Before comparing results we set an absolute tolerance of 1e-11 prediction units for each starting value,
contribution and reconstructed prediction. For values near 20, 1,024 additions at double precision give a
rounding scale of about 5e-12. The allowance covers two orders of addition in these examples. Direct
predictions must match the fitted model exactly.

The largest difference from enumeration among the small cases was 4.441e-16. On the wide example each
tree uses only six columns. The test enumerates those six and a seventh group of all unused columns,
checks that group's contribution is zero, adds the 16 sets of contributions and includes the boosting
start once. The starting values agreed. The largest difference in a contribution was 1.110e-16.

The tests include a constant tree, repeated cuts, missing values, fitted models, a nonzero boosting start,
an existing version-one file and a fit saved and loaded again. [Additional tests](../test/Axiotypic.MachineLearning.Trees.Tests/TreeShapTests.cs)
cover a path with 16,384 splits, large offsets, large leaves that cancel in either order of splits, cancellation of
opposite changes between reference rows, overflow, work limits and cancellation during traversal.

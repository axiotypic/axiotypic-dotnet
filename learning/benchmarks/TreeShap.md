# When to use interventional TreeSHAP

Use the general `Shap.Exact` for a few inputs. It already accepts a regression tree or a boosted ensemble.
Use `Shap.Permutation` with an explicit pair budget when enumeration costs too much. For repeated explanations
of wider trees, we recommend a separate, opt-in exact method for the two fitted tree models. The
[prototype](../test/Axiotypic.Learning.Trees.Tests/InterventionalTreeShap.cs) belongs to the tree tests.

For 16 trees of depth six, eight inputs and 16 reference rows, the prototype visited 31,375 nodes. Enumeration
visited 1,822,912. The prototype used 0.18 ms of CPU time per repeated call, compared with 8.42 ms for enumeration
and 4.61 ms for sampling. The largest sampling error here was 0.270 prediction units. At 64 inputs and 64
reference rows, the prototype used 1.51 ms of CPU time versus 73.38 ms for sampling.

There is no clear first-call advantage on a small tree. With two inputs, first calls took about 5 to 6 ms for
both exact methods. With eight inputs and a single depth-two tree, the prototype took longer on first use.
Its smaller arrays also did not guarantee a lower peak for the process. The runtime can keep memory from many
calls. Use these measurements to choose which methods to try on your own trees.

## What the calculation explains

Start at the mean prediction over the reference rows. Each input is one column. Take a subset of columns from
the query and keep the rest together in the reference row. All three methods use the same prediction scale,
rows and column order. Missing values follow the direction stored at each split. Using the frequencies of
training rows in each branch would answer a different question.

The prototype uses the [path calculation for interventional TreeSHAP](https://arxiv.org/abs/2209.15123).
If both rows take the same branch, visit only that child. When they disagree, explore both choices and remember
which row supplied the column. Every later split on that column must use the same source.

Suppose a leaf needs `q` columns from the query and `r` from the reference. In a random order, all `q` must
enter before any of the `r` for the leaf to be active at some point. The probability is one divided by the
number of ways to choose `q` positions among `q + r`. Multiply the leaf value by that probability. Share it
equally among the `q` columns that could activate the leaf last. Subtract equal shares among the `r` that could
deactivate it first. Skip a share when its count is zero. Returning both shares up the tree avoids listing orders.

Sum the trees and average across reference rows. The boosting start is constant, so it affects the starting
value and prediction alone. The existing thresholds, child indices, missing directions, leaf values and boosting
start suffice. No saved file needs conversion.

## Reproduce the study

From the repository root, run this command three times with .NET SDK 11.0.101.

```sh
DOTNET_PROCESSOR_COUNT=4 dotnet run --file learning/benchmarks/TreeShapStudy.cs -c Release --
```

[TreeShapStudy.cs](TreeShapStudy.cs) starts one fresh process per method and case. Each prints one line in the
column order of the [measurements](TreeShap-results.csv), excluding the run number. To run one case, append its
zero-based index (0 through 6 in table order) and `Exact`, `Permutation` or `Tree`. Skip `Exact` for case 6.
In the file, `NaN` marks the unavailable direct comparison with enumeration at 64 inputs.

The [fixture](../test/Axiotypic.Learning.Trees.Tests/TreeShapWorkload.cs) constructs complete binary trees
directly. Depth counts splits on every path. No process fits a model, so the measurements exclude fitting.
Philox seed 41 sets thresholds, missing directions and leaf values. Each level uses a distinct column within
that tree. The first column changes between trees. The ensemble starts at 5. A single tree includes 5 in its
leaves. Seeds 42 and 43 generate the reference and the four queries. Shorter matrices use the same leading
rows or columns. Each input has a 1 in 16 chance of being missing.

### Time and peak memory

The measurements on 28 December 2026 used an Apple M3 Max with 16 cores and 48 GiB of memory, macOS 27.3.1
on Arm64 and .NET 11.0.1. The Release JIT used its default settings. Each method used one worker. First call
is elapsed time in a fresh process after creating the inputs and model. It includes compilation on first use.
It excludes process startup. Sample uses eight pairs of orders with seed 42.

For repeated calls the program doubles the batch size until a warmup batch uses at least 25 ms of CPU time.
It takes the median of seven further batches at that size and divides by the number of calls. The table shows
the median of each time across three processes. Builds and tests shared the machine. Elapsed time includes
waiting for a core. Process CPU time includes runtime work such as compilation and garbage collection.

Both memory columns show the highest peak resident set in MiB among the three processes, first after one call
and then through the repeated calls. These peaks include the runtime, data and model. The program reads them
before it checks the results against another method.

| Inputs | Depth | Trees | Reference rows | Method | First (ms) | Repeat (µs) | Repeat CPU (µs) | First peak | Repeat peak |
| ---: | ---: | ---: | ---: | --- | ---: | ---: | ---: | ---: | ---: |
| 2 | 2 | 1 | 16 | Exact | 5.77 | 35.92 | 5.96 | 42.2 | 54.1 |
| 2 | 2 | 1 | 16 | Sample | 116.75 | 91.23 | 89.50 | 42.6 | 46.8 |
| 2 | 2 | 1 | 16 | Tree | 5.49 | 4.10 | 1.72 | 42.7 | 55.6 |
| 8 | 2 | 1 | 16 | Exact | 17.38 | 1629.55 | 1630.00 | 42.2 | 46.0 |
| 8 | 2 | 1 | 16 | Sample | 51.61 | 154.90 | 153.66 | 42.7 | 48.9 |
| 8 | 2 | 1 | 16 | Tree | 112.10 | 15.88 | 2.30 | 42.8 | 55.4 |
| 8 | 6 | 1 | 16 | Exact | 142.17 | 18925.15 | 4699.00 | 42.1 | 46.8 |
| 8 | 6 | 1 | 16 | Sample | 83.62 | 490.49 | 506.75 | 42.7 | 47.5 |
| 8 | 6 | 1 | 16 | Tree | 5.59 | 65.24 | 12.28 | 42.7 | 55.3 |
| 8 | 2 | 16 | 16 | Exact | 352.03 | 28665.00 | 3191.75 | 44.9 | 46.5 |
| 8 | 2 | 16 | 16 | Sample | 196.62 | 3494.32 | 845.00 | 43.1 | 48.3 |
| 8 | 2 | 16 | 16 | Tree | 59.98 | 213.86 | 23.02 | 43.0 | 51.8 |
| 8 | 6 | 16 | 16 | Exact | 389.64 | 99273.95 | 8421.00 | 43.0 | 46.5 |
| 8 | 6 | 16 | 16 | Sample | 219.02 | 13047.80 | 4605.25 | 43.8 | 47.8 |
| 8 | 6 | 16 | 16 | Tree | 12.86 | 1744.08 | 179.52 | 43.2 | 50.0 |
| 8 | 6 | 16 | 64 | Exact | 777.90 | 284712.80 | 25572.00 | 45.4 | 46.3 |
| 8 | 6 | 16 | 64 | Sample | 567.16 | 108629.40 | 11320.00 | 45.2 | 48.5 |
| 8 | 6 | 16 | 64 | Tree | 249.54 | 8071.10 | 1209.38 | 43.3 | 49.6 |
| 64 | 6 | 16 | 64 | Sample | 1426.09 | 708931.30 | 73378.00 | 45.3 | 47.9 |
| 64 | 6 | 16 | 64 | Tree | 120.90 | 4333.50 | 1514.50 | 43.8 | 49.6 |

### Work and numerical agreement

A score is one row passed to the predictor. Tree scores the reference and queries once. Its other work consists
of visiting nodes for each query, reference row and tree. The table counts those visits as well as the
`(depth + 1) × trees` visits per ordinary prediction. A paired visit does more work than following one branch
during prediction, so the ratio of visits does not predict the time ratio.

Array bytes cover result and working arrays. For the general methods the program finds the smallest accepted
`ShapLimits.MaxBytes` outside the timed loop. For Tree it counts the reference scores, predictions, contributions
and one source byte per input. This upper bound excludes object headers, the call stack and model storage.

The last column gives the largest absolute difference in any individual contribution across all four queries.
At two and eight inputs the reference is enumeration. At 64 inputs it is Tree, checked separately by enumerating
each tree. A single seed illustrates the error of sampling orders. It gives no guarantee for another sample.

| Inputs | Depth | Trees | Reference rows | Method | Rows scored | Node visits | Array bytes | Largest difference |
| ---: | ---: | ---: | ---: | --- | ---: | ---: | ---: | ---: |
| 2 | 2 | 1 | 16 | Exact | 148 | 444 | 556 | Reference |
| 2 | 2 | 1 | 16 | Sample | 1,044 | 3,132 | 732 | 0 |
| 2 | 2 | 1 | 16 | Tree | 20 | 375 | 226 | 2.220e-16 |
| 8 | 2 | 1 | 16 | Exact | 16,276 | 48,828 | 3,652 | Reference |
| 8 | 2 | 1 | 16 | Sample | 7,188 | 21,564 | 2,412 | 0 |
| 8 | 2 | 1 | 16 | Tree | 20 | 375 | 424 | 2.220e-16 |
| 8 | 6 | 1 | 16 | Exact | 16,276 | 113,932 | 3,652 | Reference |
| 8 | 6 | 1 | 16 | Sample | 7,188 | 50,316 | 2,412 | 9.981e-2 |
| 8 | 6 | 1 | 16 | Tree | 20 | 2,180 | 424 | 3.192e-16 |
| 8 | 2 | 16 | 16 | Exact | 16,276 | 781,248 | 3,652 | Reference |
| 8 | 2 | 16 | 16 | Sample | 7,188 | 345,024 | 2,412 | 2.220e-16 |
| 8 | 2 | 16 | 16 | Tree | 20 | 5,706 | 424 | 8.882e-16 |
| 8 | 6 | 16 | 16 | Exact | 16,276 | 1,822,912 | 3,652 | Reference |
| 8 | 6 | 16 | 16 | Sample | 7,188 | 805,056 | 2,412 | 2.697e-1 |
| 8 | 6 | 16 | 16 | Tree | 20 | 31,375 | 424 | 1.332e-15 |
| 8 | 6 | 16 | 64 | Exact | 65,092 | 7,290,304 | 7,108 | Reference |
| 8 | 6 | 16 | 64 | Sample | 28,740 | 3,218,880 | 5,868 | 1.649e-1 |
| 8 | 6 | 16 | 64 | Tree | 68 | 122,098 | 808 | 2.220e-15 |
| 64 | 6 | 16 | 64 | Sample | 258,116 | 28,908,992 | 43,052 | 2.013e-1 |
| 64 | 6 | 16 | 64 | Tree | 68 | 120,124 | 2,656 | Reference |

## Checks before a public method

Run the [comparison tests](../test/Axiotypic.Learning.Trees.Tests/InterventionalTreeShapTests.cs) from the root.

```sh
dotnet test --project learning/test/Axiotypic.Learning.Trees.Tests -c Release --output Detailed -- \
  --filter-class Axiotypic.Learning.Trees.InterventionalTreeShapTests
```

Before comparing results we set a limit of 1e-11 on the absolute difference for each starting value, prediction
and contribution in the small cases. For values near 20, 1,024 additions at double precision give a rounding
scale of about 5e-12. The allowance covers two orders of addition. This is a check on these examples.

Across the small benchmark cases, the largest differences from enumeration were 1.776e-15 for starting values
and 2.220e-15 for contributions. On the wide example, the starting values agreed and the largest difference
over all 256 contributions was 6.661e-16.

The tests include a constant tree, repeated splits with opposite missing directions, fitted models, a nonzero
boosting start, an existing version-one file and a fit saved and loaded again. At 64 columns each tree uses
only six. For each tree the test enumerates those six and a seventh group of all unused columns. It checks
that group's contribution is zero, adds the 16 sets of contributions and includes the boosting start once.

A public method needs bounded traversal for deep trees, explicit limits on node visits and storage, cancellation
and stable sums when large leaf values almost cancel. It should keep the general methods available for pipelines,
unsupported inputs and comparisons. The measured cases use complete trees of depth at most six. They do not settle
performance on unbalanced trees, larger ensembles or very large reference sets.

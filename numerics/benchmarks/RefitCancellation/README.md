# Stopping active regression refits

A stop during a reduced fit can save the full fit. A stop during a solve can leave most of that solve to finish. The
caller waits for all active loop bodies and the parallel loop to return control. These measurements use the
[regression cancellation design](../../../docs/cancellation-and-progress.md#regression-fits-and-refits).

## Repeat the study

From the repository root, run the control on the original libraries. Apply the [timing hooks](probe.patch) only in a
temporary copy. Keep the two CSV files and the six reference results in the same output directory.

```sh
set -e
study=numerics/benchmarks/RefitCancellation
tmp=$(mktemp -d)
for variant in original probe; do
    mkdir -p "$tmp/$variant/$study"
    git archive e9f2a4123264 | tar -xf - -C "$tmp/$variant"
    git archive 77b98a1a "$study" | tar -xf - -C "$tmp/$variant"
done
(cd "$tmp/probe" && git apply -) < "$study/probe.patch"
dotnet run --file "$tmp/original/$study/Run.cs" -c Release -- "$tmp/results"
dotnet run --file "$tmp/probe/$study/Stops.cs" -c Release -- "$tmp/results"
echo "$tmp/results"
```

Append `smoke` after the output directory on both commands to record just one round. The reported run used the Release
JIT, SDK 11.0.101 and runtime 11.0.1 on an Apple M3 Max running macOS on Arm64. Both programs discarded two warm-up
rounds and recorded nine rounds per case. Each round ran with both worker limits, one and two. Successive rounds
reversed the order. Other jobs shared the machine. All times include scheduling delays and pauses.

## Models

Use [the Poisson fit data](https://github.com/axiotypic/axiotypic-dotnet/pull/879) for zero-based row `i`. The predictor
is `x = (i % 5 - 2) / 4`. Use group `g = floor(i / 5)`. The count is
`round(4 exp(0.4x + 0.9 sin(1.7g) + 0.3 cos(3.5i)))`. A full model has an intercept and `x`. A reduced model omits `x`.
These synthetic samples test the software. The ordered rows need not satisfy the exchangeability assumptions needed to
interpret the probabilities.

| Case | Rows | Seed | Work in a complete call |
| --- | ---: | ---: | --- |
| Fixed | 10,000 | 14 | Four parametric Poisson replicates, two fits each |
| Mixed | 10,000 | 14 | As above with a varying intercept, sparse solves and a Laplace approximation |
| Pairs | 10,000 | 55 | 16 resamples of rows, each with one Poisson fit, then percentile intervals |
| Delete | 100 | 55 | 16 resamples and 100 fits each omitting one row, then bias-corrected and accelerated intervals |
| Gaussian | 65,536 | 17 | Eight response permutations treating counts as real numbers, two least-squares solves per order |
| Score | 65,536 | 17 | Eight response permutations reusing the reduced Poisson fit and the information matrix |

The bootstrap calls save fit records. Pairs and deletion allow 75 iterations. The other refits use library defaults.
Both permutation cases draw random orders. [Cases.cs](Cases.cs) constructs the observed fits before timing each batch.

## Time from the request

[Trial.cs](Trial.cs) records the first worker to reach the selected point. It takes a `Stopwatch` timestamp immediately
before claiming the request and calling `Cancel` on that thread. A scope inside each `Parallel.For` body records its
exit, even on an exception. The caller records the catch separately. These intervals include cancellation callbacks.
They exclude time spent getting to the request. Exit means the last loop body has finished the computation. The thread
pool can reuse the thread.

The three requests near a check come just before the worker checks the token. "Between fits" follows the reduced fit.
"Before rows" precedes selecting rows to resample or retain. "Before statistic" follows the shuffle. The hooks ignore
work outside the parallel loops. A delete request can fire only in the second loop, after all 16 resample records exist.

| Request inside a calculation | Point at which the worker requests a stop |
| --- | --- |
| Factor | After copying the matrix, before the singular value decomposition starts its rotations |
| Count solve | Inside the first weighted solve, before the first dot product |
| Mixed solve | Between the forward and backward passes of the sparse system |
| Gaussian solve | After solving with the QR factors, before refining the solution |
| Score row | After processing the first permuted count row. This statistic requires no new solve. |

Each timing cell gives **median/maximum in microseconds**. The headings give the worker limit. "Both" counts trials with
two bodies active at the request, out of nine with a limit of two. The last column gives median allocation from call
entry through the catch, in decimal kilobytes for one/two workers. This includes the probes.

| Case | Request | 1 exit | 1 catch | 2 exit | 2 catch | Both | kB |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Fixed | Between fits | 16.8/46.2 | 46.3/126.2 | 105.2/191.1 | 225.7/26586.2 | 9 | 1781/2915 |
| Fixed | Factor | 35.3/128.4 | 46.6/185.7 | 59.2/8388.9 | 604.7/10140 | 9 | 1060/1103 |
| Fixed | Count solve | 155.7/266.9 | 174.2/325.7 | 190.3/2041.3 | 1002.1/20735 | 9 | 1220/2274 |
| Mixed | Between fits | 18.2/26.4 | 45.7/54.5 | 95.7/24791.3 | 164.3/34283.2 | 9 | 10111/16958 |
| Mixed | Mixed solve | 17.4/22.4 | 30.2/40.2 | 104.7/377.9 | 2832.8/58310.3 | 8 | 5570/7441 |
| Pairs | Before rows | 13.8/23.4 | 35.5/59.2 | 16.5/46.7 | 48.2/57464.5 | 5 | 47/89 |
| Pairs | Factor | 69.7/20469.1 | 90.7/20510.6 | 80/760.3 | 2201.1/69181.7 | 7 | 1540/1792 |
| Delete | Before rows | 8.2/16.2 | 23.7/35.5 | 23.2/27.8 | 234.1/2232.9 | 0 | 566/567 |
| Delete | Factor | 6.2/24.8 | 14.3/51.2 | 21.9/4342.1 | 126.7/9126.5 | 2 | 584/584 |
| Gaussian | Before statistic | 15.1/27 | 36.8/72 | 18/32 | 45.2/44698.6 | 8 | 9448/9713 |
| Gaussian | Gaussian solve | 2109.9/5940.7 | 2132.7/5979.6 | 2080.5/3879.9 | 2120.1/22124 | 8 | 11545/12335 |
| Score | Before statistic | 8.8/16.7 | 26.4/39.8 | 18.8/1681.8 | 50.7/1710.4 | 8 | 4727/4991 |
| Score | Score row | 331.8/2135 | 343.4/2159.6 | 629.3/6709.6 | 916.4/14413.1 | 9 | 4723/4989 |

The longest wait for a loop body was 24.79 ms between mixed fits with two workers. The longest wait for the caller was
69.18 ms in pairs resampling with two workers. In that same call the last body exited after 0.18 ms. The timestamps
cannot tell how much of the remaining time the parallel loop, exception handling or scheduling took.

### Work after the request

Two bodies were active at the request in 91 of 117 calls with a limit of two. Across all 234 stops, one more delete-one
body entered. Five more calls to a refit began, one in fixed bootstrap and four in pairs resampling. In each case
another worker had requested a stop during factorization. A worker can pass a check before another worker requests
cancellation. No later fit trial, marked factorization, solve or statistic evaluation began. The probes counted 132 end
markers for factorizations, solves and evaluations after the request. No later bootstrap record was published. A stop
between fits left one reduced record internally. A delete-one stop left 16 resample records. The other stops left none.

The probe counts entry to fit calls separately from entry to numerical work. `lateOperations` counts fit trials, count
factorizations, count Newton solves, mixed mode solves, Gaussian solves and permutation evaluations. `lateEnds` excludes
trials. `lateRecords` counts writes to the replicate and deletion arrays in `BootstrapRefits`. Markers on separate
threads can race with publication of the request. These are counts at the marked points.

## Uninterrupted work

[Run.cs](Run.cs) times complete calls without probes. It alternates the order of the default token and a live token that
never receives a request. Allocation is the change in `GC.GetTotalAllocatedBytes(true)` across all threads, including
unrelated runtime work. Result comparisons run outside the measurement. The table gives median times in milliseconds and
median allocations in decimal kilobytes for default/live tokens.

The final columns come from separate complete calls with probes. "Gap" is the longest interval between marks at
`FitCancellation.Check`, loop body entry or loop body exit in the selected phase. It can span direct token checks, for
example in the mixed bootstrap. "Operation" is the longest timed count factorization, solve or count score. Both columns
are elapsed milliseconds. A gap need not equal the time to stop.

| Case | Limit | Default | Live | kB | Gap | Operation |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Fixed | 1 | 28.07 | 27.87 | 17364/17363 | 99.18 | solve 75.95 |
| Fixed | 2 | 49.32 | 50.24 | 17370/17364 | 32.80 | solve 14.39 |
| Mixed | 1 | 1619.06 | 1604.50 | 77675/77676 | 109.57 | factor 55.28 |
| Mixed | 2 | 863.68 | 874.52 | 77670/77666 | 144.82 | factor 39.02 |
| Pairs | 1 | 86.79 | 103.05 | 50215/50215 | 135.52 | factor 135.52 |
| Pairs | 2 | 83.62 | 71.21 | 50246/50234 | 134.19 | solve 55.42 |
| Delete | 1 | 4.56 | 4.62 | 4058/4058 | 18.05 | solve 18.05 |
| Delete | 2 | 17.56 | 15.29 | 4058/4058 | 19.90 | factor 4.74 |
| Gaussian | 1 | 225.10 | 224.91 | 34625/34627 | 68.26 | solve 68.26 |
| Gaussian | 2 | 118.66 | 121.56 | 34890/34895 | 139.60 | solve 91.35 |
| Score | 1 | 17.93 | 14.26 | 4724/4724 | 4.48 | score 1.69 |
| Score | 2 | 38.11 | 22.04 | 4986/4986 | 2.35 | score 2.35 |

The longest measured operation was a 135.52 ms factorization in pairs resampling. Variation on the shared host was large
enough that the two-worker calls sometimes took longer and token costs cannot be isolated. The
[earlier single-fit trials](https://github.com/axiotypic/axiotypic-dotnet/pull/879) measured median calling-thread CPU
times of 4.09 ms for the fixed fit and 62.70 ms for the mixed fit at 10,000 rows with a live token. Those trials saw
stops at known trial boundaries within 0.10 ms, even though check gaps reached 7.08 and 29.59 ms respectively. This
study times whole batches on the wall clock.

### What to change

With one worker, median time to exit rose from 15.1 microseconds before Gaussian evaluation to 2.11 ms inside the solve.
The [follow-up trial](Refinement.md) tested a check before refinement. It saved work when the request came after QR but
missed requests during refinement. The cost to other callers remains uncertain.

The count score took about 0.33 ms to stop at the median with one worker. Try a check every 256 rows if larger scores make
the delay material. Another check between fits would leave the active solve and the wait after the last body unchanged.

## Shuffling within small blocks

The [block preparation study](Preparation.md) measures how long it takes to stop while grouping and validating
rows, before the first shuffle starts.

In the Gaussian case, divide the 65,536 rows into 256 consecutive blocks of 256. The shuffle takes 255 swaps per
block. Checking at multiples of 256 within each block let the entire shuffle finish. When a test requested
cancellation after the first swap, the worker made 65,279 more swaps. Counting across blocks within a permutation
left 254 more swaps. Neither run started the statistic.

[Run.cs](Run.cs) with `shuffle` measures complete public calls without a test observer. Each case uses the Gaussian
model above, seed 17 and a budget of eight permutations. The first three cases use all 65,536 rows. The last takes
only the first six rows and visits all eight possible orders within three pairs.

Each cell gives two medians of nine calls with a live token, in milliseconds. I ran the original library
(`5f03cec6`) first, then the revised library. I reversed the order on the second launch. Both used Release JIT,
SDK 11.0.101 and runtime 11.0.1 on an Apple M3 Max with macOS 27.3.1. Other jobs shared the machine.

| Rows per block | Workers | Original | Revised |
| --- | ---: | ---: | ---: |
| 65,536 | 1 | 62.01 / 62.72 | 62.58 / 59.36 |
| 65,536 | 2 | 36.19 / 36.96 | 36.95 / 34.54 |
| 256 | 1 | 61.33 / 59.97 | 60.56 / 59.02 |
| 256 | 2 | 35.59 / 35.23 | 36.23 / 34.49 |
| 2 | 1 | 66.30 / 64.90 | 63.80 / 63.35 |
| 2 | 2 | 39.37 / 37.67 | 38.35 / 38.25 |
| 2 (exact) | 1 | 0.0123 / 0.0124 | 0.0153 / 0.0123 |
| 2 (exact) | 2 | 0.0112 / 0.0122 | 0.0127 / 0.0102 |

Several differences changed sign between launches. A third build with only the counter change, without the test
hook, took 60.77 / 59.85 ms with one worker and blocks of 256. These timings cannot isolate the cost of the check.
In the exact case the revised call allocated eight more bytes than either other build. With one worker the median
rose from 12,312 to 12,320 bytes.

All three builds reproduced the same ordered statistics, seeds, failure counts and probability bounds, with and
without a live token. No permutation failed. Both bounds were 1/9 for the sampled cases and 5/8 for the exact case.

To compare the original and revised libraries, run from the repository root. Use separate output directories.

```sh
set -e
study=numerics/benchmarks/RefitCancellation
tmp=$(mktemp -d)
mkdir "$tmp/original"
git archive 5f03cec6 | tar -xf - -C "$tmp/original"
cp "$study/Cases.cs" "$study/Run.cs" "$tmp/original/$study/"
export DOTNET_PROCESSOR_COUNT=4
dotnet run --file "$tmp/original/$study/Run.cs" -c Release -- "$tmp/before" shuffle
dotnet run --file "$study/Run.cs" -c Release -- "$tmp/after" shuffle
for name in single blocks pairs exact; do
    cmp "$tmp/before/$name.json" "$tmp/after/$name.json"
done
echo "$tmp"
```

## Checks

The two programs compare serialized public results byte for byte against the first unmodified call for each case. These
include the ordered statistics and estimates, failed counts, probability bounds, intervals, fit controls and preliminary
records. All 216 measured controls and 108 complete calls with probes agreed. No replicate failed in these batches. All
234 interrupted calls threw with the caller's token, with every body finished and no partial interval or probability
returned.

The following 43 Release tests also passed. They include the barrier that stops all workers in reduced fits, the
separate checks for empty records and a seeded case with nonzero failures, distinct controls and ordered results.

```sh
dotnet test --project numerics/test/Axiotypic.Statistics.Regression.Tests/Axiotypic.Statistics.Regression.Tests.csproj \
    -c Release --filter-class Axiotypic.Statistics.Regression.RefitCancellationTests \
    --filter-class Axiotypic.Statistics.Regression.FitRecordTests \
    --filter-class Axiotypic.Statistics.Regression.RegressionPermutationTests
```

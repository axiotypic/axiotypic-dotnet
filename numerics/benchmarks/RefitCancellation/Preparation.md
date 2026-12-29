# Cancellation while preparing regression permutation blocks

In a Gaussian test with 262,144 rows in pairs, a stop as grouping began left the caller waiting a median
40.53 ms. The trial checks cut that to 0.015 ms. Even residual permutations, which skip row comparisons,
took 38.75 ms to stop with the original code.

The [library][design] now checks the token every 256 rows while grouping and validating, before each group
and at the end of preparation. It keeps groups in order of first appearance and rows in their original order
within each group. These determine which rows each random draw swaps and the order of exact enumeration.
The original trial below used temporary copies of the library.

## What the study measures

[`RegressionPermutationTest.Compare`][source] calls `Partition` once, before any permutation worker starts.
It copies the supplied labels and groups row indices by label. It skips groups of one and copies the indices
of each remaining group into an array. For response permutations, each group must have matching predictors in
the reduced model, offsets and trial counts where applicable. Residual permutations skip these comparisons.

The [driver](Preparation.cs) uses [the shuffle inputs](README.md#shuffling-within-small-blocks) with seed 17 and
a budget of eight. The reduced model has an intercept. The full model adds one predictor. The Gaussian cases
permute either responses or residuals. They include a single block, blocks of 256 and pairs at 65,536 rows, pairs
at 262,144 rows and all eight orders of three pairs at six rows. A Poisson case permutes responses within pairs
at 65,536 rows. Every case supplies consecutive blocks with explicit labels, starting at zero.

The [temporary patch](preparation.patch) leaves the grouping and comparison order intact. The candidate checks
the token at zero-based indices 0, 256, 512 and so on in both key selection and row validation. Validation counts
across groups. The candidate also checks before testing each group's size and once before returning the arrays.

The calling thread requests cancellation at one of three points. Each run uses a fresh token and one worker.

| Request | Point within `Partition` |
| --- | --- |
| Group | Before reading the second key, after copying all labels and grouping one row |
| Copy | After checking the first group's size, just before copying its row indices |
| Validate | Before comparing the second row, after copying all the groups |

The timer starts just before `Cancel()`. It records exit in a `finally` around `Partition` and the catch at the
caller. Both waits include the request and can include pauses. They exclude all work before the request. The
timed probe tests for the triggering row or group but makes no per-row count updates. Separate builds count
keys, arrays and row comparisons. No timing is a pass criterion.

## Work after the request

At 65,536 rows in pairs, the two counting builds recorded the following work after each request. Each cell
gives the **original / candidate** counts. The Poisson and Gaussian response cases had the same counts.

| Request | Scheme | Keys selected | Group arrays copied | Rows compared |
| --- | --- | ---: | ---: | ---: |
| Group | Responses | 65,535 / 255 | 32,768 / 0 | 65,536 / 0 |
| Group | Residuals | 65,535 / 255 | 32,768 / 0 | 0 / 0 |
| Copy | Responses | 0 / 0 | 32,768 / 1 | 65,536 / 0 |
| Copy | Residuals | 0 / 0 | 32,768 / 1 | 0 / 0 |
| Validate | Responses | 0 / 0 | 0 / 0 | 65,535 / 255 |

With 262,144 rows, a stop during grouping still left 255 more keys in the candidate. The original selected the
remaining 262,143 keys and copied 131,072 groups. A request just before the first copy lets that copy finish in
both builds. If all rows form one group, this still copies the entire index array.

After every request the original passed the canceled token to the observed Gaussian [fit][fit] or computed
the observed Poisson score. The fit checks the token on entry, before numerical work. The score runs to
completion before the next check. The candidate never reached either call. Neither version started a shuffle.
All 504 timed requests and 56 separate counting requests threw `OperationCanceledException` with the caller's
token. No interrupted call returned a result.

## Time to stop

The table gives medians in microseconds for nine requests per case and point after three warmups. Unless marked
otherwise, the test permuted Gaussian responses at 65,536 rows. Large pairs use 262,144 rows. The two exit
columns measure time to leave preparation. The catch columns measure the whole wait from the same request.

| Case | Request | Original exit | Original catch | Candidate exit | Candidate catch |
| --- | --- | ---: | ---: | ---: | ---: |
| One block | Group | 1716.4 | 1719.4 | 16.8 | 17.0 |
| One block | Copy | 1371.0 | 1375.2 | 19.5 | 19.9 |
| One block | Validate | 1353.2 | 1358.3 | 19.6 | 19.9 |
| One block, residuals | Group | 338.7 | 342.0 | 16.5 | 16.8 |
| One block, residuals | Copy | 8.7 | 12.6 | 19.6 | 20.0 |
| Blocks of 256 | Group | 1762.8 | 1765.7 | 16.5 | 16.7 |
| Blocks of 256 | Copy | 1375.4 | 1379.0 | 3.7 | 4.0 |
| Blocks of 256 | Validate | 1356.4 | 1360.0 | 20.5 | 20.8 |
| Blocks of 256, residuals | Group | 391.2 | 394.6 | 16.3 | 16.6 |
| Blocks of 256, residuals | Copy | 21.4 | 24.6 | 3.6 | 4.0 |
| Pairs | Group | 15132.6 | 15139.5 | 28.0 | 28.3 |
| Pairs | Copy | 3998.9 | 4004.4 | 4.3 | 4.6 |
| Pairs | Validate | 377.6 | 381.2 | 27.7 | 28.0 |
| Pairs, residuals | Group | 7540.9 | 7547.8 | 31.2 | 31.5 |
| Pairs, residuals | Copy | 3529.7 | 3533.2 | 3.6 | 4.0 |
| Large pairs | Group | 40516.9 | 40527.2 | 15.0 | 15.2 |
| Large pairs | Copy | 5563.3 | 5575.2 | 11.6 | 12.0 |
| Large pairs | Validate | 1316.6 | 1328.2 | 17.1 | 17.7 |
| Large pairs, residuals | Group | 38743.5 | 38751.9 | 6.2 | 6.4 |
| Large pairs, residuals | Copy | 6731.6 | 6742.2 | 9.6 | 9.9 |
| Poisson pairs | Group | 10541.8 | 12010.5 | 6.2 | 6.4 |
| Poisson pairs | Copy | 661.5 | 2319.0 | 4.6 | 4.9 |
| Poisson pairs | Validate | 320.3 | 1917.1 | 5.6 | 6.0 |

With one block and residuals, a request at the first copy saved no copying or comparisons. The median wait
rose from 12.6 to 20.0 microseconds. A stop during grouping in the six-row exact test took 1.4 microseconds
with the original and 1.9 with the candidate for responses.

For 65,536 rows in pairs, the candidate took 6.46 ms to stop at the slowest grouping request for responses.
The median was 0.028 ms. The tests ran in a fixed order on a shared machine. Tiered compilation, garbage
collection and scheduling can affect the times. Compare builds at the same request point. Subtracting medians
across requests would not isolate the cost of each phase.

## Cost on complete calls

These are complete calls to `Compare` with one worker and a live token, without any probes. Each time is a
median of nine calls after three warmups. Each time column lists the first and second runs, which timed the
builds in opposite orders. The last two columns give the median allocation in the first run. The driver measures
`GC.GetTotalAllocatedBytes(true)` across the process, so unrelated runtime work can change the count.

| Case | Original ms | Candidate ms | Original bytes | Candidate bytes |
| --- | ---: | ---: | ---: | ---: |
| One block | 58.61 / 59.52 | 56.21 / 54.70 | 34,615,240 | 34,617,680 |
| One block, residuals | 71.87 / 61.24 | 57.49 / 56.15 | 34,617,504 | 34,625,624 |
| Blocks of 256 | 57.47 / 58.09 | 55.71 / 53.75 | 34,709,704 | 34,707,976 |
| Blocks of 256, residuals | 59.86 / 60.31 | 58.04 / 55.09 | 34,709,768 | 34,707,648 |
| Pairs | 60.96 / 60.71 | 59.31 / 57.01 | 39,641,624 | 39,650,208 |
| Pairs, residuals | 60.65 / 61.05 | 59.90 / 56.18 | 39,642,600 | 39,649,032 |
| Large pairs | 248.56 / 252.00 | 248.42 / 231.21 | 158,675,864 | 158,675,936 |
| Large pairs, residuals | 259.24 / 255.48 | 253.92 / 240.06 | 158,675,840 | 158,675,656 |
| Three pairs | 0.0147 / 0.0149 | 0.0150 / 0.0138 | 12,320 | 12,392 |
| Three pairs, residuals | 0.0130 / 0.0146 | 0.0141 / 0.0118 | 12,320 | 12,392 |
| Poisson pairs | 11.51 / 4.84 | 5.12 / 7.25 | 9,738,584 | 9,738,328 |

With one worker and three pairs, the candidate allocated 72 extra bytes per call in both runs. Its `Where`
predicate captures the cancellation state, so it needs a delegate per call. The larger cases show more variation.
With two workers and a live token, large pairs took 154.43 / 163.18 ms with the original and 153.49 / 146.29 ms
with the candidate for responses. Several differences changed sign, including the one-worker Poisson case.
These measurements cannot isolate the cost of a check.

The driver alternates the order of one and two workers and of default and live tokens. Across both runs, all
1,584 measured calls matched the original's serialized results, including the ordered statistics, seed, failures
and probability bounds. No permutation failed. Both bounds were 1/9 for sampled cases and 5/8 for exact ones.

## Cost of the library checks

The library checks at the same points as the trial. The `CopyGroups` iterator avoids the extra `Where` delegate.
With one worker and three pairs, the median allocation fell from 12,320 to 12,280 bytes in both runs for responses
and residuals. The trial had added 72 bytes in these cases.

The table shows complete calls with one worker and a live token. Each time is the median of nine calls
after three warmups. The first run timed the original before the library and the second reversed the order.
The last two columns give median process allocations in the first run.

| Case | Original ms | Library ms | Original bytes | Library bytes |
| --- | ---: | ---: | ---: | ---: |
| One block | 329.4 / 193.3 | 241.2 / 213.3 | 34,617,904 | 34,617,536 |
| One block, residuals | 304.9 / 214.0 | 118.1 / 266.3 | 34,623,688 | 34,625,280 |
| Blocks of 256 | 247.1 / 347.3 | 139.9 / 231.7 | 34,709,640 | 34,707,232 |
| Blocks of 256, residuals | 268.6 / 291.2 | 133.6 / 299.1 | 34,709,120 | 34,710,392 |
| Pairs | 346.9 / 286.1 | 219.9 / 241.1 | 39,641,736 | 39,648,552 |
| Pairs, residuals | 242.1 / 209.3 | 206.7 / 219.0 | 39,648,184 | 39,645,520 |
| Large pairs | 608.1 / 861.3 | 1337.2 / 1030.4 | 158,683,152 | 158,675,616 |
| Large pairs, residuals | 1221.4 / 662.8 | 993.6 / 1091.9 | 158,673,496 | 158,677,496 |
| Three pairs | 0.0357 / 0.0332 | 0.0231 / 0.0189 | 12,320 | 12,280 |
| Three pairs, residuals | 0.0294 / 0.0286 | 0.0428 / 0.0160 | 12,320 | 12,280 |
| Poisson pairs | 28.5 / 24.0 | 42.0 / 10.6 | 9,738,584 | 9,738,544 |

Across both runs, all 1,584 measured calls matched the original serialized results with one and two workers
and with default and live tokens. That includes the order of the statistics, failures and both probability bounds.

With 262,144 rows in pairs, the response test took longer with the checks in both runs. To investigate, I
repeated just that case with one worker and a live token. I timed the original, library, library and original
in that order twice. Each process ran three warmups and nine measured calls. I read `Process.TotalProcessorTime`
before and after each call, outside the elapsed time and allocation measurements.

Across 36 calls per build, the median elapsed time was 935.8 ms for the original and 868.5 ms for the library.
The median CPU times were 348.0 and 352.7 ms respectively. Elapsed time includes waits for the shared machine.
The difference in elapsed time changed direction, and these runs cannot isolate the cost of the checks.

To repeat this comparison, make two copies of `78879cd81`. In the second, replace just
[`RegressionPermutationTest.cs`][source] with the library version. Use the [driver](Preparation.cs) in
`control` and `check` modes as below, without applying the trial patch or enabling probes. Both builds used
Release JIT and `-p:RunAnalyzers=false` because the original revision had a build error in DataFrames.

## Repeat the comparison

The runs used Release JIT with the default runtime settings, SDK 11.0.101 and runtime 11.0.1 on macOS 27.3.1 Arm64
with an Apple M3 Max and 48 GiB of memory. From the repository root, build the six copies outside the checkout.
The first loop runs a short check. The next two loops measure calls without rebuilding.

```sh
set -e
study=numerics/benchmarks/RefitCancellation
sourceFile=numerics/src/Axiotypic.Statistics.Regression/RegressionPermutationTest.cs
tmp=$(mktemp -d)
# Use one physical path for the driver and its project references, even when the temporary directory is a symlink.
tmp=$(cd "$tmp" && pwd -P)
git archive 43b72b123c7057d68050fecbaaa9d8673e57d54c1b6049b18158089e0936c24b > "$tmp/base.tar"
for variant in control check trace both count count-check; do
    root="$tmp/$variant"
    mkdir "$root"
    tar -xf "$tmp/base.tar" -C "$root"
    cp "$study/Preparation.cs" "$root/$study/"
    if [ "$variant" != control ]; then
        (cd "$root" && git apply -) < "$study/preparation.patch"
        {
            case "$variant" in check|both|count-check) echo '#define PREP_CHECK' ;; esac
            case "$variant" in trace|both|count|count-check) echo '#define PREP_PROBE' ;; esac
            case "$variant" in count|count-check) echo '#define PREP_COUNT' ;; esac
            cat "$root/$sourceFile"
        } > "$tmp/Study.cs"
        mv "$tmp/Study.cs" "$root/$sourceFile"
    fi
    dotnet run --file "$root/$study/Preparation.cs" -c Release -- "$variant" "$tmp/smoke" smoke
done
for variant in control check trace both count count-check; do
    root="$tmp/$variant"
    dotnet run --file "$root/$study/Preparation.cs" -c Release --no-build -- "$variant" "$tmp/results"
done
mkdir "$tmp/reverse"
cp "$tmp/results"/*.json "$tmp/reverse/"
for variant in check control; do
    dotnet run --file "$tmp/$variant/$study/Preparation.cs" -c Release --no-build -- "$variant" "$tmp/reverse"
done
echo "$tmp"
```

The `results` directory holds one CSV per build and the reference JSON for each case. The `reverse` directory
holds the repeat in reverse order. Times are in microseconds. Group by case, worker limit and token for complete
calls or by case and request for stops. Compare the median of each group.

| Original | Candidate | What the driver records |
| --- | --- | --- |
| `control` | `check` | Time and bytes per complete public call without probes |
| `trace` | `both` | Time from the request to exit and catch, then markers for the next operation |
| `count` | `count-check` | The same markers and counts of work after the request, without reporting times |

[source]: ../../src/Axiotypic.Statistics.Regression/RegressionPermutationTest.cs
[fit]: ../../src/Axiotypic.Statistics.Regression/GeneralizedLinearModel.cs
[design]: ../../../docs/cancellation-and-progress.md#preparing-permutation-blocks

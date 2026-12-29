# Checking for cancellation before least-squares refinement

Keep the shared solver unchanged for now. In these [Gaussian permutations](README.md#models), a check after the initial
QR solve spared the requesting worker all refinement and evaluation of the fitted rows. With one worker, median time
from request to worker exit fell from 2.10 ms to 0.019 ms. A request just inside refinement missed the check and still
had to wait for both operations.

This is the saving for a deliberately timed request. The trial cannot say how often a real request arrives between entry
to the solve and the end of QR. The cost to uninterrupted callers also remains uncertain. Before changing the shared
path, repeat the small solves on an idle machine and measure how often applications wait in this part of a fit. Count
scoring reuses a fitted model and would gain nothing.

## Where a request stops work

The solver uses the QR factors of the design to get initial coefficients. It then uses the residuals to correct the
coefficients, and evaluates each row to produce fitted values and residuals. The proposed check runs after the initial
solve and before any refinement. Even without it, the permutation worker checks before each solve and after the second
one.

[RefinementTrace.cs](RefinementTrace.cs) records entry and exit inside every parallel loop body. The first worker to
reach a chosen point claims the request and cancels the caller's token on that thread.

- **Before evaluation** follows the shuffle and precedes the existing check.
- **After QR** follows the initial solve in the reduced model and precedes the proposed check.
- **During refinement** follows preparation of the workspace, just before the worker accumulates corrections.

Each timing gives the median and longest observed wait across nine requests in microseconds. Exit ends at the last body
to finish. Catch ends when the caller catches cancellation. Allocation is the median from call entry through the catch,
in decimal kilobytes. The last column counts trials with two bodies active at the request. Both builds here include the
same probes.

| Request | Limit | Check | Exit (µs) | Catch (µs) | kB | Both |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| Before evaluation | 1 | No | 16 / 36.9 | 41.6 / 206.9 | 9,448 | 0 |
| Before evaluation | 1 | Yes | 18.8 / 36.4 | 60.4 / 133 | 9,450 | 0 |
| Before evaluation | 2 | No | 22 / 25.4 | 58.2 / 80888.1 | 9,457 | 4 |
| Before evaluation | 2 | Yes | 18 / 25.8 | 10740.3 / 54653 | 9,452 | 3 |
| After QR | 1 | No | 2099.2 / 9028.9 | 2122.5 / 9050.7 | 11,550 | 0 |
| After QR | 1 | Yes | 19.3 / 34 | 51.6 / 92.7 | 11,029 | 0 |
| After QR | 2 | No | 2091.8 / 28909.5 | 6870.5 / 28929.7 | 11,820 | 7 |
| After QR | 2 | Yes | 20.2 / 13200.9 | 4753.9 / 54404.3 | 11,298 | 5 |
| During refinement | 1 | No | 2970.1 / 32701.2 | 2992.2 / 32744.8 | 11,553 | 0 |
| During refinement | 1 | Yes | 2024.7 / 57408.2 | 2062.4 / 57455.5 | 11,551 | 0 |
| During refinement | 2 | No | 2015.7 / 23958.7 | 3317.2 / 90528.4 | 11,820 | 8 |
| During refinement | 2 | Yes | 1959.5 / 11218 | 3293.4 / 11252.8 | 11,827 | 7 |

With two workers and the check, one request after QR took 54.40 ms to reach the caller. The last body had exited after
20.2 µs in that call. Another check in the solver cannot shorten the wait after that exit.

### Work after a request

No later body, statistic evaluation or solve began in the 108 measured interruptions. No evaluation of a permutation
statistic finished after the request. The table totals the other marks across nine calls, including work on a second
thread. All counts were zero for a request before evaluation. A QR finish excludes the finish that triggered the
request.

| Request | Limit | Check | QR finishes | Refinements started | Refinements finished | Row evaluations finished |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| After QR | 1 | No | 0 | 9 | 9 | 9 |
| After QR | 1 | Yes | 0 | 0 | 0 | 0 |
| After QR | 2 | No | 3 | 12 | 12 | 12 |
| After QR | 2 | Yes | 2 | 0 | 0 | 0 |
| During refinement | 1 | No | 0 | 0 | 9 | 9 |
| During refinement | 1 | Yes | 0 | 0 | 9 | 9 |
| During refinement | 2 | No | 2 | 2 | 11 | 11 |
| During refinement | 2 | Yes | 2 | 0 | 9 | 9 |

The driver checks the requesting worker's marks separately. When a request came after QR without the check, that worker
always started and finished refinement and finished evaluating the rows. With the check it did none of that work. When
cancellation came during refinement, the same worker finished both operations in both builds. A second worker could
still avoid starting refinement. These counts refer to the recorded timestamps. A worker can pass its check before
another calls `Cancel`.

Every interrupted call threw `OperationCanceledException` with the caller's token. Every body had exited by the catch
and no partial result came back. With a separate copy of the reference files, running the `trace` program with the
argument `both` failed at the first request after QR because the original worker went on to refine.

## Uninterrupted calls

The [input generator](Cases.cs) uses the [same formula](README.md#models) for every size. The standalone cases use the
full design, an intercept and one predictor. Each call solves for the original response with the stored QR factors. The
public method takes no token. Each round measured 1,024 calls on 16 rows and two on 65,536 rows. The permutation case
repeats the Gaussian comparison on 65,536 rows with seed 17 and eight random orders per call. Each order fits the
reduced and full designs. The worker limit and token order reverse each round. A live token can receive a request but
never does in these calls.

Each timing gives median elapsed time / median process CPU time per call across nine rounds after three warmups. CPU
time includes other runtime threads, including compilation, and reading the allocation counters. It can exceed elapsed
time. The byte columns give median allocation on the calling thread for a standalone solve and across the process for a
permutation call. Validation runs outside the measurements.

### Without probes

| Case | Limit | Token | Original | Check | Original bytes | Check bytes |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| 16 rows (µs) | 1 | default | 20.98 / 6.71 | 36.56 / 4.80 | 504 | 504 |
| 65,536 rows (ms) | 1 | default | 2.64 / 3.64 | 2.64 / 3.32 | 1,048,824 | 1,048,824 |
| Permutation (ms) | 1 | default | 397.74 / 78.40 | 308.31 / 75.04 | 34,618,904 | 34,621,248 |
| Permutation (ms) | 1 | live | 368.53 / 85.90 | 314.83 / 78.86 | 34,625,096 | 34,619,376 |
| Permutation (ms) | 2 | default | 151.58 / 95.83 | 219.53 / 80.90 | 34,889,448 | 34,883,744 |
| Permutation (ms) | 2 | live | 215.46 / 87.26 | 188.63 / 78.92 | 34,891,696 | 34,883,296 |

### With probes

| Case | Limit | Token | Original | Check | Original bytes | Check bytes |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| 16 rows (µs) | 1 | default | 28.81 / 10.79 | 10.13 / 9.81 | 504 | 504 |
| 65,536 rows (ms) | 1 | default | 2.59 / 2.59 | 2.57 / 2.82 | 1,048,824 | 1,048,824 |
| Permutation (ms) | 1 | default | 331.01 / 76.38 | 359.54 / 79.79 | 34,629,048 | 34,627,704 |
| Permutation (ms) | 1 | live | 257.25 / 82.85 | 384.29 / 87.42 | 34,629,864 | 34,626,576 |
| Permutation (ms) | 2 | default | 129.41 / 81.09 | 234.11 / 81.09 | 34,899,312 | 34,892,336 |
| Permutation (ms) | 2 | live | 150.76 / 74.31 | 207.11 / 77.73 | 34,886,744 | 34,890,144 |

The probes add a list of marks per body. On one worker with a live token the observed median allocation rose by 4,768
bytes for the original and 7,200 bytes for the candidate. Runtime activity also affects these figures. Neither
standalone case changed its measured allocation.

Other jobs shared the host. Repeating the two builds without probes in reverse order changed the small solve from 20.98
to 9.68 µs for the original and from 36.56 to 3.79 µs for the candidate. Median process CPU time for the one-worker live
batch went from 85.90 to 80.02 ms for the original and from 78.86 to 83.76 ms for the candidate. The direction of the
difference depends on the launch. These runs cannot isolate a time cost for either the token check or the probes.

All four builds and both repeats reproduced the control's coefficients and residuals byte for byte for both standalone
sizes. All 216 completed permutation calls reproduced the ordered statistics, seed and result fields. No permutation
failed and both probability bounds were 1/9.

## Repeat the comparison

These runs used Release JIT with the default runtime settings, SDK 11.0.101 and runtime 11.0.1 on an Apple M3 Max with
48 GiB of memory and macOS 27.3.1 Arm64. Start at the repository root. Keep the four copies outside the checkout. The
control uses the original libraries. The [candidate patch](refinement-check.patch) passes the Gaussian permutation token
to all three calls to `SolveAndRefine`, including calls for a small part of a response. The [probe
patch](refinement-trace.patch) marks work in both versions. Neither patch changes the installed library.

```sh
set -e
study=numerics/benchmarks/RefitCancellation
tmp=$(mktemp -d)
for variant in control check trace both; do
    root="$tmp/$variant"
    mkdir "$root"
    git archive 953f2f42e9ebee2cb8b912403a849348c143e6be698dce29cbc013b1253d856a | tar -xf - -C "$root"
    git archive 5c4d57a5 "$study" | tar -xf - -C "$root"
    case "$variant" in
        check|both) (cd "$root" && git apply -) < "$study/refinement-check.patch" ;;
    esac
    case "$variant" in
        trace|both) (cd "$root" && git apply -) < "$study/refinement-trace.patch" ;;
    esac
    dotnet run --file "$root/$study/Refinement.cs" -c Release -- "$variant" "$tmp/results"
done
echo "$tmp/results"
```

Append `smoke` to the run command for one measured round. [Refinement.cs](Refinement.cs) records the elapsed and process
CPU times in microseconds and the bytes per call. The files named after the variants hold complete calls. The two files
ending in `-stops.csv` hold requests. Group by worker limit and token or request point within each case. For each run
keep the same output directory so the control supplies the reference results for the other three builds.

To reverse the two runs without probes, use the same shell and the reference files from the first run.

```sh
mkdir "$tmp/reverse"
cp "$tmp/results"/*.bin "$tmp/reverse/"
for variant in check control; do
    dotnet run --file "$tmp/$variant/$study/Refinement.cs" -c Release --no-build -- "$variant" "$tmp/reverse"
done
```

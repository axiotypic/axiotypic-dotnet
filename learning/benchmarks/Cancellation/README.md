# How much work continues after cancellation?

[Issue #1002](https://github.com/axiotypic/axiotypic-dotnet/issues/1002) follows up on two different measurements.
[The prediction trial](https://github.com/axiotypic/axiotypic-dotnet/pull/863) found a 159.2 ms gap between checks.
[The training trial](https://github.com/axiotypic/axiotypic-dotnet/pull/961) saw up to 45.84 ms from a request to an
exception. A request near the end of a long gap can still have a short wait.

**Check between sorts and encoding chunks in serial tree preparation.** After a stop during the first sort, the trainer
still sorted all 12 columns. A trial check reduced this to one. The prediction already checked each training pair. No
canceled reader reached the next pair, even when two readers shared the model.

These runs used a 16-core Apple M3 Max with 48 GiB of memory on macOS 27.3.1 Arm64, SDK 11.0.101 and .NET 11.0.1. Both
copies used Release JIT with default runtime settings. Other jobs shared the machine. Single times and byte counts in
the tables are medians. A pair of times gives the median and maximum, in that order. Times are in milliseconds. These
observations place no upper bound on other runs.

`Runner` ends when the synchronous call unwinds. `Caller` ends when the waiting caller catches the exception.
`Last body` ends at the last exit from a column sort, encoding chunk or split evaluation, including exits on
cancellation. All three start immediately before the request. [Measurement details](#repeat-the-measurements) cover
gaps, scheduling and what each instrumented run counts.

## A single low-noise prediction

For joint predictions that average over kernels and an unknown variance, see the [joint prediction trial](Joint.md).

After warm-ups with 32 and 100 rows, I fit three models per case. I called `PredictLatent` twice at 0.05 on each model.
The unmodified build alternated fits without a token and fits with a live token. The instrumented build used a live
token. The [300-row input](../../../docs/cancellation-and-progress.md#gaussian-process-predictions) uses `i / 300` and
`sin(2πx)` for i from 0 to 299, a squared exponential kernel of variance 1 and length scale 0.2, and noise variance
0.000001. I fixed the fit seed at 42. The first call evaluated 45,150 distinct training covariances. The second reused
all of them. Each gap column summarizes the longest interval between two checks per uninterrupted call.

| Build and call | Elapsed | Thread CPU | Bytes | Gap |
| --- | ---: | ---: | ---: | ---: |
| Unmodified, no token, fresh | 3,033.02 | 1,961.47 | 1,796,630,184 | - |
| Unmodified, no token, repeat | 72.56 | 52.60 | 117,932,384 | - |
| Unmodified, live token, fresh | 3,687.19 | 1,912.48 | 1,796,638,224 | - |
| Unmodified, live token, repeat | 111.78 | 57.85 | 117,932,384 | - |
| Probes, live token, fresh | 4,062.23 | 1,880.69 | 1,796,630,304 | 93.206 / 110.560 |
| Probes, live token, repeat | 138.28 | 62.58 | 117,932,384 | 43.585 / 44.795 |

Each uninterrupted instrumented call visited 90,300 pairs. The longest fresh gap spanned a cache miss and used 0.055 ms
of thread CPU in 110.560 ms elapsed. The longest repeat gap spanned a cached pair and used 0.016 ms of CPU in 44.795 ms.
A finer check inside an evaluation would save little of either wait. Reading both clocks at each check also costs time.
On repeats the median CPU time with probes rose by 4.73 ms over the live-token case. On fresh calls the CPU medians went
in the other direction, so these three observations cannot resolve a small cost.

I also stopped three calls at each point in the instrumented build. Each request let one unit finish. The prediction
runs on one thread, so its exit is the last worker exit for that request.

| Request | Runner | Caller | Runner CPU | Completed |
| --- | ---: | ---: | ---: | --- |
| Repeat, pair 20,000 | 0.031 / 90.221 | 0.095 / 90.482 | 0.032 / 4.564 | One pair |
| Repeat, correction solve | 0.206 / 0.240 | 0.334 / 0.364 | 0.206 / 0.240 | One solve |
| Fresh, query covariance 150 | 0.067 / 0.088 | 1.143 / 2.799 | 0.068 / 0.089 | One kernel evaluation |
| Fresh, pair 20,000 | 0.065 / 0.072 | 0.140 / 15.331 | 0.065 / 0.072 | One pair |
| Shared, pair 20,000 | 0.126 / 0.128 | 0.181 / 0.187 | 0.127 / 0.129 | One pair |

The first repeat cancellation took 90.221 ms to unwind, including 4.564 ms of runner CPU. This was also the first
exception on that path. The other two stops took 0.031 and 0.026 ms. At the fresh pair, 15.260 ms of the longest caller
wait came after the synchronous call had exited.

On the fresh model I requested cancellation while the model evaluated training pair 20,000 for the first time. On the
repeat and shared calls I stopped just after the check for that pair, before the lookup. The shared model starts with an
empty cache. A second reader pauses at its first pair while the first reader stops. The wait for that reader to reach
the pair precedes the request. It then finishes independently. I retried each canceled prediction on the same fitted
model. The retries, concurrent readers and uninterrupted predictions agreed bit for bit on the mean, variance and count
of clamped variances.

## Boosted trees

I used continuous inputs from `BoostedTreesTests.MakeData`, with 12 columns, generator seed 450 and a 10% chance of a
missing value in each cell. Each large fit holds out 20% of the rows and samples 80% of the training rows and 80% of the
columns. I set the tree limit to eight, the learning rate to 0.2 and patience to three rounds on mean absolute error.
For 8,192 rows I rotated the order of plain fits, unread monitors and monitors read every 5 ms at each worker limit.
Three warm-up groups preceded seeds 84801 through 84812. An 8,192-row fit allows eight leaves per tree. A 65,536-row fit
allows 16.

I compared all predictions, held-out row indices, scores from round zero onward and counts of completed and retained
trees. They agreed across builds and worker limits, including a separate four-row example that completed three rounds
but kept only one tree.

| Rows | Limit | Case | Elapsed | Bytes | Gap |
| ---: | ---: | --- | ---: | ---: | ---: |
| 8,192 | 1 | Plain | 19.30 | 2,244,160 | - |
| 8,192 | 1 | Unread | 14.30 | 2,245,040 | - |
| 8,192 | 1 | Poll | 12.64 | 2,245,136 | - |
| 8,192 | 1 | Probes | 13.92 | 2,244,896 | 4.88 / 9.00 |
| 8,192 | 1 | Trial | 17.64 | 2,244,896 | 2.91 / 26.20 |
| 8,192 | 4 | Plain | 21.78 | 2,280,936 | - |
| 8,192 | 4 | Unread | 20.05 | 2,281,396 | - |
| 8,192 | 4 | Poll | 23.17 | 2,281,364 | - |
| 8,192 | 4 | Probes | 17.97 | 2,281,592 | 5.56 / 11.71 |
| 8,192 | 4 | Trial | 25.81 | 2,281,096 | 9.93 / 12.61 |
| 65,536 | 1 | Plain | 172.30 | 17,069,936 | - |
| 65,536 | 1 | Probes | 131.11 | 17,069,020 | 38.07 / 71.70 |
| 65,536 | 1 | Trial | 132.67 | 17,066,664 | 16.76 / 39.00 |
| 65,536 | 4 | Plain | 153.93 | 17,416,760 | - |
| 65,536 | 4 | Probes | 172.54 | 17,421,104 | 16.74 / 26.01 |
| 65,536 | 4 | Trial | 179.22 | 17,433,944 | 12.53 / 108.33 |

The probe and trial fits used unread monitors. The trial added three check sites in preparation. For 8,192 rows the
median paired increase over plain fits was 720 bytes unread and 1,040 bytes with polling at one worker, or 796 and 632
bytes at four. For 65,536 rows the median paired changes from probes to trial were +1.68 ms and -408 bytes at one
worker, or -1.32 ms and +1,120 bytes at four. These are differences within seeds. Process allocation includes runtime
activity. Timing variation across builds and seeds makes the cost of the trial checks uncertain.

In all 12 large single-worker fits with existing checks, the longest gap included column preparation. With four workers
the longest trial gap of 108.33 ms included a split evaluation. The runner may also have waited for other workers. The
duration alone cannot tell us how long the column scan took.

### A reader requests a stop

In separate 65,536-row fits, the reader slept for 1 ms after seeing the starting prediction. `poll` records the actual
delay to the request. `first` records how many trees had completed when the reader first saw a prediction. The table
includes only readers that saw round zero. Four unmodified single-worker readers first saw tree one. Their caller waits
were 15.596 / 21.625 ms. All 48 requests led to exceptions with the caller's token. No tree count changed between a
request and the catch, although six fits published tree one while the reader slept.

| Build and limit | Stops | Poll | Last body | Runner | Caller | Tail |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Unmodified, 1 | 8 | 1.33 / 2.51 | - | 0.200 / 43.003 | 9.503 / 43.270 | 0.379 / 10.125 |
| Unmodified, 4 | 12 | 1.53 / 2.19 | - | 0.399 / 5.134 | 2.830 / 11.041 | 0.086 / 9.951 |
| Probes, 1 | 12 | 1.28 / 1.70 | 0.021 / 20.641 | 0.118 / 20.642 | 7.131 / 20.689 | 2.535 / 10.054 |
| Probes, 4 | 12 | 1.27 / 2.72 | 0.109 / 0.136 | 2.592 / 11.344 | 4.883 / 20.057 | 1.052 / 8.713 |

The last-body times cover six stops with one worker and three with four. Across the 12 instrumented single-worker
requests, six split evaluations, three samples and one held-out block finished after cancellation. At four workers, four
split evaluations and one score finished. In one fit, two active workers each finished a split evaluation. The probes
recorded no new operation starts after these reader requests. A lengthy wait can persist after the loop bodies have
left. For seed 84807 with four workers, the probes found no active loop body at the request. The runner took 11.344 ms
to exit and the caller needed a further 8.713 ms. Task dispatch for these fits took up to 45.640 ms before training even
began.

### Requests during specific operations

The probes request cancellation at the first entry to each operation, after its check if it has one. Scoring uses the
first tree's score, after scoring the starting prediction. The callback case requests a stop from inside the metric,
then sleeps for 5 ms before computing the same value. The trial adds checks after validation, before each column sort
and before each encoding chunk. Each row below covers 12 requests per worker limit on 65,536 rows. The numbers in
parentheses give the limits.

| Request | Last body (1) | Runner (1) | Caller (1) | Last body (4) | Runner (4) | Caller (4) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Before validation | - | 1.515 / 9.410 | 1.609 / 14.488 | - | 0.920 / 2.629 | 1.042 / 10.611 |
| Before validation, trial | - | 0.465 / 11.559 | 3.811 / 11.602 | - | 0.301 / 0.793 | 0.421 / 10.501 |
| Sort column | 38.695 / 68.819 | 38.718 / 68.844 | 39.254 / 68.965 | 2.877 / 13.350 | 2.896 / 13.374 | 3.014 / 23.642 |
| Sort column, trial | 2.656 / 21.041 | 2.657 / 21.041 | 4.119 / 21.089 | 2.776 / 3.815 | 2.794 / 3.829 | 2.914 / 8.823 |
| Encode chunk | 2.258 / 19.364 | 2.741 / 19.823 | 2.788 / 19.865 | 0.127 / 0.237 | 0.143 / 0.258 | 0.185 / 1.917 |
| Encode chunk, trial | 0.136 / 0.145 | 0.136 / 0.146 | 0.184 / 0.207 | 0.130 / 0.304 | 0.146 / 0.326 | 0.198 / 10.376 |
| Sample rows | - | 0.542 / 1.270 | 0.600 / 2.809 | - | 0.505 / 0.810 | 0.568 / 7.631 |
| Build leaf | 0.141 / 0.314 | 0.142 / 0.315 | 0.189 / 10.361 | - | 0.138 / 0.259 | 0.187 / 6.976 |
| Scan split | 0.075 / 0.080 | 0.076 / 0.081 | 0.121 / 7.562 | 0.065 / 0.181 | 0.086 / 0.207 | 0.217 / 3.061 |
| Update leaf rows | - | 0.021 / 0.028 | 0.064 / 0.093 | - | 0.023 / 0.075 | 0.064 / 5.685 |
| Update unsampled rows | - | 0.130 / 0.222 | 0.177 / 2.287 | - | 0.137 / 0.219 | 0.188 / 0.261 |
| Predict held-out rows | - | 0.118 / 0.127 | 0.166 / 9.157 | - | 0.118 / 0.182 | 0.165 / 1.616 |
| Score | - | 0.144 / 15.690 | 0.190 / 15.732 | - | 0.149 / 0.746 | 0.189 / 3.896 |
| Inside metric | - | 13.001 / 21.689 | 13.050 / 21.732 | - | 5.914 / 12.440 | 5.982 / 17.191 |

With one worker the loops with existing checks started 11 more sorts and 19 more encoding chunks after the request. The
trial finished just the current sort or chunk. Median runner CPU dropped from 31.317 to 2.658 ms for sorting and from
2.732 to 0.137 ms for encoding. With four workers, the existing parallel loop stopped after one sort and one or two
chunks. Only one fit began an extra chunk. I would keep the parallel path as it is.

A request before validation let the trainer check the inputs and divide the rows into training and holdout sets. The
trial skipped the division. Median runner CPU fell by less than 1 ms. A stop during sampling let one sample finish. Leaf
construction completed one leaf value. The serial loop then entered the first split body, where the check stopped it
before the scan. A request during a split let one column scan finish. Updating predictions finished one leaf's rows or
one block of 4,096 rows. Scoring finished one metric. No phase request published a completed tree.

The callback cases spent only 0.213 and 0.218 ms of median runner CPU at limits one and four, despite the waits. The
library must wait for a caller's function to return. More checks cannot shorten that function, a running sort, a single
kernel evaluation or time waiting for a thread. I would leave the remaining checks alone.

The [follow-up comparison](Preparation.md) tests the two checks in the serial loops against the original code.
It includes the small inputs that use these loops even when the caller allows several workers.

## Repeat the measurements

Use the SDK in `global.json`. From the repository root in a POSIX shell, run the following commands. The two copies keep
[the temporary probes](probe.patch) out of the working tree. Use a new output directory for each run.

```sh
set -e
study=learning/benchmarks/Cancellation
tmp=$(mktemp -d)
for variant in original probe; do
  root="$tmp/$variant"
  mkdir -p "$root/$study"
  git archive e9f2a41232641aedc488768183704f39ed20f45b73831e151d6f1c45ef93c994 | tar -x -C "$root"
  git archive b321a5d9 "$study" | tar -x -C "$root"
done
(cd "$tmp/probe" && git apply -) < "$study/probe.patch"
for variant in original probe; do
  dotnet build "$tmp/$variant/$study/Run.cs" -c Release
done
for variant in original probe; do
  dotnet run --no-build --file "$tmp/$variant/$study/Run.cs" -c Release -- "$variant" "$tmp/results"
done
echo "$tmp/results"
```

For a smoke test, append `smoke` after `"$tmp/results"` on the `dotnet run` line for both copies. This uses one repeat,
64 training points with noise variance 0.0000001 to force refinement, a stop at pair 100, all three orders on 8,192 rows
and one seed on 65,536 rows. No test depends on elapsed time.

[Cases.cs](Cases.cs) saves unmodified results as binary files, then compares subsequent results byte for byte.
[Probe.cs](Probe.cs) writes one CSV row per measured call to `original.csv` or `probe.csv`. All durations use
milliseconds. To repeat a table calculation, group by case, row count, worker limit and stop point. Use only `complete`
for uninterrupted calls and `canceled` for stop times. A late reader can miss a fit or receive a model if the request
falls after the last check. The driver records those outcomes separately.

- `dispatch` runs from queuing a task to entering its delegate. `elapsed` covers the synchronous library call on that
  thread. `bytes` measures allocation around a completed call, on that thread for predictions or across the process for
  training. The probes record zero in this field for stopped calls. Setup, monitor construction, dispatch and result
  checks fall outside the measured call.
- `gap` measures the longest interval between two token checks **on the thread running the call**. It can include
  waiting for other workers. `phase` names the latest operation the thread entered in that interval. On macOS, `cpu`
  uses the runner thread's CPU clock. For predictions `gapCpu` measures CPU time in the same interval as `gap`. Elapsed
  time less CPU time can include suspension, runtime pauses and blocking. It cannot identify the scheduler's
  contribution alone or measure other threads' work.
- `lastBody`, `runner` and `caller` all start just before `Cancel()`. They end when the last column, encoding or split
  body reaches the end of its `finally` block, when the synchronous call unwinds and when the waiting caller catches the
  exception with its own token. A blank body time means no such exit after the request or no probes. `runnerCpu` covers
  the runner interval only when that thread requested cancellation. `tail` includes task completion, waking the caller
  and handling the exception.
- `work` counts entries after the request by phase. A `Done` suffix counts completions, including units already under
  way. The triggering entry precedes the request. Other workers can pass a check before the request and enter work after
  it. `active` samples the number inside loop bodies just before cancellation. `before` and `after` count published
  trees at the request and on return to the caller.

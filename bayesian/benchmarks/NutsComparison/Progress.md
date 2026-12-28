# Observe NUTS chains while they run

This internal prototype lets a reader poll a fit. It never decides how long to sample. The reader sees the
last publication from each chain. Neither the monitor nor its messages hold a reference to the sample, the
model, the private initialization record or any draw array.

The [completion comparison](Completion.md) shows how C# and F# callers can schedule a fit and wait for workers to stop.

## What a reader sees

Give `NutsSampler.SampleMonitored` a fresh `NutsProgress` with the requested chain count. Choose one zero-based
unconstrained coordinate and a positive reporting interval. The defaults are coordinate 0 and 32 transitions.
Call `Read()` from an independent reader. The sampler creates no reader thread and never calls consumer code.

- Chains wait until a worker starts them. Warm-up reports the step for the next transition, the number of
  completed warm-up transitions, metric updates and warm-up divergences. The step is absent during initial search.
- Sampling reports the frozen step, the final warm-up counts and separate counts for retained transitions and
  their divergences. Only retained draws enter the agreement statistics.
- Each writer publishes an immutable value at phase changes, after the initial step search, every reporting
  interval within a phase, after a metric change and at retained powers of two starting at two. The final
  publication includes every retained transition, even when the interval does not divide the requested length.
- A reader can miss every intermediate publication. A gap of k between successive sequence numbers on the same
  chain means k − 1 missed updates. There is one current value per chain, with no backlog or backpressure.
  Different chains can advance between the reads in one poll.
- A terminal run status follows the return of all workers. Failure and cancellation leave the last published
  counts visible. They can lag the interruption. Cancellation still throws and a recorded worker failure
  still returns the error without partial draws. A monitor cannot be reused.

## Provisional agreement

Choose the largest power of two no greater than the smallest published retained count. Denote this common
prefix length by 2n. Ignore all later draws, including those of a worker that has already finished. For example,
if the counts are 1,000 and 37, use the first 32 draws of both. A faster chain saves the first and second half
moments for each power of two. The writer fills each slot once before publishing that count. The 29 slots
per chain cover every possible prefix from 4 through 2³⁰ for a signed 32-bit draw count.

Compute the classical split R-hat for the selected coordinate on its original unconstrained scale. Let W be
the average sample variance of the halves and V the sample variance of their means, with two halves per chain.
Report `sqrt((n − 1) / n + V / W)`. Report the largest divided by the smallest whole-prefix sample standard
deviation across chains separately. Equal means can hide a scale difference from the first statistic.

Both fields are nullable. The status distinguishes one chain, fewer than four common draws, a constant chain,
zero variance within the halves and arithmetic outside the finite range. The monitor uses running moments.
It emits neither the coordinate values nor their means.

These summaries remain provisional even in the last snapshot. A short prefix can appear to agree before
chains separate, and one coordinate can miss disagreement elsewhere. Neither statistic quantifies Monte Carlo
error for a probability or quantile. Keep the final rank-normalized and folded split checks, bulk and tail
effective sample sizes and energy diagnostics on all completed draws. Any stopping proposal needs a separate
study of premature stopping, missed tails and sensitivity to the worker schedule.

## Measure the cost

Run from the repository root with the usual Release JIT defaults.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Run.cs -c Release -- --progress
```

Use the independent normals and pooled radon regression from the [comparison](../../../docs/bayesian-nuts/Comparison.md).
Use 500 warm-up transitions, 1,000 retained draws, target acceptance 0.8 and one worker per chain. Warm both
paths with seed 28000 for each model and chain count. Alternate which runs first over seeds 28001 through 28006.
Each pair must match in positions, diagnostics, tuning and saved record bytes before scoring.

Time the whole recorded fit, including monitor construction. Count managed allocations across all threads with
`GC.GetTotalAllocatedBytes`. This includes unrelated process activity. Isolate construction on the calling
thread and measure 10,000 reads of a completed monitor separately. A slow reader pays for the polls it makes.
The allocation totals measure cumulative traffic. Old snapshots can be collected once their readers release them.

## Results

The [36 paired fits](progress.jsonl) ran in one Windows x64 process with 32 logical processors, SDK 11.0.101
and .NET 11.0.1. Monitoring preserved every draw, diagnostic, final tuning value and saved record byte in all
36 pairs. No fit had a retained divergence or depth hit. Over the reported quantities the largest final
rank-normalized R-hat was below 1.005, with bulk ESS above 1,200 and tail ESS above 1,000.

Each row summarizes six seeds. The two time columns give median milliseconds. Change is the median of the six
within-seed relative changes, so its sign can differ from the difference of the column medians. Setup measures
the monitor allocation. Extra bytes is the median increase in whole-fit allocation including setup. Read costs
are medians of the separate polling measurements.

| Target | Chains | Off (ms) | On (ms) | Change | Setup (bytes) | Extra bytes | Publications | Read (µs) | Bytes per read |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Independent | 2 | 24.68 | 24.64 | 0.7% | 3736 | 11380 | 116 | 0.32 | 152 |
| Independent | 4 | 17.32 | 20.36 | 0.3% | 7416 | 22264 | 232 | 0.45 | 168 |
| Independent | 8 | 15.96 | 16.09 | 0.9% | 14776 | 44408 | 464 | 0.79 | 200 |
| Pooled radon | 2 | 183.32 | 195.53 | -4.6% | 3736 | 10912 | 116 | 0.06 | 120 |
| Pooled radon | 4 | 153.76 | 154.87 | -2.6% | 7416 | 22096 | 232 | 0.08 | 136 |
| Pooled radon | 8 | 190.78 | 197.96 | 10.4% | 14776 | 44520 | 464 | 0.14 | 168 |

Median time changes on independent normals stayed within 1%. With eight chains on radon the median increase was
10.4%, but individual changes ranged from −18% to +161%. The monitored fit ran faster in 19 of 36 pairs. This
variation obscures small timing effects. Two radon pairs even showed lower total allocation with the monitor.
Process totals alone cannot isolate writer costs.

Each chain published 58 times. Polling only at completion misses 57 updates. Each extra chain added 1,840 bytes
of setup. The last provisional estimate used 512 draws per chain on coordinate zero. Final scores used all 1,000
retained draws and all quantities specified in the comparison.

### Why this cannot decide when to stop

In `EarlyAgreementCanPrecedeSeparation`, two chains alternate −1 and 1 for four draws. The scale ratio is one
and the classical split R-hat is about 0.707. Their next four draws alternate around opposite means of 10
and −10. At eight draws the split R-hat exceeds two. Even perfect agreement on an early scale and a low R-hat
can precede clear disagreement. This example illustrates the risk without estimating a false stopping rate.

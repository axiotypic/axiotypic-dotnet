# How much memory does a grouped check need?

**Keep only the statistics when the question is fixed and the response matrix exceeds the memory budget.**
For 20 batches both approaches fit easily. For a year of batches the counts alone exceed the budget below.
Use the full check for response intervals, PIT or a statistic you have yet to choose.

## Workload and budget

The [workflow example](../../samples/Workflow/README.md) compares two processes. Repeat its original 20 batches
of ten trials with new row keys for each day. This is a synthetic scale test. A year of 250 working days
gives 5,000 batches. Use the common rate with a Beta(2, 2) prior. Draw 8,000 rates in one chain (seed 10),
then simulate binomial counts (seed 11). This matches the number of joint draws in the example. No fit is needed.

Before measurement, allow **256 MiB (268,435,456 bytes)** of additional live managed memory for one check.
On an assumed 1 GiB worker that reserves three quarters for the runtime, model, draws and other tasks.
This budget applies to this experiment only. Choose a budget for your own worker.

The initial measurement of `Generate` with the full check on the original implementation gave 320,256,800 bytes
for 5,000 rows and 8,000 draws. Even the lower bound of 8 × 5,000 × 8,000 = 320,000,000 bytes for the counts
exceeds the budget. At 20 rows the initial check used 1,537,848 bytes. This difference warrants an opt-in path.

## Reproduce the comparison

Run these commands separately from the repository root. Each starts a new process. Use the SDK in `global.json`
and leave tiered compilation, dynamic PGO and ReadyToRun at their defaults.

```shell
dotnet run --file bayesian/benchmarks/PredictiveMemory/Run.cs -c Release --
dotnet run --file bayesian/benchmarks/PredictiveMemory/Run.cs -c Release -- --reduced
```

Both commands use Release JIT. Each grid point uses a compiled model, source draws and keyed groups prepared
before timing. The timed operation simulates the counts, computes the spread and two group totals, then computes
the absolute gap within each draw. It ends before exporting values or comparing results. The first call in each
row is separate from the median of the next three calls. Only the first row starts with a cold prediction path.

For each workload, measure the heap in three additional runs outside the timing loop. Subtract a collected
baseline with the inputs and replay reference still live. Sample `GC.GetTotalMemory(true)` on the final spread
and group callbacks and with the four results live after the contrast. The table gives the largest of these
differences. This estimates peak retained managed bytes at those points. It excludes process overhead and can
miss temporary allocations between samples. Small differences can reflect runtime activity.

## Results

On Windows x64 with an Intel Core Ultra 9 285H and .NET SDK 11.0.101, process creation to entry took
404.0 ms for the full run and 233.7 ms for the reduced run. These times exclude the SDK build. Here are the
measurements on the same implementation with and without retaining responses.

| Rows | Draws | Full bytes | Reduced bytes | Full first ms | Reduced first ms | Full median ms | Reduced median ms |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 20 | 1,000 | 193,936 | 33,240 | 39.00 | 111.58 | 18.65 | 20.04 |
| 20 | 8,000 | 1,537,912 | 257,240 | 288.76 | 158.24 | 64.85 | 23.42 |
| 500 | 1,000 | 4,033,912 | 42,352 | 92.31 | 52.20 | 75.86 | 45.47 |
| 500 | 8,000 | 32,257,912 | 257,240 | 721.75 | 396.10 | 754.39 | 552.09 |
| 5,000 | 1,000 | 40,046,088 | 106,296 | 898.31 | 481.35 | 705.05 | 532.63 |
| 5,000 | 8,000 | 320,257,912 | 282,520 | 5959.38 | 5066.57 | 6869.99 | 5806.26 |

At 5,000 batches and 8,000 draws the observed peak fell from 305.4 MiB to 276 KiB, a reduction of 99.91%.
The median rose slightly for the smallest job and fell for the other five. Timings varied with machine load.
The reason to choose this path is the memory saving. Both paths simulate all the same outcomes.

The reduced calculation keeps one double per draw for the spread and each group, plus one for the gap once
computed. That is 256,000 bytes of results at 8,000 draws. Working space includes one simulated dataset and
the group slices. It grows with the rows in one dataset. The retained results grow with draws and the number
of groups. A group per observation can cost as much as keeping all the counts.

## Check the numbers

The program compares the observed statistic, every replicated value in draw order and both inclusive and strict
tails for all four results. In the reduced run it also repeats the full calculation outside the measurements
and fails on any mismatch. The table gives two checksums for replay. Spread is the number of batches times the
sum of squared counts minus the squared total. Gap is the absolute difference between the two group totals.

| Rows | Draws | Sum of replicated spreads | Sum of replicated gaps |
| ---: | ---: | ---: | ---: |
| 20 | 1,000 | 734,620 | 4,764 |
| 20 | 8,000 | 6,087,152 | 39,918 |
| 500 | 1,000 | 488,410,741 | 23,945 |
| 500 | 8,000 | 3,987,513,608 | 197,322 |
| 5,000 | 1,000 | 48,730,330,500 | 75,706 |
| 5,000 | 8,000 | 399,950,095,995 | 631,779 |

All six comparisons matched. In this common-rate example none of the simulated spreads or gaps reached
the observed value. A zero simulated share does not prove the event is impossible. The
[workflow programs](../../samples/Workflow/README.md) also check a balanced assignment with ties at zero.

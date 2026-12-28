# Cancellation during posterior summaries

**Check between quantities and within a large quantity.** A stop during the first of 128 small quantities left
127 untouched. With as many values in a single quantity, row checks saved no work. For a stop requested as chain
diagnostics began, a check just after those diagnostics cut the median wait from 23.21 ms to 0.88 ms. It skipped
ranking, the remaining diagnostics and the interval.

For a future cancellation overload, check before shared setup, before each quantity and before returning the table.
Within a row, check after copying draws, after the original chain diagnostics, on both sides of the rank sort,
between the tail, score and folded calculations and before computing intervals. For weighted draws, check after
the effective sample size calculation and around the interval sort. Keep a single synchronous calculation.
The probe changes no published API.

These checks cannot interrupt a sort. Consider splitting a sort or a chain calculation only if callers need a
shorter delay than that step takes on their data. Row checks alone would suffice if callers work only with small
rows and can wait for one to finish. Measure the cost again on their inputs before committing to an API.

## Measured stops

The table reports median milliseconds from requesting cancellation to catching it. Each request came just after
the proposed check at the start of the named work. The last column counts phases of the first row avoided by
checking inside it, in addition to any later rows avoided by both policies.

| Case | Request | Rows only | Within rows | First check within a row | Extra phases avoided |
| --- | --- | ---: | ---: | --- | ---: |
| many | Chain diagnostics | 0.113 | 0.010 | Before preparing ranks | 10 |
| vector | Chain diagnostics | 0.082 | 0.009 | Before preparing ranks | 10 |
| deep | Chain diagnostics | 23.21 | 0.88 | Before preparing ranks | 10 |
| scalar | Chain diagnostics | 33.49 | 0.88 | Before preparing ranks | 10 |
| shortest | Chain diagnostics | 34.55 | 0.90 | Before preparing ranks | 10 |
| weighted | Chain diagnostics | 0.578 | 0.099 | Before mean and spread | 4 |
| largeWeighted | Chain diagnostics | 11.37 | 1.71 | Before mean and spread | 4 |
| deep | Rank sort | 31.13 | 7.91 | Before checking tails | 8 |
| largeWeighted | Interval sort | 8.28 | 9.25 | Before scanning weights | 1 |

Requests during setup stopped at the first quantity under both policies. They avoided all rows. In the deep case
the row policy detected the request in 6.4 microseconds and the caller caught it in 20.1 microseconds, both medians.
For a request during the first chain calculation the same policy started ten more phases after that calculation.
The phase policy started none.

A request at the weighted sort saved only the final scan and row construction. The measured delay rose in the
larger case. The scan took a median 0.39 ms, small beside the variation in sort time. All 378 recorded stop trials
threw with the caller's token. All complete calls matched the original table byte for byte.

## Complete calls and gaps between checks

Values are medians over nine trials except in the last column. Total time and allocation come from the original
build. Setup and row times come from separate traces. For each trace, take the median and maximum over its rows
and the maximum over all its phases. The last column gives the single longest phase across all traces for that
case. Times include any pauses while the process waits for the CPU.

| Case | Total (ms) | Bytes | Setup (µs) | First row (ms) | Median row (ms) | Longest row (ms) | Longest phase (ms) | Largest observed gap (ms) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| many | 17.96 | 9,083,992 | 4.0 | 0.119 | 0.078 | 0.615 | 0.426 | 8.45 bulk diagnostics |
| vector | 9.23 | 4,556,056 | 0.4 | 0.076 | 0.071 | 0.187 | 0.116 | 1.09 chain diagnostics |
| deep | 34.61 | 9,962,720 | 6.5 | 30.74 | 30.74 | 30.74 | 13.29 | 37.15 rank preparation |
| scalar | 27.96 | 9,962,608 | 8.8 | 48.75 | 48.75 | 48.75 | 18.87 | 36.12 rank sort |
| shortest | 32.88 | 9,962,920 | 8.2 | 28.67 | 28.67 | 28.67 | 8.19 | 32.66 interval |
| weighted | 0.67 | 98,984 | <0.1 | 0.576 | 0.576 | 0.576 | 0.426 | 0.46 interval sort |
| largeWeighted | 12.48 | 3,146,408 | 0.9 | 10.00 | 10.00 | 10.00 | 7.36 | 27.36 chain diagnostics |

In the deep case the median rank sort took 7.64 ms, assigning scores took 3.94 ms and the central interval took
1.14 ms. The shortest interval took 7.80 ms on the same draws. These gaps estimate how long work could continue
if a request arrived just after a check. They exclude the cost of throwing and catching the exception.

The machine also ran other jobs. For example, rank preparation in the deep case took a median 0.15 ms and once
took 37.15 ms. Neither the maxima nor the medians bound the delay on another run. Both probe policies call the
same hooks. Only the phase policy tests for cancellation inside a row. Complete deep calls took 22.52 ms with row
checks and 22.26 ms with phase checks. The paired difference ranged from 35.96 ms faster to 15.77 ms slower with
phase checks. This run cannot resolve the cost of the extra checks.

## What the runs cover

[Run.cs](Run.cs) uses seed 42 throughout. Each quantity produces one row of the table. The two main cases keep the
number of scalar values fixed at 131,072. Both use standard normal priors, four chains, 100 warmup transitions per
chain, maximum tree depth 3 and one worker. These draws exercise the summary code. The run does not assess sampler
accuracy.

| Case | Call | Chains | Draws per chain | Quantities |
| --- | --- | ---: | ---: | ---: |
| many | `DrawSet.Summary` on two vectors | 4 | 256 | 128 |
| vector | `VariableDraws.Summaries` on the first vector | 4 | 256 | 64 |
| deep | `DrawSet.Summary` on a scalar | 4 | 32,768 | 1 |
| scalar | `VariableDraws.Summaries` on the same scalar | 4 | 32,768 | 1 |
| shortest | Same scalar, shortest contiguous interval | 4 | 32,768 | 1 |
| weighted | `DrawSet.Summary` on reweighted prior draws | 1 | 4,096 | 1 |
| largeWeighted | Same weighting rule on more draws | 1 | 131,072 | 1 |

The first five cases give every draw equal weight. The last two follow
[PosteriorBenchmarks](../Axiotypic.Statistics.Bayesian.Benchmarks/PosteriorBenchmarks.cs). They use independent standard
normal prior draws and pass `x / 2` as the log weight increment to `Reweight`, with its default smoothing and
normalization. The driver requests a 90% interval in every case. Only the shortest case changes the default equal tails.

## How the probe works

The [patch](probe.patch) adds calls to [Probe.cs](Probe.cs) in a temporary copy of the library. Both policies check
at entry to the rank cache helper, before copying each quantity and after the table has all its rows. The last check
can discard a finished table but saves no work. The phase policy also checks between steps within a row.

- Setup includes allocating the shared array for normal scores and starting enumeration. The first quantity fills
  the cache as it assigns scores to ranks. Later quantities can reuse those scores. Weighted draws skip this cache.
- The unweighted path copies the draws, checks the original chains, sorts the draws to get ranks, checks both tails,
  assigns scores, checks the bulk of the distribution and checks the folded ranks. Folding compares distances
  from the median to detect differences in spread. The last steps compute the mean, standard deviation and interval.
- The weighted path copies the draws, estimates effective sample size, computes the mean and standard deviation
  and finds interval endpoints. The probe splits that last step into copying weights, sorting pairs and scanning
  cumulative weight.

The driver builds the inputs once outside the timers. It discards five warmup trials per case and records nine.
[original.csv](original.csv) records elapsed time and bytes allocated on the calling thread around the unmodified
call. [probe.csv](probe.csv) records complete calls with each policy in alternating order, then a separate call
that timestamps every phase. The phase columns give the longest gap for each kind of work in that call. The
`quantity` column times the initial copy and label setup. Row times include everything up to the next row or the
final check. All CSV times use microseconds.

[stops.csv](stops.csv) records separate calls with a fresh cancellation source. The driver requests a stop inside
setup before cache allocation, at the first chain check after copying draws, or just before the first sort.
It calls `Cancel()` on the same thread just after the proposed check, so the named work still runs. It times from
just before that call to detection (`untilCheck`) and to catching the exception with the same token (`untilCatch`).
There is no other worker to join. The trace counts phases run after the request (`ran`), phases avoided (`skipped`)
and entire rows left unstarted (`untouchedRows`). A phase count gives no time estimate.

For each case the original run saves an ordered binary copy of the interval settings, row names and all ten
numeric fields, including both endpoints, every diagnostic and the Monte Carlo standard error. Every complete call
must reproduce those bytes, including the bit patterns of unavailable statistics. Cancellation must throw with the
requested token. The driver fails if it misses a stop or cannot find the probe.

## Reproduce the run

The run used an Apple M3 Max with 48 GiB of memory, macOS 27.3 Arm64, .NET SDK 11.0.101 and runtime 11.0.1.
It used the Release JIT with default runtime settings. Run these commands in a POSIX shell from the repository root.
They keep both source copies, binary references and CSV files in a temporary directory.

```sh
study=bayesian/benchmarks/PosteriorSummaries
tmp=$(mktemp -d)
for variant in original probe; do
    mkdir -p "$tmp/$variant/$study"
    git archive f2a7d990 | tar -xf - -C "$tmp/$variant"
    git archive da78a504 "$study" | tar -xf - -C "$tmp/$variant"
done
(cd "$tmp/probe" && git apply -) < "$study/probe.patch"
for variant in original probe; do
    dotnet build "$tmp/$variant/$study/Run.cs" -c Release || exit 1
done
for variant in original probe; do
    dotnet run --no-build --file "$tmp/$variant/$study/Run.cs" -c Release -- "$variant" "$tmp/results" || exit 1
done
```

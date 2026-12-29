# Cancellation during posterior summaries

**Check between quantities and within a large quantity.** A stop during the first of 128 small quantities left
127 untouched. With as many values in a single quantity, row checks saved no work. The
[summary overloads](../../Posterior-draws.md#cancel-a-summary-table) also check between steps
within each quantity. They can skip the rank sort if the request comes during the first chain diagnostics.
They cannot interrupt a sort already in progress.

## Cost of the public calls

[Checks.cs](Checks.cs) repeats the [seven cases](#what-the-runs-cover) with the same seed, draw counts and
intervals. The control is the library at `953f2f42`, which already shares buffers across rows and reuses the
sorted draws for intervals. Comparing with the earlier probe would include the effects of those changes.

Each entry gives the median elapsed time in milliseconds and median bytes allocated on the calling thread
over nine calls after five warmups. The control ran first in a separate process. The revised build alternated
the existing call and the new overload with a live token. Neither timed call used a phase observer. Every
complete table matched the control byte for byte, including the names, order, diagnostics and intervals.

| Case | Control (ms) | Existing (ms) | Live (ms) | Control bytes | Existing bytes | Live bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| many | 14.47 | 12.31 | 12.63 | 188,736 | 189,696 | 188,784 |
| vector | 6.18 | 4.68 | 4.63 | 132,608 | 131,088 | 131,088 |
| deep | 56.28 | 51.07 | 57.29 | 6,817,008 | 6,817,040 | 6,817,040 |
| scalar | 29.81 | 46.50 | 24.71 | 6,816,824 | 6,816,840 | 6,816,840 |
| shortest | 47.21 | 34.34 | 29.35 | 6,816,976 | 6,817,008 | 6,817,008 |
| weighted | 0.695 | 0.649 | 0.633 | 98,984 | 99,016 | 99,016 |
| largeWeighted | 12.97 | 10.22 | 10.78 | 3,146,408 | 3,146,440 | 3,146,440 |

The single-row calls allocated 16 more bytes on the variable and 32 more bytes on the draw set. Allocation
varied between trials for tables with several rows. Other jobs shared the machine. In the deep case, the live call
ranged from 43.65 ms faster to 86.89 ms slower than the existing call in the same pair. These timings cannot
resolve the cost of a token check.

## Stops in the revised calculation

Separate runs requested cancellation on the calling thread just after the check at the start of the named
work. All 189 recorded requests threw with the original token. The current phase finished and no later phase
began. Requests in setup skipped every row. The table gives median milliseconds to catch the exception and
counts the later rows spared by a request in the first row.

| Case | Setup (ms) | Chain diagnostics (ms) | Sort (ms) | Later rows spared |
| --- | ---: | ---: | ---: | ---: |
| many | 0.023 | 0.011 | 0.045 | 127 |
| vector | 0.018 | 0.010 | 0.044 | 63 |
| deep | 0.021 | 0.890 | 7.49 | 0 |
| scalar | 0.020 | 0.917 | 19.16 | 0 |
| shortest | 0.019 | 0.891 | 7.59 | 0 |
| weighted | 0.003 | 0.108 | 0.480 | 0 |
| largeWeighted | 0.014 | 1.698 | 7.86 | 0 |

For unweighted draws the two requests within a row spared ten phases after the initial chain diagnostics
or eight after the rank sort. For weighted draws the corresponding counts were four after computing effective
sample size and one after sorting values with their weights. The latter skipped only the interval scan.

## Selected quantities and individual elements

[Checks.cs](Checks.cs) also compares the original signatures and the token overloads for selections and individual
elements. The selection contains all 128 quantities from `many` in their original order. The element is the single
quantity from `deep`. The two weighted cases use `largeWeighted`. Each complete result matched the corresponding
whole table at `5f03cec6a` byte for byte. The driver wraps an element for comparison only after measuring it.

These are medians of nine calls after five warmups in Release JIT with `DOTNET_PROCESSOR_COUNT=4`. The driver
alternates calls with and without a live token on the same build. Both calls had the same median allocation. Other
jobs ran on the machine, so the differences in elapsed time do not isolate the cost of a check.

| Case | Original signature (ms) | Live token (ms) | Bytes | Stop during chain diagnostics (ms) | Stop during sort (ms) |
| --- | ---: | ---: | ---: | ---: | ---: |
| selected | 7.88 | 7.91 | 188,336 | 0.011 | 0.037 |
| selectedWeighted | 10.23 | 10.41 | 3,146,192 | 1.616 | 7.44 |
| element | 17.66 | 17.86 | 6,816,544 | 0.858 | 7.27 |
| elementWeighted | 10.03 | 9.97 | 3,145,944 | 1.616 | 7.27 |

Separate calls requested cancellation during setup, during the first chain diagnostics or during the sort.
All 108 requests threw with the original token. No later phase began. A stop during the first chain diagnostics
spared ten phases for an unweighted quantity and four for a weighted one. In `selected` it also spared 127 rows.
The last two columns measure the wait from the request until the caller caught the exception.

## Repeat the public comparison

The Release JIT run used default settings on an Apple M3 Max with 48 GiB of memory, macOS 27.3.1 Arm64,
.NET SDK 11.0.101 and runtime 11.0.1. Run from the repository root. Only the temporary copy lets the driver use
the internal phase observer. Both drivers share [inputs and checks](SummaryCases.cs).

`original.csv` and `checks.csv` record complete calls. `requests.csv` records delays and work skipped.
All CSV times use microseconds. To reproduce the selection and element comparison, use `5f03cec6a` in place of
`953f2f42` and omit the command that copies the study from `f3963514`. The newer control already includes the driver.

```sh
set -e
study=bayesian/benchmarks/PosteriorSummaries
lib=bayesian/src/Axiotypic.Statistics.Bayesian
tmp=$(mktemp -d)
mkdir "$tmp/original" "$tmp/current"
git archive 953f2f42 | tar -xf - -C "$tmp/original"
git archive HEAD | tar -xf - -C "$tmp/current"
git archive f3963514 "$study" | tar -xf - -C "$tmp/original"
head -3 "$lib/DrawSet.cs" > "$tmp/current/$lib/Access.cs"
printf '%s\n' '[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Checks")]' \
    >> "$tmp/current/$lib/Access.cs"
dotnet run --file "$tmp/original/$study/Run.cs" -c Release -- original "$tmp/results"
dotnet run --file "$tmp/current/$study/Checks.cs" -c Release -- "$tmp/results"
```

## Measured stops

The earlier probe added checks within each row. When a request came as chain diagnostics began in the deep case,
the median wait fell from 23.21 ms to 0.88 ms. The probe changed no public API.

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

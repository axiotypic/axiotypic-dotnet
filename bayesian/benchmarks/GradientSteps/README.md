# The steps around a simple likelihood

A model with a simple likelihood, such as normal measurements with a level and a slope for each group, spends most of
its gradient on lookups, products and additions.
[Issue 1823](https://github.com/axiotypic/axiotypic-dotnet/issues/1823) asks for cheaper steps.
[Gradients.cs](Gradients.cs) times a density and its gradient and compares the values from two builds of the library.

## Result

Times are in microseconds for one density and its gradient on one thread. They come from the `profile` command of
[ManyGroups](../ManyGroups/README.md), as the median of five runs of each build.

| Model | Parameters | Rows | Before | After | Times as fast | Lowest and highest of five pairs |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| `linear` | 1,006 | 4,000 | 40.7 | 25.2 | 1.61 | 1.60 to 1.64 |
| `linear` | 5,006 | 20,000 | 194.1 | 116.0 | 1.67 | 1.65 to 1.69 |
| `linear` | 15,006 | 60,000 | 642.2 | 380.0 | 1.69 | 1.67 to 1.71 |
| `items` | 1,000 | 9,400 | 139.2 | 131.3 | 1.06 | 1.06 to 1.11 |
| `items` | 5,000 | 49,400 | 875.8 | 795.0 | 1.10 | 1.09 to 1.12 |
| `items` | 15,000 | 149,400 | 2,721 | 2,454 | 1.11 | 1.09 to 1.11 |
| `growth` | 970 | 1,500 | 364 | 352 | 1.03 | 1.00 to 1.05 |
| `growth` | 4,990 | 7,800 | 2,002 | 1,964 | 1.02 | 1.02 to 1.04 |
| `growth` | 15,084 | 23,700 | 6,124 | 6,020 | 1.02 | 1.01 to 1.04 |

The issue asked for `linear` to be at least 1.25 times as fast at each size, and for no other model to take more than 5%
longer. Both hold. `items` and `growth` gain less because their likelihoods take most of the time.

## What changed

**One step for a sum by row (A).** In `a + (b * x) + level[group] + (slope[group] * x)`, each lookup, product and
addition used to write a vector that only the next one read. Each term now goes straight into the result, and its
derivatives go straight to the parameters. The additions keep the order of the expression. The derivatives of each
parameter also add up in the same order as before. An operation that would change that order keeps its own step.

**Clearing less (C).** From 4,096 rows a model works in blocks, and up to 32 parts of the rows each keep a copy of the
derivatives that they share. Each part used to clear and add up a whole copy. Now it uses only the range of groups that
its rows look up. This helps most when rows of the same group are close together, as they are here. If each part looks up
groups from the whole range, it saves nothing.

**Adding several rows at a time (D).** The derivatives of `a` and `b` are sums over all rows. They used to add one row
after another, so each addition waited for the one before. They now keep eight sums and combine them at the end. The
issue did not list this one.

## Each candidate

The first four rows apply one candidate to the library as it was. The next three leave one candidate out of the final
version. Each time is the median of nine runs of `time`, in microseconds, with the nine builds in turn.

| Version | 4,000 rows | 20,000 rows | 60,000 rows | Times as fast |
| --- | ---: | ---: | ---: | --- |
| Before | 40.2 | 194.0 | 614.2 | |
| A alone: one step for a sum by row | 29.2 | 158.3 | 498.3 | 1.38, 1.23, 1.23 |
| B alone: write the first derivative instead of clearing | 40.5 | 181.7 | 565.8 | 0.99, 1.07, 1.09 |
| C alone: clear and add only the range that a part uses | 40.3 | 176.4 | 558.4 | 1.00, 1.10, 1.10 |
| D alone: add shared derivatives several rows at a time | 36.3 | 175.3 | 561.6 | 1.11, 1.11, 1.09 |
| Final without A | 37.4 | 162.2 | 516.7 | 1.07, 1.20, 1.19 |
| Final without C | 25.5 | 134.8 | 434.8 | 1.58, 1.44, 1.41 |
| Final without D | 29.1 | 138.8 | 439.4 | 1.38, 1.40, 1.40 |
| **Final: A, C and D** | 25.6 | 116.4 | 380.6 | 1.57, 1.67, 1.61 |

- **A, C and D stay.** Leaving out A or D costs time at every size. Leaving out C costs time from 20,000 rows. The model
  with 4,000 rows does not use blocks, so C cannot change it.
- **B is left out.** Alone it helps from 20,000 rows. Once A is in, far fewer vectors need clearing. Added to the final
  version it then saved about 1% or less at each size, in five runs.
- **Skipping the copy of the data is left out too.** Each evaluation copies the column `x` into the workspace. On top of
  B, leaving that out made the gradient 1.08 times as fast with 4,000 rows and 1.01 times with more. Models with few rows
  could gain from it, but it needs its own rules for who reads a column. That is a separate change.

## Whole fits

Each fit has four chains on four threads and the settings of the ManyGroups study. All of these fits pass its
[checks](../ManyGroups/README.md#how-we-measured).

| Parameters | Warm-up and draws per chain | Seed | Before (s) | After (s) | Before (µs per gradient) | After (µs per gradient) | Gradients before | Gradients after | Smallest ESS before | Smallest ESS after |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1,006 | 1,000 and 1,000 | 1 | 4.01 | 2.64 | 48.0 | 33.3 | 333,894 | 317,501 | 1,071 | 751 |
| 1,006 | 1,000 and 1,000 | 2 | 3.94 | 2.56 | 48.2 | 31.5 | 327,379 | 324,924 | 1,044 | 1,009 |
| 1,006 | 1,000 and 1,000 | 3 | 4.44 | 2.82 | 51.9 | 32.9 | 342,088 | 342,500 | 1,114 | 1,071 |
| 5,006 | 1,000 and 2,000 | 1 | 35.6 | 23.5 | 238 | 160 | 597,574 | 588,380 | 964 | 717 |
| 5,006 | 1,000 and 2,000 | 2 | 34.9 | 22.4 | 240 | 152 | 581,590 | 588,956 | 1,070 | 1,298 |
| 15,006 | 1,000 and 2,000 | 1 | 208.2 | 123.1 | 869 | 549 | 957,855 | 896,708 | 1,494 | 1,232 |

The time per gradient is the time of the fit, times four chains, divided by all gradients in warm-up and sampling. It
includes the work of the sampler itself, so it falls by less than the gradient alone. Fits with the same seed have
different draws before and after, so the effective sample size (ESS) differs by chance. The number of seeds is too small
to compare the ESS.

## Models with few rows

The benchmark suite has three models with 1,000 rows. A model of this size does not use blocks. Each time is the median
of three runs of [GradientBenchmarks](../Axiotypic.Statistics.Bayesian.Benchmarks/GradientBenchmarks.cs) for each build,
in turn. None of them takes longer by more than 5%.

| Model | Before (µs) | After (µs) | Times as fast |
| --- | ---: | ---: | ---: |
| `Logistic` | 16.5 | 15.9 | 1.04 |
| `Groups` | 18.8 | 17.9 | 1.05 |
| `Counts` | 69.1 | 68.9 | 1.00 |

## The values

At three positions for each of 18 models, the density has the same bits before and after. The largest relative difference
in one derivative is 4.4 × 10⁻¹³, in `items` with 9,400 rows. The limit was 10⁻¹². The models have from 1,000 to 149,400
rows, so some use blocks and some do not.

**Draws can change for a given seed**, because D adds the shared derivatives in another order. The result has the same
bits for any number of workers.

A and C change no bit. A separate check compared 3,000 random models at four positions each, with one worker and with
four. With D left out, every density and every derivative had the same bits as before. The repository does not hold the
code for that check.

With D, another 2,000 random models gave the same bits of the density. Each position was accepted or refused as before.
D has these effects:

- **Rounding.** A derivative that nearly cancels can come out with other last digits than before. Of the 17 million
  derivatives in the 2,000 models, 280 differed by more than 10⁻¹². Each of them was less than 0.5% of the largest
  derivative in its model. We compared them with values from arithmetic with 60 or more digits. Now 254 are closer to
  these than before, and 26 are further away. Sums of fewer than 16 rows keep the order of the rows, so nothing changes
  there.
- **Overflow.** The model refuses a position if a sum overflows on the way, and that depends on the order. So D also adds
  up the magnitudes. If they leave room for an overflow, the sum runs in the order of the rows, as it did before.

## Limits

- **A late correction.** The whole fits come from a version just before the final one. The correction that followed
  changed no bit of the density or the gradient of any model on this page, at the three positions. The gradient of
  `linear` took the same time before and after it, within 1%. All other times come from the final version.
- **One machine.** It is a shared virtual machine with four processors (Intel Xeon at 2.3 GHz), Linux x64 and .NET SDK
  11.0.101. The ratios can differ elsewhere. We did not measure Arm64.
- **Some runs are slow throughout.** In one of seven earlier runs of the old build, `logistic` and `groups` with 4,096 or
  more rows took 22% to 33% longer than in the others. Other runs of both builds did the same now and then. We do not
  know why. The medians do not depend on it.
- **Simulated data.** Rows of the same group are next to each other. That suits C, and the lookups by group too.

## Reproduce

Run from this folder with the SDK in `global.json`. The baseline is commit 6c688945. For its times, copy
`Gradients.cs` to the same relative path in a checkout of that commit. Its `profile` command stops with an exception, so
copy the `ReverseStep` line of [Profile.cs](../ManyGroups/Profile.cs) as well.

```shell
dotnet run --file Gradients.cs -c Release -- time <results>/after.tsv
dotnet run --file Gradients.cs -c Release -- summary <results>/before.tsv <results>/after.tsv
dotnet run --file Gradients.cs -c Release -- values <results>/after.bin
dotnet run --file Gradients.cs -c Release -- compare <results>/before.bin <results>/after.bin
dotnet run --file ../ManyGroups/Study.cs -c Release -- profile <results>/gradients.jsonl
dotnet run --file ../ManyGroups/Study.cs -c Release -- fit <results>/fits.jsonl linear 5000 standard Position 1-2 1000 2000
```

`time` adds one row per model to the file, so run it several times and alternate the two builds. It lets each model
compile fully before the first clock starts, then takes the median of 15 batches of about 20 ms.

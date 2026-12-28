# Choosing a buffer limit for NUTS

**The experimental 1 MiB per chain was enough through 1,024 coordinates.** At 4,096 and 8,192 coordinates, letting
each chain keep 16 states cut CPU time by 14% and 16% respectively. Both fits finished sooner on every seed.
Expanding from 16 to 31 slots changed median paired CPU time by less than 1% at either size.

For these models, a useful rule to test is to allow **16 states within a fixed memory budget**. Multiply the number
of coordinates by 768 bytes to find the allowance per chain. For example, four active chains at 4,096 coordinates
could keep up to 12 MiB of numeric buffers in total. This rule describes the cases we measured. A different target
can change the shapes of the trees and how many states the sampler needs. We applied the patches to temporary copies.

## Where a larger allowance helped

Each row compares **1 MiB per chain / the listed limit**. Buffer and peak columns are for the four-chain fit.
The percentages are median changes within seeds. Compare limits within a row because the sampling budgets change
between sizes.

| Coordinates | Limit per chain | Slots | Buffers MiB | Allocated MiB | Peak MiB | CPU change | Elapsed change | Seeds finished sooner |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2,048 | 1.5 MiB | 10 / 16 | 3.75 / 4.88 | 200 / 28 | 107 / 110 | −7.3% | +8.8% | 1 of 4 |
| 4,096 | 3 MiB | 5 / 16 | 3.75 / 10.03 | 1,403 / 56 | 192 / 157 | −14.3% | −25.4% | 4 of 4 |
| 8,192 | 6 MiB | 2 / 16 | 3.00 / 15.00 | 813 / 77 | 196 / 187 | −15.7% | −16.1% | 4 of 4 |
| 21,846 | 16 MiB | 0 / 15 | 0 / 40.00 | 2,757 / 212 | 474 / 434 | −7.1% | −27.4% | 3 of 4 |
| 21,846 | 32 MiB | 0 / 31 | 0 / 40.00 | 2,757 / 197 | 474 / 418 | −10.9% | −7.6% | 2 of 4 |

At 4,096 coordinates, the 3 MiB allowance saved 12% to 16% of CPU time across seeds. The corresponding range
at 8,192 coordinates with 6 MiB was 11% to 22%. At 2,048 coordinates, 1.5 MiB saved CPU time on all four seeds
but took longer on three. The machine was under heavy load. CPU time measures work more consistently here.

At 21,846 coordinates, 16 MiB fits 15 states. The largest sampling workspace used 13. Raising the limit to 32 MiB
still saved about 15 MiB of allocations per fit. Warm-up uses separate workspaces. We measured their allocations
but counted filled slots only during retained sampling.

## How much of a smaller allowance was enough

On the smaller models we could reduce the allowance without much change in CPU time or allocation. The table
shows three limits. Each entry gives **managed MiB allocated per fit / CPU milliseconds**.

| Coordinates | Zero | Smaller limit | At that limit | 1 MiB |
| ---: | ---: | ---: | ---: | ---: |
| 29 (schools) | 86.1 / 491 | 64 KiB | 2.2 / 463 | 2.2 / 470 |
| 128 | 331.4 / 395 | 96 KiB | 6.8 / 271 | 6.8 / 273 |
| 256 | 669.4 / 740 | 192 KiB | 13.0 / 528 | 13.0 / 526 |
| 512 | 1,365.8 / 1,594 | 384 KiB | 25.6 / 1,109 | 25.6 / 1,089 |
| 1,024 | 534.2 / 703 | 768 KiB | 13.2 / 552 | 13.3 / 546 |

Those smaller limits and 1 MiB kept the same median buffer bytes in each row. Lowering the cap saves memory only
if a chain would otherwise fill more slots. For example, at 512 coordinates, reducing the limit to 64 KiB cut the
four-chain buffer sum from 0.97 MiB to 0.19 MiB. That saved less than 1 MiB while adding about 1,059 MiB of
allocations and 30% to CPU time.

## How to read the timing and memory differences

Consider the two limits that both hold zero states at 21,846 coordinates. Compared with 1 MiB, the zero limit
changed median paired CPU time by 0.1%. Yet elapsed time ranged from 34% lower to 40% higher across seeds, and
the observed peak ranged from 25 MiB lower to 56 MiB higher. With four seeds, small differences in either measure
give little evidence for choosing a limit. The [full results](limits-summary.csv) include all 60 combinations.

The memory measures can move in opposite directions. At 512 coordinates, moving from zero to 1 MiB per chain
reduced allocations from 1,366 MiB to 26 MiB and raised the median peak from 108 MiB to 117 MiB. At 4,096
coordinates, moving from 1 MiB to 3 MiB increased the buffer sum by 6.28 MiB while the median peak fell by
35 MiB. The buffer budget alone cannot predict peak process memory.

## Numerical checks

The 240 trials timed 720 fits. For each of 36 model and seed pairs the last timed fit had the same checksum
at every limit. The checksum covers all retained positions and transition diagnostics, warm-up summaries, final
step sizes and inverse masses. All 120 trials with seeds 1 and 2 also matched the [previous study](sizes.csv).

No retained transition hit the depth limit. Seed 3 of the schools model had one retained divergence at every limit.
Replaying that seed with the 1 MiB patch alone gave the same divergence and checksum. This warrants checking the
model before using those draws for inference.

Through 512 coordinates the largest rank-normalized split R-hat was 1.0088. The smallest bulk and tail effective
sample sizes were 735 and 526. The larger models used shorter runs to test buffer reuse. R-hat reached 4.76 at
21,846 coordinates, which indicates that the chains disagreed. The checksums establish reproducibility only.
Longer runs may build different trees and change the costs.

## What the limit buys

NUTS explores a tree of possible moves before it picks the next draw. It can reuse temporary states from one tree
in the next tree. Each state needs **48 bytes per coordinate** for the current and trial positions, momenta and
gradients. The [experimental workspace](bounded.patch) allocates states as it needs them. It keeps only whole states
and at most 31 at the default tree depth of 10.

For example, one state at 4,096 coordinates needs 192 KiB. A 1 MiB limit fits five. A 3 MiB limit fits 16.
A 1 MiB limit at 21,846 coordinates falls 32 bytes short of a single state. A zero limit disables reuse between
transitions. The sampler still recycles temporary states within each tree and writes momentum directly into a trial
buffer. This makes zero a control for the limit alone. The [earlier comparison](Bounded.md) used an older sampler.

We measured three kinds of memory.

- **Allocated bytes** count all managed allocations in a fit. Allocating and reclaiming the same space many times
  contributes many times to the total.
- **Buffer bytes** count the numeric arrays in occupied reusable slots at the end of retained sampling. We add the
  four chains' final counts. They may finish at different times. The sum excludes warm-up, overflow and the stored draws.
- **Peak memory** is the largest resident size of the child process that the parent observed during the three timed
  fits. The parent polls about every 5 ms when scheduled, so it can miss brief peaks. This measure includes the runtime,
  retained draws and memory left over from earlier fits in that process.

## Experiment

The [driver](Limits.cs) ran one process at a time on a shared Apple M3 Max with 48 GiB of memory, macOS Arm64,
.NET SDK 11.0.101 and runtime 11.0.1. We used Release JIT with the default runtime settings. The
[benchmark patch](limits.patch) reads a process-specific limit once. It counts occupied slots once per chain after
the last draw. We used the [1 MiB patch](bounded.patch) on revision `6774d256` as the reference.

We used the [same models and budgets](Bounded.md#method) for all limits within each row. The schools model has
correlated effects. The other eight models vary the number of independent normal means. All fits used four chains,
four workers, a target acceptance of 0.9 and diagonal mass adaptation.

| Model | Coordinates | Warm-up per chain | Retained draws per chain |
| --- | ---: | ---: | ---: |
| Schools | 29 | 500 | 1,000 |
| Normal means | 128, 256, 512 | 500 | 1,000 |
| Normal means | 1,024, 2,048, 4,096 | 128 | 128 |
| Normal means | 8,192, 21,846 | 32 | 32 |

The grid starts at zero, 16 KiB, 64 KiB and 256 KiB, then doubles through 32 MiB. We dropped limits that gave the
same number of slots as a smaller limit, always keeping 1 MiB as a reference. We also tested exactly 16 slots from
128 through 8,192 coordinates. Each model ran with four seeds. Seeds 1 and 2 used opposite orders. Seeds 3 and 4
rotated that order by half its length and again reversed it.

Each [trial](Trial.cs) first ran for at least 1.2 seconds, with at least three calibration fits through 512 coordinates
and one above that. It then timed three fits from initialization through the last draw. It excluded model compilation,
projection and checks. Within a seed we used the median elapsed time and the mean CPU time and allocation per fit.
CPU time adds up work across threads. Elapsed time includes waits for a core.

The [summary](limits-summary.csv) gives medians across seeds. For changes we paired each seed with the same seed
at 1 MiB, then took the median change. Percentages can therefore differ from ratios of displayed medians. Negative
changes mean less time or memory. The last two columns count seeds that used less CPU time or elapsed time. The
[raw measurements](limits.csv) also give the four slot counts, collection counts and [diagnostics](README.md#how-to-repeat-the-comparison).

## Reproduce

Use a POSIX shell at the repository root. The commands apply both patches only to a temporary copy.

```sh
study=notes/performance/nuts-memory
tmp=$(mktemp -d)
git archive 6774d256 | tar -xf - -C "$tmp"
mkdir -p "$tmp/$study"
git archive ad934b54 "$study" | tar -xf - -C "$tmp"
(cd "$tmp" && git apply -) < "$study/bounded.patch"
(cd "$tmp" && git apply -) < "$study/limits.patch"
dotnet run --file "$tmp/$study/Compare.cs" -c Release -- limits "$tmp/limits.csv"
dotnet run --no-build --file "$tmp/$study/Compare.cs" -c Release -- summarize "$tmp/limits.csv" "$tmp/summary.csv"
```

To check the recorded measurements alone, run the [summary command](LimitSummary.cs) in the unmodified checkout.

```sh
study=notes/performance/nuts-memory
tmp=$(mktemp -d)
dotnet run --file "$study/Compare.cs" -c Release -- summarize "$study/limits.csv" "$tmp/summary.csv"
diff "$study/limits-summary.csv" "$tmp/summary.csv"
```

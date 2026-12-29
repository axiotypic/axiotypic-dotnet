# Keeping 16 NUTS states per chain

**With at least 2,048 coordinates, the 16-state allowance cut managed allocations by 79% to 96% per fit.** After the
integrator ownership fix, it used less CPU time than the 1 MiB limit in all 20 comparisons at these sizes. It
finished sooner in 11. The fix itself showed no consistent slowdown.

To repeat these measurements, [run the replication script](#replicate-on-another-machine).

## Integrator ownership

A cached state holds a model's log density and gradient. Reusing it with another integrator can give the wrong
first step, even when the models have the same number of coordinates. The
[fix](../../../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/NutsTrajectory.cs) moved the check from the NUTS transition
to the shared momentum refresh method. NUTS still checks once per transition. WALNUTS now checks before drawing
momentum too. We measured valid NUTS fits only.

We built four variants of `main` at `7484994c`. We ran each buffer policy with and without the fix so we could
measure each change separately. The names below match the [raw measurements](ownership.csv).

| Buffer allowance per chain | Before the fix | After the fix |
| --- | --- | --- |
| Up to 16 states within 16 MiB | `before` | `main` |
| Up to 1 MiB | `beforeOneMiB` | `oneMiB` |

The [runner](Ownership.cs) used the same machine, runtime settings, ten model sizes and sampling budgets as the
[original experiment](#method). For each size, each build ran once in each position over the four seeds and
followed each other build once. Each of the 160 processes timed three fits, for 480 fits in total.

We compared builds on the same model and seed. We took the median of the paired percentage changes across four
seeds per size or across all 40 pairs. These changes can differ from the ratios of the displayed medians. Negative
values mean less time or memory. The [summary](ownership-summary.csv) includes the change for each seed.

### Effect of moving the check

At 16 states, CPU time fell in 24 pairs and rose in 16. The median paired change was −0.77%, compared with +0.36%
at 1 MiB. The median change in managed allocations was under 0.01% in magnitude for both policies. Four seeds per
size on a busy machine leave room for a small effect in either direction.

The table holds the 16-state allowance fixed. Before and after show median CPU milliseconds per fit. The CPU range
spans the four observed changes. At nine sizes, the direction varied by seed. Only the 4,096-coordinate model
used less CPU time on every seed.

| Coordinates | Before | After | CPU change | CPU range | Elapsed change | Allocated change | Peak change |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 29 | 467.8 | 454.9 | +0.1% | −4.4% to +1.4% | −3.6% | ≈0% | −2.7% |
| 128 | 287.1 | 281.2 | +0.6% | −5.8% to +8.9% | −6.1% | ≈0% | −1.6% |
| 256 | 562.3 | 552.0 | −0.8% | −5.7% to +1.6% | −4.0% | −0.02% | +1.2% |
| 512 | 1,124.1 | 1,137.6 | −0.7% | −4.0% to +2.9% | −9.6% | −0.01% | −3.3% |
| 1,024 | 526.9 | 526.2 | −2.8% | −4.0% to +4.3% | −6.0% | +0.01% | −4.5% |
| 2,048 | 1,145.2 | 1,174.3 | +1.7% | −1.7% to +2.9% | +33.0% | ≈0% | +1.9% |
| 4,096 | 2,732.6 | 2,707.8 | −1.2% | −2.1% to −0.8% | −12.9% | −0.06% | −2.0% |
| 8,192 | 1,069.3 | 1,065.1 | +1.1% | −3.3% to +2.5% | +0.9% | +0.32% | −9.0% |
| 21,846 | 3,233.1 | 3,214.1 | −1.1% | −1.8% to +3.0% | +6.8% | −0.39% | −5.7% |
| 32,768 | 5,079.1 | 4,918.5 | −2.3% | −6.9% to +4.3% | −23.8% | −0.02% | +8.6% |

Elapsed time fell by a median of 5.2% across all 40 pairs, but changes ranged from a 69% fall to a 126% rise.
For example, at 4,096 coordinates on seed 2, the fixed build used 1% less CPU time yet took more than twice as long
to finish. The load on the shared machine varied too much to attribute a change in elapsed time to the fix.

### Buffer limits after the fix

Each pair gives **1 MiB / 16 states** with the fix in both builds. Allocated MiB count all managed allocations per
fit. Peak MiB measure the largest resident set we observed for the whole process during sampling.

| Coordinates | Allocated MiB | Peak MiB | CPU ms | Elapsed ms | Allocated change | CPU change | Elapsed change |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 29 | 2.17 / 2.26 | 67.3 / 67.7 | 464.7 / 454.9 | 425.6 / 325.2 | +4.0% | ≈0% | +3.7% |
| 128 | 6.75 / 6.75 | 72.5 / 71.8 | 272.1 / 281.2 | 208.1 / 240.7 | ≈0% | +0.9% | +19.7% |
| 256 | 13.02 / 13.02 | 89.0 / 90.9 | 565.4 / 552.0 | 527.5 / 495.0 | −0.1% | −1.9% | −6.6% |
| 512 | 25.60 / 25.57 | 124.3 / 116.8 | 1,170.7 / 1,137.6 | 1,151.7 / 671.5 | ≈0% | −1.3% | −5.3% |
| 1,024 | 13.25 / 13.21 | 83.7 / 84.1 | 543.5 / 526.2 | 239.4 / 307.2 | −0.4% | −2.8% | +7.2% |
| 2,048 | 199.98 / 27.45 | 104.7 / 109.2 | 1,255.2 / 1,174.3 | 743.5 / 972.9 | −86.3% | −3.8% | +13.6% |
| 4,096 | 1,402.70 / 56.17 | 170.5 / 156.5 | 3,089.1 / 2,707.8 | 3,707.8 / 3,113.6 | −96.0% | −13.5% | −20.9% |
| 8,192 | 813.50 / 76.42 | 200.8 / 189.1 | 1,255.8 / 1,065.1 | 1,331.3 / 1,010.5 | −90.7% | −14.7% | −13.6% |
| 21,846 | 2,756.94 / 212.14 | 536.3 / 421.5 | 3,445.0 / 3,214.1 | 3,745.4 / 4,070.7 | −92.2% | −6.9% | +12.6% |
| 32,768 | 4,140.66 / 870.71 | 764.9 / 683.3 | 5,442.0 / 4,918.5 | 5,743.8 / 4,321.9 | −79.0% | −9.0% | −32.7% |

At 2,048 coordinates and above, the median reductions across 20 pairs were 8.3% in CPU time and 90.7% in managed
allocations. The same comparison without the fix saved 8.6% in CPU time and 90.7% in allocations. Across all ten
sizes, the 16-state build with the fix used less CPU time in 34 of 40 pairs and finished sooner in 20.

Fewer allocations did not guarantee a smaller process peak. At 2,048 coordinates, median peak memory rose from
104.7 to 109.2 MiB even as allocations fell by 86%. At 29 coordinates the schools model allocated about 0.09 MiB
more per fit with the 16-state cap.

For every model and seed, the last timed fit in each process matched the other three builds and the
[original checksums](allowance.csv). These cover retained positions, draw diagnostics, step sizes, inverse masses
and warm-up summaries. All four builds reproduced the schools divergence on seed 3 and had no depth limit hits
during retained sampling. The [limits on interpreting the short runs](#checks-on-the-draws) still apply.

## Original buffer comparison

We first compared the two buffer limits before the ownership fix. At 2,048 coordinates and above, the 16-state
allowance reduced allocations by 79% to 96%. It used less CPU time in 19 of those 20 paired comparisons and
finished sooner in 12. Through 1,024 coordinates, median paired CPU time stayed within 1.4% of the reference.

### Results

Each pair gives **1 MiB / 16 states with a 16 MiB ceiling**. Slots are the maximum number of reusable states per
chain. Allocated MiB count all managed allocations per fit. Peak MiB measure the whole process. The last two
columns report the median percentage change within seeds. Negative values mean less time.

| Coordinates | Slots | Allocated MiB | Peak MiB | CPU ms | Elapsed ms | CPU change | Elapsed change |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 29 | 31 / 16 | 2.17 / 2.26 | 69.1 / 69.6 | 473.1 / 478.8 | 434.7 / 410.3 | +1.3% | −9.2% |
| 128 | 31 / 16 | 6.76 / 6.75 | 73.0 / 73.4 | 274.8 / 277.6 | 202.1 / 230.9 | +1.2% | +30.0% |
| 256 | 31 / 16 | 13.03 / 13.02 | 90.1 / 90.4 | 556.9 / 550.5 | 422.5 / 441.1 | +1.0% | +2.9% |
| 512 | 31 / 16 | 25.57 / 25.60 | 138.2 / 119.1 | 1,129.0 / 1,143.0 | 738.5 / 971.4 | −0.9% | +2.1% |
| 1,024 | 21 / 16 | 13.18 / 13.18 | 85.6 / 85.3 | 537.4 / 534.3 | 352.9 / 330.7 | +0.2% | +4.0% |
| 2,048 | 10 / 16 | 200.1 / 27.5 | 110.8 / 108.7 | 1,290.7 / 1,172.6 | 871.7 / 900.1 | −8.4% | −14.6% |
| 4,096 | 5 / 16 | 1,402.8 / 56.2 | 183.9 / 143.5 | 3,029.8 / 2,642.7 | 2,303.5 / 1,503.6 | −14.2% | −35.1% |
| 8,192 | 2 / 16 | 814.1 / 76.3 | 208.5 / 199.1 | 1,272.5 / 1,117.3 | 1,164.8 / 1,207.3 | −10.6% | +2.5% |
| 21,846 | 0 / 15 | 2,757.5 / 212.7 | 509.5 / 431.6 | 3,618.8 / 3,245.5 | 2,916.6 / 3,056.3 | −10.3% | −1.3% |
| 32,768 | 0 / 10 | 4,140.5 / 870.5 | 729.0 / 648.6 | 5,272.3 / 4,909.1 | 6,587.3 / 4,372.6 | −3.8% | −14.5% |

At 4,096 coordinates the new allowance can keep 3 MiB per chain. The old limit fit five states, or 0.94 MiB.
That extra capacity saved about 1,347 MiB of allocations per fit. All four seeds used less CPU time, with savings
from 0.2% to 17.6%. The smallest saving was on the last seed.

At 32,768 coordinates the ceiling limited reuse to ten states. CPU time fell on three seeds but rose by 6.7% on
the fourth. The observed peak rose by 26 MiB on the first seed and fell by 77 to 151 MiB on the others. A larger
allowance raises the amount of memory a chain can keep between draws. The measured process peak also depends on
when the runtime collects and reuses memory.

The schools model at 29 coordinates had a small cost. Allocations rose by about 0.09 MiB per fit and CPU time rose
on every seed. The 16-state limit allows fewer states on small models than the 1 MiB limit did.

The shared machine was busy. At 8,192 coordinates the new sampler used less CPU time on all four seeds but finished
sooner on only one. Elapsed time on another machine may differ.

### Checks on the draws

We timed 240 fits. For all 40 model and seed pairs, the last timed fit in each process gave identical checksums
for retained positions, diagnostics, warm-up summaries, step sizes and inverse masses. All 36 pairs shared with
the [limit study](limits.csv) also matched its checksums.

Neither build hit a depth limit during retained sampling. Each reproduced one divergence in the schools model on
seed 3. Through 512 coordinates the largest rank-normalized split R-hat was 1.0088. The smallest bulk and tail
effective sample sizes were 735 and 526. The shorter runs at 1,024 coordinates and above test performance only.
R-hat reached 4.76 at 21,846 coordinates, so the matching draws do not establish convergence.

### What changed

The [workspace](../../../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/NutsWorkspace.cs) keeps up to 16 states per
active chain. The numeric arrays must also fit in 16 MiB. The sampler creates a state only when a trajectory needs
it. Shallow trees can use fewer slots. Larger trees can still use extra states within a transition.

The [earlier study](Limits.md) found little extra benefit from keeping more than 16 states at 4,096 and 8,192
coordinates. We chose a ceiling of 16 MiB to cover all 16 states through 21,845 coordinates. A larger ceiling would
let a chain keep more states in wider models. Four chains can now keep at most 64 MiB of reusable numeric arrays,
up from 4 MiB under the [1 MiB policy](bounded.patch).

Each state takes 48 bytes per coordinate, or 768 bytes for 16 states. The 1 MiB limit first falls below 16 states
at 1,366 coordinates. The new limit does so at 21,846 coordinates, where 16 states would exceed it by 512 bytes.
At 32,768 coordinates each state needs 1.5 MiB and ten fit. From 349,526 coordinates the sampler can run without
keeping any states for reuse.

### Method

Both builds start with revision `63306245` and the same bounded sampler changes. Only `NutsWorkspace.cs` differs
between the two sampling implementations. The [reference patch](bounded.patch) keeps as many states as fit within
1 MiB and the tree depth limit. Both builds use the same code to refresh momentum, adapt the mass matrix, recycle
states within a tree and copy draws. Neither uses the instrumentation from the earlier sweep.

We ran Release JIT with the default runtime settings, SDK 11.0.101 and runtime 11.0.1 on a shared Apple M3 Max with
48 GiB of memory. The [driver](Comparison.cs) compares the schools model and nine independent normal means models.
We used the [previous sampling budgets](Limits.md#experiment) and added a 32,768-coordinate case with 32 warm-up
steps and 32 draws per chain. Compare builds within each size. The work per fit changes between sizes.

Each fit used four chains and four workers. We ran one process at a time, the reference first for seeds 1 and 3
and the new sampler first for seeds 2 and 4. Each [process](Trial.cs) calibrated for at least 1.2 seconds and timed
three fits. Timing included initialization and warm-up and excluded compilation, projection and checks.

The [raw measurements](allowance.csv) use the [same definitions](README.md#how-to-repeat-the-comparison) as the
earlier comparison. Within a seed we took mean CPU time and allocated bytes per fit, median elapsed time and
the largest resident set that the parent observed during sampling. The parent polls every 5 ms when scheduled and
can miss short peaks. We report medians over seeds. For changes we calculated each percentage between builds on
the same seed before taking the median. These percentages can differ from ratios of the displayed medians.

## Reproduce

### Replicate on another machine

For [#971](https://github.com/axiotypic/axiotypic-dotnet/issues/971), use a quiet machine with more than 16 physical
cores, more than 48 GiB of RAM and a different CPU architecture from the original Arm64 host. A dedicated x86-64
machine is one option. Keep the .NET runtime defaults and leave the worker count at four. Record any competing
work and swapping during the run. The second machine changes several factors, so a difference cannot isolate
the effect of CPU architecture.

Run from the repository root with the SDK in `global.json` and Git history containing `7484994c` and `63306245`.
Use a new or empty directory for each command. The optional setup check runs all four builds on the schools model
with seed 1, checks that they agree and writes `smoke.csv`.

```shell
dotnet run --file notes/performance/nuts-memory/Replicate.cs -c Release -- smoke artifacts/nuts-check
```

When the machine is quiet, run the full comparison.

```shell
dotnet run --file notes/performance/nuts-memory/Replicate.cs -c Release -- run artifacts/nuts-run
```

[`Replicate.cs`](Replicate.cs) builds the four sampler variants in a temporary directory. It runs the same
[balanced schedule](Ownership.cs) as the original experiment, one process at a time. Each process times three
fits. Keep the following files together.

| File | Contents |
| --- | --- |
| `machine.txt` | Command, revisions, OS, SDK, runtime, architecture and available hardware and load readings. |
| `ownership.csv` | All 160 process records, including the elapsed times of the 480 fits. |
| `ownership-summary.csv` | Per-seed changes and medians in the [original summary format](ownership-summary.csv). |
| `comparison.md` | Original and replication results by size, including the range and the count of pairs that saved both CPU and elapsed time. |
| `diagnostics.csv` | Original and replication checksums and diagnostics for the last fit in each process, grouped by model and seed. |

Complete any missing fields in `machine.txt` before sharing the results. The script samples load and cumulative
swap counters before and after sampling on Linux and macOS. On Windows, record physical cores, RAM, CPU load
and paging from Task Manager. Review the results before publishing them.

To analyze a saved full run without rebuilding the samplers or timing more fits, use the same checkout and a
fresh output directory.

```shell
dotnet run --file notes/performance/nuts-memory/Replicate.cs -c Release -- compare artifacts/nuts-run/ownership.csv artifacts/nuts-review
```

The script pairs each build with its reference on the same machine, model and seed. It rejects incomplete or
duplicate records, unexpected run order or worker counts, and differences between the four builds on one host.
If the results differ from [the original run](ownership.csv), it lists the affected models and seeds and still
writes the comparison. Check leapfrog counts, divergences and diagnostics before interpreting timing changes.
Floating-point differences across architectures can change the sampled paths and the amount of work per fit.

### Integrator ownership comparison

Run from the repository root in a POSIX shell. The earlier patch supplies the pre-fix trajectory and the 1 MiB
workspace. Only those two files vary between the four sampler builds.

```sh
set -e
study=notes/performance/nuts-memory
src=bayesian/src/Axiotypic.Bayesian/Sampling
tmp=$(mktemp -d)
mkdir -p "$tmp/main" "$tmp/old"
git archive 7484994c | tar -xf - -C "$tmp/main"
git archive 63306245 "$src" | tar -xf - -C "$tmp/old"
(cd "$tmp/old" && git apply -) < "$study/bounded.patch"
for build in before oneMiB beforeOneMiB; do
    cp -R "$tmp/main" "$tmp/$build"
done
for build in before beforeOneMiB; do
    cp "$tmp/old/$src/NutsTrajectory.cs" "$tmp/$build/$src/"
done
for build in oneMiB beforeOneMiB; do
    cp "$tmp/old/$src/NutsWorkspace.cs" "$tmp/$build/$src/"
done
for build in main before oneMiB beforeOneMiB; do
    dotnet run --file "$tmp/$build/$study/Compare.cs" -c Release -- path
    dotnet run --no-build --file "$tmp/$build/$study/Compare.cs" -c Release -- path > "$tmp/$build.path"
done
git archive ad934b54 "$study/Ownership.cs" | tar -xf - -C "$tmp/main"
dotnet run --file "$tmp/main/$study/Ownership.cs" -c Release -- \
    "$(cat "$tmp/main.path")" "$(cat "$tmp/before.path")" \
    "$(cat "$tmp/oneMiB.path")" "$(cat "$tmp/beforeOneMiB.path")" "$tmp/ownership.csv"
```

### Original comparison

Run from the repository root in a POSIX shell at this change. Both builds use the same base revision and driver.
The second build replaces only the workspace in the reference patch.

```sh
study=notes/performance/nuts-memory
src=bayesian/src/Axiotypic.Bayesian/Sampling
tmp=$(mktemp -d)
for variant in reference candidate; do
    mkdir -p "$tmp/$variant/$study"
    git archive 63306245 | tar -xf - -C "$tmp/$variant"
    git archive ad934b54 "$study" | tar -xf - -C "$tmp/$variant"
    (cd "$tmp/$variant" && git apply -) < "$study/bounded.patch"
done
git archive ad934b54 "$src/NutsWorkspace.cs" | tar -xf - -C "$tmp/candidate"
dotnet run --file "$tmp/reference/$study/Compare.cs" -c Release -- path
baseline=$(dotnet run --no-build --file "$tmp/reference/$study/Compare.cs" -c Release -- path)
dotnet run --file "$tmp/candidate/$study/Compare.cs" -c Release -- allowance "$baseline" "$tmp/allowance.csv"
```

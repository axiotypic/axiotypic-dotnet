# Keeping 16 NUTS states per chain

**The 16-state allowance reduced allocations by 79% to 96% on models with at least 2,048 coordinates.** It used less
CPU time in 19 of those 20 paired comparisons and finished sooner in 12. Through 1,024 coordinates, median paired
CPU time stayed within 1.4% of the reference.

## Results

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

## Checks on the draws

We timed 240 fits. For all 40 model and seed pairs, the last timed fit in each process gave identical checksums
for retained positions, diagnostics, warm-up summaries, step sizes and inverse masses. All 36 pairs shared with
the [limit study](limits.csv) also matched its checksums.

Neither build hit a depth limit during retained sampling. Each reproduced one divergence in the schools model on
seed 3. Through 512 coordinates the largest rank-normalized split R-hat was 1.0088. The smallest bulk and tail
effective sample sizes were 735 and 526. The shorter runs at 1,024 coordinates and above test performance only.
R-hat reached 4.76 at 21,846 coordinates, so the matching draws do not establish convergence.

## What changed

The [workspace](../../../bayesian/src/Axiotypic.Bayesian/Sampling/NutsWorkspace.cs) keeps up to 16 states per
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

## Method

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

Run from the repository root in a POSIX shell at this change. Both builds use the same base revision and driver.
The second build replaces only the workspace in the reference patch.

```sh
study=notes/performance/nuts-memory
src=bayesian/src/Axiotypic.Bayesian/Sampling
tmp=$(mktemp -d)
for variant in reference candidate; do
    mkdir -p "$tmp/$variant/$study"
    git archive 63306245 | tar -xf - -C "$tmp/$variant"
    cp "$study"/*.cs "$tmp/$variant/$study/"
    (cd "$tmp/$variant" && git apply -) < "$study/bounded.patch"
done
cp "$src/NutsWorkspace.cs" "$tmp/candidate/$src/"
dotnet run --file "$tmp/reference/$study/Compare.cs" -c Release -- path
baseline=$(dotnet run --no-build --file "$tmp/reference/$study/Compare.cs" -c Release -- path)
dotnet run --file "$tmp/candidate/$study/Compare.cs" -c Release -- allowance "$baseline" "$tmp/allowance.csv"
```

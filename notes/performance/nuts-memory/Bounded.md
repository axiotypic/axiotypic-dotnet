# Bounded buffer reuse in NUTS

**The [experimental sampler](bounded.patch) keeps up to 1 MiB of numeric buffers per active chain.** At 256
coordinates, this reduced managed allocations per fit from 684 MiB to 13 MiB. The process used about 87 MiB at its
observed peak. The garbage collector can reclaim the same memory many times during a fit, so the two measures can
move in different directions.

The cap allows four chains to keep up to 4 MiB of these buffers between transitions. This study tested one cap.
The [follow-up study](Limits.md) compares limits from zero to 32 MiB per chain.

## Results

Each pair gives **baseline / bounded**. Slots are the maximum number of states the workspace can keep. Allocations
count bytes over a fit. Peak is the largest resident size of the whole process observed during the timed fits.
Each table entry averages the two seed results. Elapsed time uses the median of the three fits for each seed.
CPU time and allocations use the mean. The reduction compares the two allocation columns before rounding.

| Model | Coordinates | Slots | Allocated MiB | Reduction | CPU ms | Elapsed ms | Peak MiB |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Normal means | 1 | 31 | 4.77 / 0.69 | 85.6% | 14.5 / 12.5 | 5.9 / 11.1 | 66.5 / 63.1 |
| Logistic curve | 2 | 31 | 7.27 / 0.74 | 89.8% | 28.9 / 29.5 | 13.3 / 15.2 | 63.5 / 64.1 |
| Normal means | 8 | 31 | 19.97 / 1.01 | 94.9% | 39.6 / 37.8 | 25.4 / 23.2 | 66.7 / 65.3 |
| Grouped binomial | 10 | 31 | 35.16 / 1.19 | 96.6% | 167.5 / 149.4 | 119.4 / 106.7 | 65.3 / 65.0 |
| Schools | 29 | 31 | 88.59 / 2.17 | 97.5% | 528.9 / 478.1 | 348.0 / 343.9 | 71.1 / 69.0 |
| Normal means | 32 | 31 | 74.20 / 2.14 | 97.1% | 140.1 / 85.0 | 106.2 / 41.4 | 67.2 / 65.2 |
| Normal means | 128 | 31 | 338.48 / 6.77 | 98.0% | 416.8 / 341.5 | 291.2 / 190.9 | 75.4 / 72.4 |
| Normal means | 256 | 31 | 684.22 / 13.04 | 98.1% | 755.1 / 547.7 | 421.8 / 330.6 | 83.4 / 87.5 |
| Normal means | 512 | 31 | 1394.86 / 25.66 | 98.2% | 1779.9 / 1126.6 | 1107.2 / 847.7 | 108.3 / 110.0 |
| Normal means | 1,024 | 21 | 549.52 / 13.44 | 97.6% | 761.0 / 536.3 | 656.4 / 591.7 | 82.7 / 81.6 |
| Normal means | 2,048 | 10 | 1169.67 / 201.04 | 82.8% | 1629.0 / 1262.2 | 1360.3 / 1019.3 | 97.5 / 99.1 |
| Normal means | 4,096 | 5 | 2488.75 / 1457.12 | 41.5% | 3303.3 / 3029.7 | 3589.1 / 3136.0 | 124.9 / 127.4 |
| Normal means | 8,192 | 2 | 1059.57 / 849.67 | 19.8% | 1436.9 / 1371.2 | 902.7 / 1082.1 | 119.2 / 116.6 |
| Normal means | 21,846 | 0 | 2900.45 / 2847.35 | 1.8% | 3733.8 / 3614.7 | 2630.7 / 2730.5 | 196.7 / 203.8 |

At 2,048 coordinates only ten states fit. Allocation savings fell from 83% there to 42% at 4,096 and 20% at 8,192.
At 21,846 coordinates one state needs 1,048,608 bytes, 32 bytes over the limit. The small remaining saving includes
the separate momentum array that the sampler no longer creates on every transition.

The bounded sampler used less CPU time in 27 of 28 matched pairs and finished sooner in 19. The host was under
heavy load. At 512 coordinates CPU time fell by 40% and 33% on the two seeds. Elapsed time rose by 16% on the
first and fell by 40% on the second. At 21,846 coordinates both elapsed times rose. With two seeds and a shared
machine, small time differences are inconclusive.

## Numerical checks

For all 28 pairs the checksums matched for the last timed fit. They cover every retained coordinate, transition
diagnostic, warm-up summary, final step size and diagonal inverse mass. No retained transition diverged or hit the
depth limit.

At the default budget the largest rank-normalized split R-hat was 1.0088. The smallest bulk and tail effective
sample sizes were 885 and 526. The short runs at 1,024 coordinates and above test the implementation only. At
21,846 coordinates R-hat reached 2.87, which indicates substantial disagreement between chains. Matching draws
on such a run establishes reproducibility and gives no assurance that the chains have converged.

## How the limit works

The [patch](bounded.patch) gives each chain a workspace during warm-up and another during sampling. It allocates
a state on the first request for a slot. A new mass matrix starts a new workspace because each state belongs to one
integrator. The workspace stores no references to other chains or fits.

A state has a current buffer and a trial buffer. Each contains the position, momentum and gradient, so a state
takes **48 bytes per coordinate** in numeric arrays. The workspace keeps at most the smaller of these two counts.

- The number of complete states whose numeric buffers fit in 1,048,576 bytes.
- Three states per level of the tree plus one leaf. A pending branch needs only its two ends and its selected point.
  The default maximum depth of 10 therefore needs at most 31 slots.

For example, a state at 4,096 coordinates needs 192 KiB, so five fit. The sampler can allocate and recycle additional
states during a transition. It clears the stack of spare states on every exit, including cancellation and failure.
The limit excludes object headers, references, the active chain state, the model, retained draws and diagnostics.
It limits the buffers held for reuse between transitions. The process can use considerably more memory.

The patched trajectory writes new momentum into the trial buffer of the first slot. This also works when the
previous transition selected that same slot. The old position and gradient stay intact until the integrator commits
the new state. Each chain copies its draw before it reuses the workspace. Public calls to `Transition` and `Build`
still return independent states.

## Method

[Compare.cs](Compare.cs) compares the library at `6774d256` with the bounded implementation. Both use .NET SDK
11.0.101, runtime 11.0.1 and Release JIT defaults on a shared Apple M3 Max with 48 GiB of memory. Each fit uses
four chains, four workers, target acceptance 0.9, diagonal mass adaptation and maximum depth 10. Both builds use
the same data and starting streams. Seed 1 runs the baseline first. Seed 2 reverses that order.

[Trial.cs](Trial.cs) fits independent standard normal means with one zero observation and unit observation noise
per mean. Varying the number of means changes the state size without introducing correlations. The other cases
are a logistic curve with two coefficients, the ten-coordinate QuickStart model and a 29-coordinate model with
correlated school effects. Timing covers initialization, warm-up and retained sampling. The driver projects and
checks the draws after timing.

| Coordinates | Warm-up per chain | Draws per chain | Purpose |
| ---: | ---: | ---: | --- |
| 1 to 512 | 500 | 1,000 | Default sampling budget |
| 1,024 to 4,096 | 128 | 128 | Partial reuse on larger states |
| 8,192 and 21,846 | 32 | 32 | Two slots and no slots respectively |

The shorter runs limit the cost of exercising large buffers. Compare builds within each row. Costs across budget
changes do not estimate how a full fit scales. Each child process first runs at least 1.2 seconds of calibration,
with a minimum of three fits below 1,024 coordinates and one otherwise. It then times three fits. See the
[measurement definitions](README.md#how-to-repeat-the-comparison) and [raw data](sizes.csv).

## Reproduce

Run these commands from the repository root in a POSIX shell. Both builds use the same revision and driver.

```sh
study=notes/performance/nuts-memory
tmp=$(mktemp -d)
for variant in baseline bounded; do
    mkdir -p "$tmp/$variant/$study"
    git archive 6774d256 | tar -xf - -C "$tmp/$variant"
    git archive ad934b54 "$study" | tar -xf - -C "$tmp/$variant"
done
(cd "$tmp/bounded" && git apply -) < "$study/bounded.patch"
dotnet run --file "$tmp/baseline/$study/Compare.cs" -c Release -- path
baseline=$(dotnet run --no-build --file "$tmp/baseline/$study/Compare.cs" -c Release -- path)
dotnet run --file "$tmp/bounded/$study/Compare.cs" -c Release -- sizes "$baseline" "$tmp/sizes.csv"
```

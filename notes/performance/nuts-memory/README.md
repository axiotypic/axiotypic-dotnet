# Speed and memory in four-chain NUTS fits

**Outcome.** The sampler keeps up to 16 states within 16 MiB per chain and reuses them across transitions. The
experiment below led to that change. Its tables compare revision `6774d256`, which they label "current", with a
prototype. That revision is not the sampler in the repository today.

The [16-state comparison](Allowance.md) measures the implementation against a 1 MiB limit per chain before and
after the [integrator ownership fix](Allowance.md#integrator-ownership). Earlier experiments
[varied the limit](Limits.md) and [compared 1 MiB with the original sampler](Bounded.md).

To [repeat the comparison on a second machine](Allowance.md#replicate-on-another-machine), use
[`Replicate.cs`](Replicate.cs). It builds the four variants, runs the trials and compares them with the original data.

**Run independent chains in parallel if cores are available.** For a large prediction grid, decide which results you
need before sampling. Computing one mean curve directly from two coefficients per draw avoided 125 MiB of stored
probabilities. Saving them could pay off if later questions each require another pass over the predictions.

We tested the No-U-Turn Sampler (NUTS), the Markov chain Monte Carlo method in Axiotypic. All configurations used
four chains with 1,000 retained draws each. A separate prototype reused temporary buffers across transitions. It
reduced the number of bytes allocated by 70% to 86%. Peak memory changed by only a few MiB.

## Sampling results

The current sampler finished sooner with four workers than with one in all 12 matched comparisons. The median
speedup was 2.78× for grouped binomial, 2.74× for normal means and 3.17× for the logistic curve. Total CPU time
rose by 15%, 37% and 43% respectively. One worker can make sense if several fits compete for the same cores.

Each pair below gives **current / reuse**. Elapsed time measures how long the caller waited. CPU time adds up time
on all threads. Allocated bytes count each new object over a fit, even when the garbage collector reclaims its space.
The sampled peak measures how much physical memory the whole process occupied at once. One MiB is 1,048,576 bytes.

| Model | Workers | Elapsed ms | CPU ms | Allocated MiB | Sampled peak MiB |
| --- | ---: | ---: | ---: | ---: | ---: |
| Grouped binomial | 1 | 554 / 627 | 150 / 146 | 35.0 / 5.2 | 64.8 / 62.6 |
| Grouped binomial | 4 | 200 / 201 | 173 / 159 | 35.0 / 5.2 | 65.5 / 62.9 |
| Independent normal means | 1 | 2,644 / 2,255 | 602 / 566 | 682.4 / 95.6 | 82.4 / 84.1 |
| Independent normal means | 4 | 1,033 / 812 | 831 / 600 | 683.4 / 95.7 | 85.6 / 86.0 |
| Logistic curve | 1 | 127 / 102 | 29 / 29 | 7.3 / 2.2 | 62.0 / 62.3 |
| Logistic curve | 4 | 34 / 64 | 38 / 41 | 7.3 / 2.2 | 62.6 / 62.5 |

Each cell is the median over four seeds. We first took the median elapsed time of three fits per seed. Speedups and
percentage changes are medians of within-seed comparisons, so they can differ from ratios of table entries.

The strongest case for buffer reuse was the 256-coordinate fit with four workers. It used 22% to 29% less CPU time
on every seed. It finished sooner on three seeds and 2% later on the fourth. For the small logistic fit with four
workers, reuse took longer on three of four seeds.

The machine was under heavy load. Elapsed times include waits for a core. On [repeating seed 1](repeat.csv), the
four-worker logistic fit took 30 ms with the current sampler and 15 ms with reuse. The [first run](fits.csv) took
20 ms and 42 ms respectively on that seed. The order reversed. We would repeat the timing on a quiet machine before
changing the sampler.

## Checks on the draws

The [diagnostics](../../../bayesian/Convergence.md) help separate faster computation from a loss of precision. R-hat
compares variation within and between chains. Effective sample size (ESS) estimates how many independent draws would
give similar precision near the center (bulk) or the ends (tails) of the distribution. For the 256-coordinate model, the
current sampler delivered a median of 2,443 effective samples per second with one worker and 6,396 with four. These
rates use the smallest bulk ESS over all coordinates divided by the median fit time for that seed, including warm-up.

For each model and seed, all four configurations gave identical checksums for the draws, tuning and diagnostics.
Across the 12 distinct fits, the largest rank-normalized split R-hat was 1.0088, the lowest bulk ESS was 866 and
the lowest tail ESS was 911. The energy diagnostic (E-BFMI) was at least 0.608. No retained transition hit the
depth limit. The grouped fit with seed 3 had one retained divergence in all configurations. We included it in the
cost comparison. An identical numerical failure still warrants investigation before using that fit for inference.

## What takes memory

The [sampler](../../../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/NutsSampler.cs) discards warm-up draws. For each
retained draw it stores one double per unconstrained coordinate and one diagnostic record. On this runtime the record
takes 48 bytes. With C chains, D draws per chain and P coordinates, these two arrays hold **C × D × (8P + 48) bytes**.
This excludes array headers, final tuning, model data and temporary storage. A worker limit of one still leaves all
four chains in the result.

| Model | Coordinates | Raw positions and diagnostics | Additional allocation for named draws |
| --- | ---: | ---: | ---: |
| Grouped binomial | 10 | 0.49 MiB | 0.58 MiB |
| Independent normal means | 256 | 8.00 MiB | 7.81 MiB |
| Logistic curve | 2 | 0.24 MiB | 125.19 MiB |

[Projection](../../../bayesian/src/Axiotypic.Statistics.Bayesian/Posterior.cs) copies parameters to their declared scales,
evaluates named outputs and shares the diagnostics. Some transforms also keep the original coordinates. The raw
sample and named draws coexist during projection. On the logistic model the median resident set was 188.5 MiB after
projection, up from a median sampled peak of 62.4 MiB during sampling.

[`CompiledModel.Sample`](../../../bayesian/src/Axiotypic.Statistics.Bayesian/CompiledModel.cs) projects every named output.
Calling `Keep` afterward can release unwanted arrays once the original posterior is unreachable. It cannot avoid
allocating them. If you only need the raw coordinates, use `NutsSampler.Sample` and defer `ToPosterior()`.

## When to save predictions

For the logistic curve, 4,000 draws × 4,096 points × 8 bytes gives exactly 125 MiB of probabilities. In a separate
[experiment](Grid.cs) we calculated the mean probability at each point two ways. One path projected the raw draws
with `ToPosterior()` and read each row of probabilities. The other used the intercept and slope from
`NutsChain.Positions` to compute one row at a time and add it to a running sum. The largest absolute difference
between the 4,096 means was below 2 × 10⁻¹⁶.

| Operation after sampling | Median elapsed ms | Median CPU ms | Median allocated |
| --- | ---: | ---: | ---: |
| Project all named draws once | 431.1 | 110.8 | 125.19 MiB |
| Compute the means from stored probabilities | 3.8 | 4.4 | 32 KiB |
| Recompute each row and accumulate the means | 132.4 | 36.5 | 64 KiB |

For one mean curve, computing the rows on demand saved both time and memory. Keep the means if those are all you
need. For several new questions that each need a full pass, storing the probabilities can save time. Using the
median CPU times, the cost of projection pays for itself after about 110.8 / (36.5 − 4.4) = 3.5 passes. This is
an estimate for work like summing a row. If the questions are known in advance, several sums can share one pass.
The means alone cannot answer later questions about intervals or joint probabilities. Keeping the coefficients
lets us regenerate those probabilities without running the sampler again.

[The eight rounds](grid.csv) use the same raw draws from seed 1 and alternate which method goes first after two
practice rounds. The input grid already exists. The last column of the table measures new allocations. It excludes
the input and any objects kept by the other method. The calculation uses the two identity-scale coefficients of
this model. It does not implement arbitrary parameter transforms or named outputs.

## What the prototype changes

A [leapfrog state](../../../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/LeapfrogState.cs) holds the current and
trial position, momentum and gradient. The two buffers together hold six doubles per coordinate, or 48P bytes per state.
The sampler at `6774d256` recycled states inside a transition as it joined branches of the trajectory. It started a new
stack on the next transition.

The [experimental patch](reuse.patch) keeps those spare states for one chain. It copies the last selected position and
gradient into a fresh state with new momentum before it reuses any buffers. Each change of mass matrix starts a new
pool, as does the end of warm-up. Direct callers of `NutsTrajectory.Transition` still get independent states.

This keeps enough buffers for the largest tree seen so far in a given window, even if the next few trees are small.
It also takes work to refill the stack. At 256 coordinates each extra state holds 12 KiB of doubles. The cap of 16
states and 16 MiB per chain limits that cost.

## How to repeat the comparison

The run used the Bayesian sources at `6774d256`, .NET SDK 11.0.101, runtime 11.0.1, Release JIT with default runtime
settings, macOS Arm64 and an Apple M3 Max with 48 GiB of memory. Run these commands from the repository root. They apply
the patch to a separate copy. The files of the study come from `ad934b54`, because later revisions have other names for
the libraries. The commands use a POSIX shell and leave the copy and results in a new temporary directory.

```sh
study=notes/performance/nuts-memory
tmp=$(mktemp -d)
for variant in baseline prototype; do
    mkdir -p "$tmp/$variant/$study"
    git archive 6774d256 | tar -xf - -C "$tmp/$variant"
    git archive ad934b54 "$study" | tar -xf - -C "$tmp/$variant"
done
(cd "$tmp/prototype" && git apply -) < "$study/reuse.patch"
dotnet run --file "$tmp/prototype/$study/Compare.cs" -c Release -- path
alternate=$(dotnet run --no-build --file "$tmp/prototype/$study/Compare.cs" -c Release -- path)
dotnet run --file "$tmp/baseline/$study/Compare.cs" -c Release -- run "$alternate" "$tmp/fits.csv"
dotnet run --file "$tmp/baseline/$study/Compare.cs" -c Release -- grid "$tmp/grid.csv"
```

Use `smoke` in place of `run` for one seed. [Comparison.cs](Comparison.cs) rotates the four configurations through
each position over seeds 1 to 4. It starts a separate process per model, seed, build and worker limit. Only one child
runs at a time. [Trial.cs](Trial.cs) uses the [QuickStart model](../nuts-target-acceptance/Models.cs), 256 independent
standard normal priors each with a zero observation and unit noise, and a logistic fit to five binomial counts. The
last model also declares probabilities at 4,096 evenly spaced points from −2 to 2.

Each process reuses the compiled model. It runs at least three fits and at least 1.2 seconds of work before timing
three more fits. Each fit starts four chains from scratch, with 500 warm-up transitions and 1,000 retained draws per
chain, target acceptance 0.9 and depth limit 10. The timed operation is `NutsSampler.Sample`. It excludes startup,
model compilation, projection and analysis.

[The measurements](fits.csv) include the following fields.

- `ms1` through `ms3` are elapsed milliseconds. `cpuMs` and `allocatedBytes` are process CPU milliseconds and managed
  bytes allocated per fit, averaged over three fits. The `gen` columns count collections over all three fits.
- `peakBytes` is the largest process resident set the parent observed during sampling. It polls every 5 ms when
  scheduled. It can miss short peaks. This includes the runtime and memory the process kept after calibration.
  `projectedRss` is one reading after projecting the last fit. `projectionBytes` measures allocations in that call.
- The remaining checks describe the last fit. `steps` counts retained leapfrog steps. `warmDiv` counts warm-up
  divergences. `div` and `depth` count retained divergences and depth limits. `minBfmi` is the lowest energy diagnostic
  over chains. Rank diagnostics use every unconstrained coordinate. `digest` covers the binary values of the positions,
  retained diagnostics, warm-up summaries, final step sizes and inverse masses. The driver stops on a mismatch.

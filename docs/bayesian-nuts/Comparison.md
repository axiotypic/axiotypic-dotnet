# Compare NUTS accuracy and cost

Run the [comparison](../../bayesian/benchmarks/NutsComparison/Run.cs) from the repository root. It writes one JSON
object per fit, including failures. Keep the default settings for tiered compilation, dynamic PGO and ReadyToRun.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Run.cs -c Release --
```

## Fixed comparison

Use four chains, one worker, 500 warm-up transitions and 1,000 retained draws per chain. Keep diagonal mass adaptation,
an initial step search, target acceptance 0.8, depth 10 and energy increase limit 1,000. Each chain starts with the
driver's independent uniform draws between −2 and 2 on the unconstrained scale. Record all attempts, including rejected
starts. For each model discard a whole fit with seed 24000 to warm the process, then use seeds 24001, 24002 and 24003.
Use fresh seeds for a new decision after tuning on these results.

| Model | Quantities and independent references |
| --- | --- |
| Centered and noncentered funnels | In [Neal’s funnel, equation 29](https://www.jmlr.org/papers/volume27/25-1452/25-1452.pdf), ω is normal with mean 0 and variance 9. The nine conditionally independent coordinates have mean zero and variance exp(ω). The noncentered model samples independent standard normals in their place. Check ω in both. |
| Independent normals | Check both zero means and variances 1/16 and 16. |
| Rotated normal | Rotate the same two axes by 45 degrees. Each original coordinate has variance (16 + 1/16) / 2. Check both coordinates and both principal axes, including the narrow direction. |
| Pooled radon regression | Check the intercept, floor coefficient and residual standard deviation against the [published posterior](../../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#published-posteriors) for `radon_mn-radon_pooled`. Use its means, mean squares and Monte Carlo standard errors on the declared scales. |

## Acceptance rule

Fix these checks before comparing fits. For each quantity and its square, require the mean to lie within five combined
Monte Carlo standard errors of its reference. Use the sample standard deviation divided by the square root of the
original-scale effective sample size (ESS) for that statistic. Combine the two errors in quadrature, with zero reference
error for analytic values. This is a screening rule. A poorly mixed chain can inflate its error estimate.

Also require the fractions of draws below −3 and −6 for ω to be within 0.04 and 0.015 of 0.158655253931457 and
0.022750131948179, respectively. These are standard normal probabilities below −1 and −2. The fixed absolute limits
detect a missing tail even if the chains agree on the mean.

For each quantity require rank-normalized split R-hat (including folding) at most 1.01 and bulk and tail ESS each at
least 400. Require energy-based fraction of missing information (E-BFMI) at least 0.3 in every chain. A retained
divergence, depth limit hit, undefined statistic, failed fit or failed check rules out an efficiency claim for that fit.
Report warm-up warnings separately. Keep every seed in the comparison. No test depends on elapsed time.

## Read a result

Start with `Fit.Passed` and `Failures`. A failed accuracy check keeps its measurements. If sampling or verification
fails, `Results` is null and the process exits with a nonzero status after the remaining fits. The exit code alone
cannot tell you whether the sampler met the accuracy criteria.

For each fit the [driver](../../bayesian/benchmarks/NutsComparison/Comparison.cs) counts calls in a separate run,
then times three complete calls to `NutsSampler.SampleRecorded` on the compiled model in the same Release JIT process.
Each timed run must reproduce the counted positions, tuning and diagnostics. The timings include initialization,
warm-up and sampling. They exclude compilation of the model, counting, replay, scoring and output. For bulk and tail
separately, divide the smallest ESS across the named quantities by the median elapsed seconds and by `CountedCalls`.
One call evaluates the log density and gradient together. Nonfinite returns count toward cost.

The [work breakdown](../../bayesian/benchmarks/NutsComparison/Work.cs) uses the following accounting.

- `CountedCalls = StartAttempts + WarmupCalls + SamplingCalls`. Count every rejected start. Replay warm-up from the
  recorded starts and the same random streams. Check the tuning, mass updates, step counts and diagnostics before using
  the replay to separate the two phases. `WarmupReplayMs` times the counted replay alone. It is outside the timed fits.
- `WarmupSteps` and `SamplingSteps` count attempted trajectory steps, including discarded subtrees and failures.
  Warm-up also pays for one evaluation at each metric refresh and for the initial and subsequent step-size searches.
- `Searches` counts searches. To bound their evaluation cost, subtract metric refreshes and attempted warm-up steps
  from warm-up calls. This gives a lower bound because a step can overflow before evaluation. That ends the trajectory,
  so at most one call per warm-up divergence can be missing. Add this allowance for the upper bound. Both bounds are
  zero when search is disabled and there are no metric updates.

The [short tests](../../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/Sampling/NutsComparisonTests.cs) include a rejected
search trial, an overflow before evaluation and a comparison of one and four workers on the same runtime and machine.
They also check four shuffled chains with one sixth of their values at each of ±√27 and the rest at zero. Each chain
has the right first two moments for ω. The check below −6 alone rejects this sample.

## Recorded baseline

The centered funnel missed ω < −6 in all 12,000 retained draws. Just 700 (5.83%) fell below −3. With seed 24002 there
were no retained divergences or depth hits, yet R-hat was 1.115 and all chains had low E-BFMI. The noncentered fits
passed all checks, with 1,778 draws (14.82%) below −3 and 262 (2.18%) below −6.

The rotated normal also failed for seed 24002. The narrow axis passed. Both original coordinates and the wide axis
had R-hat above 1.01. The bulk ESS for x was 399.53 and its tail ESS was 385.23. Apply thresholds before rounding.

The [per-fit output](baseline.jsonl) records all measurements for the sampler at
[`afa2d33b`](https://github.com/axiotypic/axiotypic-dotnet/commit/afa2d33b8ce64f6321a16972ae8cb900de0020b9c1a0f53cf47a9e4e0ed4a977)
on Windows x64 with 16 logical processors, SDK 11.0.101 and .NET 11.0.1. A second process reproduced every result
apart from times and rates per second. Use these times only as an example on this machine.

The two call columns count gradients. The last two columns give bulk / tail ESS rates. Each row is one fit.
Rates for failed fits show the cost of the attempt and do not establish efficiency.

| Model | Seed | Checks | Warm-up calls | Total calls | Median ms | ESS/s | ESS/1,000 calls |
| --- | ---: | --- | ---: | ---: | ---: | ---: | ---: |
| centered | 24001 | Fail | 45801 | 188805 | 176.0 | 373 / 367 | 0.35 / 0.34 |
| centered | 24002 | Fail | 56558 | 285792 | 267.9 | 92 / 68 | 0.09 / 0.06 |
| centered | 24003 | Fail | 63093 | 211876 | 220.8 | 93 / 246 | 0.10 / 0.26 |
| noncentered | 24001 | Pass | 13314 | 39286 | 41.5 | 166544 / 67399 | 176.12 / 71.27 |
| noncentered | 24002 | Pass | 13276 | 39412 | 39.4 | 210553 / 76363 | 210.48 / 76.34 |
| noncentered | 24003 | Pass | 13003 | 39279 | 39.2 | 189289 / 71574 | 188.82 / 71.40 |
| independent | 24001 | Pass | 13456 | 28226 | 21.9 | 140848 / 107260 | 109.49 / 83.38 |
| independent | 24002 | Pass | 13591 | 25855 | 21.4 | 167897 / 128831 | 139.01 / 106.67 |
| independent | 24003 | Pass | 12200 | 29362 | 24.9 | 119991 / 99665 | 101.93 / 84.67 |
| rotated | 24001 | Pass | 31355 | 89455 | 56.1 | 8881 / 8383 | 5.57 / 5.25 |
| rotated | 24002 | Fail | 32775 | 91899 | 54.5 | 7332 / 7070 | 4.35 / 4.19 |
| rotated | 24003 | Pass | 31318 | 90136 | 52.1 | 11423 / 12750 | 6.60 / 7.37 |
| radon | 24001 | Pass | 10719 | 30401 | 308.6 | 8209 / 8912 | 83.32 / 90.46 |
| radon | 24002 | Pass | 10388 | 29632 | 311.7 | 8175 / 8870 | 85.99 / 93.31 |
| radon | 24003 | Pass | 10679 | 30769 | 254.3 | 10040 / 10969 | 82.98 / 90.65 |

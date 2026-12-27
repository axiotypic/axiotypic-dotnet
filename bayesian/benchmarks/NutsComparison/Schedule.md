# Fisher mass schedules during NUTS warm-up

Neither discounting the observations nor updating the metric more often preserved every passing windowed fit.
The [results](#results) show where the schedules diverged.

Run the comparison from the repository root in one Release JIT process with the default runtime settings.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Run.cs -c Release -- --schedule
```

## What changes

All three schedules use the [diagonal Fisher estimate](Fisher.md) with cached gradients at selected positions.
They use the same mass adaptation interval, initial step search and dual averaging. The experiment separates the
weights on the observations from the frequency of changing the metric.

| Schedule | Observations | When the metric changes |
| --- | --- | --- |
| Windowed | Equal weights, reset at each boundary | Original expanding window boundaries |
| Discounted | Gradually discount the entire history within the adaptation interval | Same boundaries |
| Smooth | Same discount as above | Every transition from the first boundary through the last |

After 75 initial step-only transitions the windows end at 100 and 150 for 200 warm-up transitions. At 500 they also
end at 250 and 450. After each boundary, refresh the state, search for a step and restart dual averaging exactly once.
Each extra smooth update also refreshes the state, including one target evaluation. It keeps dual averaging running
with the acceptance from the completed trajectory. Only the step changes in the final 50 transitions. Sampling
freezes both settings. Shorter runs keep the [existing buffer rules](../../src/Axiotypic.Bayesian/Sampling/MassAdaptation.cs).

## Weights and variance

Number observations from t = 1 after the initial buffer. Multiply previous weights by `d = exp(−2/t)` and give
the new observation weight one. The multiplier tends to one. Keep the moments and clock across boundaries.

The coefficient 2 gives effective counts of 14.45, 42.23, 97.78 and 208.89 at the four boundaries. The last value
after 375 observations approximates the 200 observations in the final control window.

Start both weight sums, the mean and the centered sum of squares at zero. For each position and score, subtract
its first observation to preserve small differences at large offsets. For each resulting x, use this weighted
version of Welford’s update.

```text
W = d W + 1
Q = d² Q + 1
delta = x − mean
mean = mean + delta / W
S = d S + delta × (x − mean)
```

Here Q sums squared weights. The variance is `S / (W − Q/W)` after at least two observations. Its common divisor
cancels in the Fisher ratio. Use the position variance if either spread vanishes. With effective count
`n = W²/Q`, shrink each estimate to `(n × estimate + 0.005) / (n + 5)`. Invalid moments or a nonpositive or
nonfinite result fail the fit. Storage is linear in the dimension and independent of warm-up length.

## Fixed comparison

Keep the [reference values, accuracy thresholds, failure rules and timing protocol](../../../docs/bayesian-nuts/Comparison.md).
Use the five targets, four chains, one worker, target acceptance 0.8 and 1,000 retained draws per chain. Use both
200 and 500 warm-up transitions. Warm each arm with seed 27000. Rotate the order of the arms over seeds 27001
through 27003 with the same starts and streams for each schedule. Keep every fit, including failures.

For each coordinate, compute the sample variance of log inverse mass across chains. Use the square root of the
average variance across coordinates to measure final metric variability. Report each fit and the median over
seeds. Compare the minimum bulk and tail effective sample size (ESS) per gradient and second
only for pairs passing the original checks. Count every metric refresh, search and restart. Report warm-up and
retained warnings separately. Recommend a schedule for further study only if it preserves every passing control
and improves both ESS rates per gradient and per second at both budgets on at least two targets, using median
paired ratios across three passing seeds. Check funnel tail coverage independently.

## Results

**Keep expanding windows as the experimental control.** The windowed schedule passed 23 of 30 fits. Discounted
and smooth each passed 22. Both lost a passing rotated normal fit. Neither improved all four efficiency rates
at both budgets on even one target. These results leave the public position estimator and defaults unchanged.

The [90 measurements](schedule.jsonl) include every fit on Windows x64 with 32 logical processors, SDK 11.0.101
and .NET 11.0.1. All fits completed, each with four successful first starts. Counted and timed runs agreed.
Every final inverse mass was positive and finite.

### Accuracy and metric variability

Read triples as **windowed / discounted / smooth**. Pass counts are out of three seeds. The other columns give
medians over all three seeds, including failures. Spread is on the log scale. The last column measures complete
fits including initialization, warm-up and sampling.

| Target | Warm-up | Passes | Spread | Warm-up calls | Fit time (ms) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Centered | 200 | 0 / 0 / 0 | 2.2472 / 1.6077 / 1.3833 | 25120 / 21000 / 16749 | 182.7 / 368.5 / 293.0 |
| Centered | 500 | 0 / 0 / 0 | 1.0557 / 1.1196 / 0.5852 | 42760 / 45731 / 42843 | 191.4 / 247.2 / 265.8 |
| Noncentered | 200 | 3 / 3 / 3 | 0.0000 / 0.0000 / 0.0000 | 5472 / 5446 / 5707 | 41.0 / 37.2 / 38.8 |
| Noncentered | 500 | 3 / 3 / 3 | 0.0000 / 0.0000 / 0.0000 | 12440 / 12512 / 13979 | 87.3 / 43.7 / 46.7 |
| Independent | 200 | 3 / 3 / 3 | 0.0000 / 0.0000 / 0.0000 | 8389 / 8431 / 8598 | 24.3 / 23.6 / 18.9 |
| Independent | 500 | 3 / 3 / 3 | 0.0000 / 0.0000 / 0.0000 | 12704 / 12827 / 14265 | 41.1 / 49.5 / 61.8 |
| Rotated | 200 | 3 / 2 / 3 | 0.3547 / 0.2672 / 0.3461 | 13589 / 13697 / 13496 | 118.3 / 66.2 / 119.4 |
| Rotated | 500 | 2 / 2 / 1 | 0.2516 / 0.1998 / 0.1386 | 32303 / 31158 / 32069 | 162.1 / 173.5 / 134.4 |
| Radon | 200 | 3 / 3 / 3 | 0.0983 / 0.0483 / 0.0726 | 4881 / 4884 / 5125 | 322.3 / 334.8 / 333.1 |
| Radon | 500 | 3 / 3 / 3 | 0.0259 / 0.0395 / 0.0318 | 10462 / 10581 / 11973 | 431.8 / 429.6 / 647.9 |

For independent normals and the noncentered funnel, each score is proportional to its coordinate, so the Fisher
ratio cancels the sample spread. For the rotated normal at 500 transitions, smooth updates nearly halved median
spread, yet only one fit passed. Both alternatives failed R-hat on seed 27003 there. Discounting also lost seed
27002 at 200 transitions and gained it at 500. Tail ESS ruled out that last windowed fit.

### Adaptation cost and warnings

Each schedule used 12 searches per fit at 200 transitions and 20 at 500, including four initial searches and
eight or sixteen restarts. Smooth updates cost 196 and 1,388 extra evaluations per fit respectively. Shorter
trajectories offset that cost against the windowed control at 200 transitions, but only partly at 500.
Changing the weights alone changed the trajectories too.

Each row totals 15 fits. Steps count attempted warm-up leapfrog steps. Each refresh costs one call. A divergent
trajectory can stop before the last evaluation, so subtracting steps and refreshes from warm-up calls gives a
lower bound on search calls. Adding warm-up divergences gives the upper bound. Warm-up calls already include
searches and refreshes. Hits count trajectories at the depth limit.

| Warm-up | Schedule | Steps | Refreshes | Search calls | Warm-up calls | Warm-up divergences | Warm-up hits | Retained divergences | Retained hits |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 200 | Windowed | 168461 | 120 | 466–708 | 169047 | 242 | 0 | 16 | 0 |
| 200 | Discounted | 168426 | 120 | 464–701 | 169010 | 237 | 0 | 4 | 6 |
| 200 | Smooth | 156093 | 3060 | 464–697 | 159617 | 233 | 0 | 6 | 0 |
| 500 | Windowed | 329296 | 240 | 740–1118 | 330276 | 378 | 0 | 23 | 1 |
| 500 | Discounted | 339604 | 240 | 728–1119 | 340572 | 391 | 1 | 5 | 0 |
| 500 | Smooth | 316170 | 21060 | 737–1112 | 337967 | 375 | 0 | 9 | 1 |

### Funnel tails

All retained divergences and depth hits came from the centered funnel. Reducing divergences from 39 to 9 or 15
still left every centered fit short of the expected 15.87% below −3 and 2.28% below −6. Each row pools 24,000
retained draws over both budgets. The last column counts fits with no draws below −6, out of six.

| Funnel | Schedule | ω below −3 | ω below −6 | Missed −6 |
| --- | --- | ---: | ---: | ---: |
| Centered | Windowed | 971 (4.05%) | 0 (0.00%) | 6 |
| Centered | Discounted | 929 (3.87%) | 0 (0.00%) | 6 |
| Centered | Smooth | 952 (3.97%) | 0 (0.00%) | 6 |
| Noncentered | Windowed | 3775 (15.73%) | 558 (2.33%) | 0 |
| Noncentered | Discounted | 3860 (16.08%) | 511 (2.13%) | 0 |
| Noncentered | Smooth | 3814 (15.89%) | 555 (2.31%) | 0 |

### Efficiency of passing pairs

Read **bulk / tail** ESS rates as median ratios over passing pairs. Divide by the windowed rate within each
seed before taking the median. Values above one favor the candidate. Gradient counts include starts, warm-up
and sampling. No centered funnel pair qualified.

| Target | Warm-up | Pairs | Discounted per gradient | Discounted per second | Pairs | Smooth per gradient | Smooth per second |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Noncentered | 200 | 3 | 0.948 / 1.050 | 1.018 / 1.130 | 3 | 0.920 / 0.995 | 0.931 / 1.007 |
| Noncentered | 500 | 3 | 1.161 / 0.991 | 1.682 / 1.306 | 3 | 1.060 / 1.007 | 1.070 / 1.151 |
| Independent | 200 | 3 | 1.110 / 1.136 | 1.169 / 1.371 | 3 | 1.011 / 1.078 | 1.280 / 1.364 |
| Independent | 500 | 3 | 0.853 / 0.927 | 0.864 / 0.944 | 3 | 0.973 / 0.878 | 0.710 / 0.636 |
| Rotated | 200 | 2 | 0.981 / 0.966 | 1.067 / 1.061 | 3 | 0.924 / 0.895 | 1.027 / 0.905 |
| Rotated | 500 | 1 | 0.877 / 1.024 | 0.879 / 1.026 | 1 | 0.940 / 0.816 | 1.111 / 0.963 |
| Radon | 200 | 3 | 0.903 / 0.986 | 0.885 / 0.971 | 3 | 1.014 / 1.015 | 0.955 / 0.981 |
| Radon | 500 | 3 | 0.975 / 1.018 | 0.967 / 1.009 | 3 | 1.021 / 0.891 | 0.685 / 0.677 |

Both alternatives improved all four median rates on independent normals at 200 transitions and lost on all four
at 500. Across the 21 passing pairs for discounted and 22 for smooth, only three pairs for each improved all four
rates together. Three seeds and variable timings limit how precisely this trial can estimate a speedup.

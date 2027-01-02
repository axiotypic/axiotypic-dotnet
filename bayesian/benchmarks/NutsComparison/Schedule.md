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
Each extra smooth update also refreshes the state. It keeps dual averaging running with the acceptance from the
completed trajectory. Only the step changes in the final 50 transitions. Sampling freezes both settings. Shorter runs
keep the [existing buffer rules](../../src/Axiotypic.Statistics.Bayesian/Sampling/MassAdaptation.cs).

A refresh changes the metric and reuses the cached log density and gradient, so it evaluates nothing. When these
results were recorded, each refresh evaluated the target once. The call counts below are historical and include those
evaluations. To compare a new run with them, subtract one call for each refresh.

## Weights and variance

Number observations from t = 1 after the initial buffer. Multiply previous weights by `d = exp(−2/t)` and give
the new observation weight one. The multiplier tends to one. Keep the moments and clock across boundaries.

The coefficient 2 gives effective counts of 14.45, 42.23, 97.78 and 208.89 at the four boundaries. The last value
after 375 observations approximates the 200 observations in the final control window.

Start both weight sums, the mean and the centered sum of squares at zero. Use the same power-of-two scaling
as the windowed control. For discounted histories subtract the first scaled observation to preserve small
differences at large offsets. For each resulting x, update the moments as follows.

```text
W = d W + 1
Q = d² Q + 1
delta = x − mean
mean = mean + delta / W
S = d S + delta × (delta × ((W − 1) / W))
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

**Keep expanding windows as the experimental control.** The windowed schedule passed 21 of 30 fits. Discounted
and smooth each passed 22. Both lost a passing rotated normal fit. Neither improved all four efficiency rates
at both budgets on even one target. These results leave the public position estimator and defaults unchanged.

The [90 measurements](schedule.jsonl) include every fit on Windows x64 with 32 logical processors, SDK 11.0.101
and .NET 11.0.1. All fits completed, each with four successful first starts. Counted and timed runs agreed.
Every final inverse mass was positive and finite.

Repeating the same seeds with the [scaled Fisher control](Fisher.md) changed some trajectories and pass counts.
The decision rule and recommendation remained the same.

### Accuracy and metric variability

Read triples as **windowed / discounted / smooth**. Pass counts are out of three seeds. The other columns give
medians over all three seeds, including failures. Spread is on the log scale. The last column measures complete
fits including initialization, warm-up and sampling.

| Target | Warm-up | Passes | Spread | Warm-up calls | Fit time (ms) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Centered | 200 | 0 / 0 / 0 | 2.2472 / 1.6319 / 1.3833 | 24234 / 22094 / 17699 | 150.4 / 219.6 / 163.2 |
| Centered | 500 | 0 / 0 / 0 | 1.2051 / 0.6134 / 1.9422 | 47862 / 48972 / 41463 | 249.5 / 216.8 / 297.1 |
| Noncentered | 200 | 3 / 3 / 3 | 0.0000 / 0.0000 / 0.0000 | 5472 / 5446 / 5707 | 48.7 / 48.4 / 49.4 |
| Noncentered | 500 | 3 / 3 / 3 | 0.0000 / 0.0000 / 0.0000 | 12440 / 12512 / 13954 | 60.4 / 59.6 / 61.8 |
| Independent | 200 | 3 / 3 / 3 | 0.0000 / 0.0000 / 0.0000 | 8389 / 8431 / 8598 | 29.2 / 27.5 / 27.3 |
| Independent | 500 | 3 / 3 / 3 | 0.0000 / 0.0000 / 0.0000 | 12704 / 12827 / 14265 | 32.8 / 35.0 / 36.4 |
| Rotated | 200 | 2 / 2 / 3 | 0.3547 / 0.2672 / 0.3461 | 13602 / 13697 / 13496 | 62.4 / 67.8 / 61.4 |
| Rotated | 500 | 1 / 2 / 1 | 0.1242 / 0.1759 / 0.1707 | 30633 / 32035 / 31763 | 78.6 / 79.3 / 81.7 |
| Radon | 200 | 3 / 3 / 3 | 0.0983 / 0.0483 / 0.0726 | 4881 / 4884 / 5125 | 441.5 / 447.1 / 426.4 |
| Radon | 500 | 3 / 3 / 3 | 0.0253 / 0.0395 / 0.0318 | 10462 / 10581 / 11960 | 573.3 / 551.3 / 592.8 |

For independent normals and the noncentered funnel, each score is proportional to its coordinate, so the Fisher
ratio cancels the sample spread. On the rotated normal, both alternatives gained seed 27001 at both budgets.
Discounting lost seed 27002 at 200 transitions on R-hat and tail ESS. Smooth updates lost seed 27003 at 500 on
R-hat. At that budget the one windowed pass and the one smooth pass came from different seeds.

### Adaptation cost and warnings

Each schedule used 12 searches per fit at 200 transitions and 20 at 500, including four initial searches and
eight or sixteen restarts. Smooth updates then cost 196 and 1,388 extra evaluations per fit respectively. Shorter
trajectories offset that cost against the windowed control at 200 transitions, but only partly at 500.
Changing the weights alone changed the trajectories too.

Each row totals 15 fits. Steps count attempted warm-up leapfrog steps. Each refresh cost one call in these runs. A
divergent trajectory can stop before the last evaluation, so subtracting steps and refreshes from warm-up calls gives a
lower bound on search calls. Adding warm-up divergences gives the upper bound. Warm-up calls already include searches
and refreshes. Hits count trajectories at the depth limit.

| Warm-up | Schedule | Steps | Refreshes | Search calls | Warm-up calls | Warm-up divergences | Warm-up hits | Retained divergences | Retained hits |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 200 | Windowed | 166857 | 120 | 465–709 | 167442 | 244 | 0 | 21 | 47 |
| 200 | Discounted | 169374 | 120 | 463–702 | 169957 | 239 | 0 | 10 | 0 |
| 200 | Smooth | 157611 | 3060 | 462–696 | 161133 | 234 | 0 | 14 | 7 |
| 500 | Windowed | 333465 | 240 | 736–1143 | 334441 | 407 | 0 | 21 | 4 |
| 500 | Discounted | 346826 | 240 | 734–1125 | 347800 | 391 | 0 | 7 | 1 |
| 500 | Smooth | 316310 | 21060 | 726–1103 | 338096 | 377 | 0 | 7 | 26 |

### Funnel tails

All retained divergences and depth hits came from the centered funnel. Reducing divergences from 42 to 17 or 21
still left every centered fit short of the expected 15.87% below −3 and 2.28% below −6. Each row pools 24,000
retained draws over both budgets. The last column counts fits with no draws below −6, out of six.

| Funnel | Schedule | ω below −3 | ω below −6 | Missed −6 |
| --- | --- | ---: | ---: | ---: |
| Centered | Windowed | 919 (3.83%) | 0 (0.00%) | 6 |
| Centered | Discounted | 482 (2.01%) | 0 (0.00%) | 6 |
| Centered | Smooth | 412 (1.72%) | 0 (0.00%) | 6 |
| Noncentered | Windowed | 3775 (15.73%) | 558 (2.33%) | 0 |
| Noncentered | Discounted | 3860 (16.08%) | 511 (2.13%) | 0 |
| Noncentered | Smooth | 3828 (15.95%) | 570 (2.38%) | 0 |

### Efficiency of passing pairs

Read **bulk / tail** ESS rates as median ratios over passing pairs. Divide by the windowed rate within each
seed before taking the median. Values above one favor the candidate. Gradient counts include starts, warm-up
and sampling. No centered funnel pair qualified.

| Target | Warm-up | Pairs | Discounted per gradient | Discounted per second | Pairs | Smooth per gradient | Smooth per second |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Noncentered | 200 | 3 | 0.948 / 1.050 | 0.967 / 1.065 | 3 | 0.920 / 0.995 | 0.910 / 0.984 |
| Noncentered | 500 | 3 | 1.161 / 0.991 | 1.181 / 0.992 | 3 | 1.002 / 1.018 | 1.016 / 1.052 |
| Independent | 200 | 3 | 1.110 / 1.136 | 1.150 / 1.141 | 3 | 1.011 / 1.078 | 1.052 / 1.081 |
| Independent | 500 | 3 | 0.853 / 0.927 | 0.878 / 0.894 | 3 | 0.973 / 0.878 | 0.981 / 0.892 |
| Rotated | 200 | 1 | 1.049 / 0.839 | 0.985 / 0.788 | 2 | 0.998 / 0.768 | 1.002 / 0.771 |
| Rotated | 500 | 1 | 0.700 / 1.021 | 0.684 / 0.998 | 0 | – | – |
| Radon | 200 | 3 | 0.903 / 1.031 | 0.919 / 1.031 | 3 | 1.010 / 1.044 | 1.033 / 1.033 |
| Radon | 500 | 3 | 0.990 / 0.993 | 0.966 / 0.979 | 3 | 1.028 / 0.864 | 1.038 / 0.905 |

Both alternatives improved all four median rates on independent normals at 200 transitions and lost on all four
at 500. Each alternative improved all four rates together in five of its 20 passing pairs. Three seeds and
variable timings limit how precisely this trial can estimate a speedup.

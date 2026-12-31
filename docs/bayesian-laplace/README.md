# Laplace and NUTS for logistic regression

Can we change a model and quickly see what happens to its predictions? In the larger of two synthetic regressions,
Laplace gave mean probabilities about 64 times as fast as NUTS. Asking for intervals reduced the advantage to 15 times.
After a later trial, the [recommendation](../bayesian-laplace.md) is to stop. Both examples have a single peak,
independent normal priors and well scaled predictors. The [stress tests](stress.md) vary the event rate, class overlap
and predictor correlation and check predictions for a hierarchical model. A [diagnostic comparison](screen.md) tests
whether a Laplace fit can warn about inaccurate predictions before running NUTS. The [tail checks](tails.md) test
symmetric posteriors and mixtures with several peaks. The [opt-in trial](trial.md) puts both warnings into one method
and tests it with other priors and with predictors beyond the training data. A [later comparison](reweight.md) tests
whether weights repair the draws.

## What counted as useful

The working limits for this comparison were a threefold speedup through mean prediction, a mean absolute probability
gap below 0.2 percentage points and a 95th percentile gap below 1 point for the endpoints of 90% intervals. Compare each
fit with a longer, independent NUTS run. The intervals describe uncertainty about the probability of success at a new
row. A future binary observation can only be zero or one.

- **4,096 training rows, 11 coefficients.** Laplace met all three limits for all eight seeds. The largest mean
  probability gap across seeds was 0.074 points. The largest error for any one row was 0.254 points.
- **512 training rows, 6 coefficients.** Five seeds met all three limits. Three missed the mean probability limit,
  with gaps of 0.202, 0.206 and 0.215 points. All eight passed the interval check.

## Elapsed time

Each fit produced 2,000 coefficient vectors. NUTS ran four parallel chains, each with 500 warmup transitions and
500 retained draws. Laplace fit one Gaussian and drew 2,000 independent vectors on one worker. Both used the same
serial prediction code for the same 512 new rows. Times are cumulative medians in milliseconds in a warmed process.

| Training rows | Through | NUTS | Laplace | Median paired speedup |
| ---: | --- | ---: | ---: | ---: |
| 4,096 | Fit and draws | 906.35 | 5.27 | 171.1× |
| 4,096 | Mean probabilities | 915.91 | 14.13 | 63.6× |
| 4,096 | Means and 90% intervals | 964.58 | 62.20 | 15.2× |
| 512 | Fit and draws | 100.31 | 1.14 | 117.4× |
| 512 | Mean probabilities | 106.87 | 7.67 | 13.2× |
| 512 | Means and 90% intervals | 151.87 | 53.05 | 2.9× |

The [paired times](timings.csv) cover two processes, each testing seeds 3 through 10 in alternating method order.
For each method and configuration, first run fits at seed 2 for at least 1.5 seconds and discard their timings.
Reuse the data and compiled target. Include adaptation for NUTS and optimization, curvature checks and factorization
for Laplace. Stop the second timer after storing and averaging probabilities and the third after sorting each row
and reading its quantiles. Score predictions and compute chain summaries outside these timers.

For each pair divide the NUTS time by the Laplace time, then take the median of the 16 ratios. Individual timings
varied. The middle half of ratios through mean prediction ran from 55.6× to 69.9× on the larger model and 11.3× to
15.7× on the smaller one. These timings compare two specific workloads at equal draw counts. A smaller NUTS budget
can suffice for a particular decision.

**Fresh launches.** For the larger model, six pairs of launches at seed 3 took a median 2,359 ms for NUTS and 502 ms
for Laplace, a median paired speedup of 4.7×. These times span process creation through exit, including data generation,
graph compilation, draws, means and intervals. They exclude the SDK build. The two prediction checksums repeated on
every launch of each method.

## Prediction accuracy

For each test row, average the success probability over the joint draws. The first error column averages absolute
differences from the reference across the 512 rows. The next takes the 95th percentile over the 1,024 absolute
differences in the 5th and 95th percentiles. Both columns use percentage points. The last two columns score the
predicted probabilities against the simulated test outcomes using natural log loss and mean squared error. Lower
scores are better. Each entry for a sampled fit is the median of the [eight seed results](scores.csv). The CSV records
errors on the probability scale, so multiply them by 100 to get percentage points.

| Training rows | Method | Mean gap | Endpoint gap | Log loss | Brier score |
| ---: | --- | ---: | ---: | ---: | ---: |
| 4,096 | NUTS reference | — | — | 0.578492 | 0.197078 |
| 4,096 | NUTS | 0.026 | 0.256 | 0.578484 | 0.197074 |
| 4,096 | Laplace draws | 0.067 | 0.263 | 0.578540 | 0.197101 |
| 4,096 | Integrated Gaussian | 0.042 | 0.109 | 0.578547 | 0.197099 |
| 512 | NUTS reference | — | — | 0.671478 | 0.238834 |
| 512 | NUTS | 0.069 | 0.500 | 0.671490 | 0.238845 |
| 512 | Laplace draws | 0.181 | 0.612 | 0.670676 | 0.238528 |
| 512 | Integrated Gaussian | 0.193 | 0.465 | 0.670644 | 0.238528 |

NUTS tracked the reference means more closely in both cases. The held-out scores favored a different method on each
dataset. Each size has just one training set and one test set. Repeating inference with different seeds does not give
independent evidence about performance on other data.

**How much is draw noise?** With precision `LLᵀ` and mode `m`, the Gaussian log odds at row `x` have mean `xᵀm` and
standard deviation `‖L⁻¹x‖`. Transform the normal quantiles and integrate the inverse logit by Simpson's rule over
ten standard deviations each way with 256 panels. This removes simulation noise from Laplace. The gap of 0.193 points
on the smaller model remains close to the limit even with this calculation. The longer NUTS run also has sampling
error. Splitting its four chains into two pairs gave mean gaps of 0.016 and 0.032 points on the larger and smaller
models respectively.

Fitting and integrating all 512 rows took 4.2 to 5.9 ms for the larger model and 1.6 to 2.4 ms for the smaller one
across the two process medians. This shortcut gives marginal answers only. Keep joint draws for questions involving
several rows together.

## Checks and reproduction

Run from the repository root. Repeat the first command in another process for the second set of timings.

```shell
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release --
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- fresh
```

[Compare.cs](Compare.cs) runs the experiment. [Logistic.cs](Logistic.cs) builds the models, fits and predicts.
The recorded runs used Windows x64, 16 logical processors, .NET SDK 11.0.101 and runtime 11.0.1 with the Release JIT
defaults. The library sources were at `2fbad585`. Timings depend on machine load and the runtime.

- **Data.** Match [the logistic workloads](../../notes/performance/aot-jit-comparison/Workload.cs) with a column of
  ones, standard normal predictors, alternating true coefficients of 0.3 and −0.3 and independent normal priors with
  standard deviation 2. Use Philox seed 3 for training and 20261226 for test data. The original single-chain settings
  reproduced 3,388 retained leapfrog steps at 500 warmup and 500 retained on the larger model and 488 at 100 and 100
  on the smaller one. These runs in the CSV are separate from the four-chain comparison.
- **Laplace.** Minimize the negative compiled log target from zero with L-BFGS and gradient tolerance `1e-6`. The two
  fits needed 11 and 12 evaluations respectively. Central differences of the gradient at step `1e-5` added 22 and 12
  calls. Check symmetry and conditioning and factor the precision by Cholesky. Outside the timer, every entry matched
  `Xᵀ diag(p(1 − p)) X + I/4` within `1.2e-8`. Use the run seed plus 1,000 for the Gaussian draws.
- **NUTS.** Use target acceptance 0.8 for this study. Use seed 20261227 for four reference chains, each with 1,000
  warmup and 8,000 retained draws. Across both references, the largest coefficient rank-normalized R-hat was below
  1.001 and minimum bulk and tail effective sample sizes exceeded 37,800 and 23,200. On the timed four-chain fits,
  the corresponding limits were 1.009, 1,900 and 1,090. Neither the references nor the timed four-chain fits had
  divergences or depth hits after warmup. Adaptation had 26 and 14 divergences in the references and 11 to 24 per
  timed four-chain fit. Independent Gaussian draws have no chain diagnostics.

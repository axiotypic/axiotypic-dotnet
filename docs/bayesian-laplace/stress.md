# Where Laplace predictions diverge from NUTS

Laplace cleared the [speed target](README.md#what-counted-as-useful) in every timed comparison. Its accuracy
depended on the prediction. Strong predictor correlation was manageable when new rows had the same correlation.
Rare events, nearly separated classes and the eight-group hierarchy all produced errors that persisted with more
accurate integration. Every mode search and curvature check succeeded, including on the worst fits. The
[diagnostic comparison](screen.md) tests how often other checks caught those failures without running NUTS.

## Equal draw counts

Each method produced 2,000 joint draws. Compare each fit with a separate 32,000-draw NUTS reference on the same
data. The first number in each gap column is the mean absolute difference in predicted probabilities. The second
is the 95th percentile of absolute differences in the endpoints of equal-tailed 90% intervals for those probabilities.
Both use percentage points. A pass requires gaps below 0.2 and 1 respectively. Report medians over eight inference
seeds and count how often Laplace passed both checks.

| Case | NUTS gaps | Laplace gaps | Passes | Speedup through means | Through intervals |
| --- | ---: | ---: | ---: | ---: | ---: |
| Original 512 rows | 0.069 / 0.500 | 0.181 / 0.612 | 5/8 | 13.2× | 2.9× |
| Correlation 0.99 | 0.082 / 0.510 | 0.173 / 0.599 | 7/8 | 63.3× | 10.7× |
| 27 events | 0.034 / 0.353 | 0.433 / 1.442 | 0/8 | 13.8× | 2.8× |
| 5 events | 0.025 / 0.268 | 0.599 / 3.641 | 0/8 | 16.2× | 3.5× |
| 8 exceptions per side | 0.042 / 0.346 | 0.569 / 1.893 | 0/8 | 14.2× | 3.2× |
| 1 exception per side | 0.021 / 0.234 | 0.722 / 5.623 | 0/8 | 18.4× | 3.8× |
| Eight observed groups | 0.172 / 0.820 | 4.783 / 9.375 | 0/8 | 69.5× | 41.8× |

The short NUTS runs passed both accuracy checks on all 48 regressions and five of eight fits to the hierarchy.
For regressions, score 512 independent test rows. For the hierarchy, score eight fitted group rates equally and
check a new group separately below. The latter workload predicts just nine probabilities per draw.

Speedups are medians of [16 paired ratios](stress-times.csv) per case across two warmed processes. Each includes
fitting and drawing. The last column adds sorting for intervals. The threefold speed target applies through means.
Machine load varied. For the correlated case the two process medians through means were 74.3× and 46.9×.
NUTS took a median 65,026 retained leapfrog steps there, up from 11,642 on the original data.

## How far can the data change?

Repeat with five independently generated training and test pairs per regression. Integrate each Gaussian projection
[directly](README.md#prediction-accuracy) to remove Laplace draw noise. The ranges below span the five datasets for
each setting. The counts refer to training data. A pass here measures accuracy only.

| Setting | Events or exceptions per side | Mean gap | Endpoint gap | Passes |
| --- | ---: | ---: | ---: | ---: |
| Original intercept 0.3 | 283–311 events | 0.158–0.193 | 0.421–0.465 | 5/5 |
| Correlation 0.99 | 286–313 events | 0.148–0.169 | 0.379–0.409 | 5/5 |
| Intercept 0 | 256–277 events | 0.145–0.213 | 0.389–0.508 | 4/5 |
| Intercept −1 | 138–167 events | 0.206–0.243 | 0.436–0.525 | 0/5 |
| Intercept −2 | 59–77 events | 0.371–0.410 | 0.669–0.798 | 0/5 |
| Intercept −3 | 21–36 events | 0.441–0.522 | 1.156–1.773 | 0/5 |
| Intercept −5 | 2–8 events | 0.569–0.747 | 3.073–5.696 | 0/5 |
| Class overlap | 64 of 256 | 0.279–0.296 | 0.460–0.493 | 0/5 |
| Class overlap | 32 of 256 | 0.415–0.437 | 0.758–0.835 | 0/5 |
| Class overlap | 8 of 256 | 0.518–0.567 | 1.781–1.940 | 0/5 |
| Class overlap | 1 of 256 | 0.657–0.740 | 4.964–5.753 | 0/5 |

The mean gap exceeded the limit before the interval gap did. Treat close calls cautiously. Even splitting the
original reference into two pairs of chains gave a mean gap of 0.032 points. These results depend on the priors,
sample size and test population. An event count alone cannot establish a safe range.

- **Rare events.** With five training events, predictions for the 52 highest-risk test rows averaged 1.85% under
  NUTS and 2.75% under Laplace. Only four test outcomes were positive. At intercept −5, NUTS had a lower Brier score
  on all five datasets and lower log loss on four. At −3 Laplace had lower log loss on four despite missing both
  agreement limits. Agreement with NUTS and accuracy against outcomes answer different questions.
- **Near separation.** With one exception on each side, the estimated success rate on the negative side rose from
  0.76% with NUTS to 1.48% with Laplace. NUTS had lower log loss and Brier score on all five datasets.
- **Correlation.** The first two slopes have opposite signs, so much of their effect cancels. This comparison says
  little about the slopes individually or predictions where the predictors move apart.

## Why the hierarchy matters

The [eight-group model](../../notes/performance/aot-jit-comparison/Workload.cs) has 139 successes in 296 trials.
The log odds in group `g` are `μ + σ z[g]`, with independent normal priors of standard deviation 1.5 for `μ` and 1
for each deviation, all centered at zero. The spread `σ` has a unit half-normal prior. Fit in `log σ` with the
Jacobian. For a new group draw a fresh standard normal deviation for each joint draw. Compare the NUTS reference
with 262,144 independent Gaussian draws.

| Quantity | NUTS reference | Laplace |
| --- | ---: | ---: |
| Median spread on the log odds scale | 0.58 | 1.64 |
| 90% interval for spread | 0.19–1.23 | 0.91–2.99 |
| Mean rate for the group with 4 successes in 5 trials | 55.2% | 68.1% |
| Mean rate for a new group | 44.6% | 46.1% |
| 90% interval for a new group's rate | 18.5–72.5% | 3.3–94.9% |
| Chance a new group's rate falls below 20% | 6.1% | 25.2% |

The new group's mean hides most of the disagreement. The Gaussian puts much more mass on large differences between
groups. It pulls the small group's rate less toward the population and gives much wider tails for a new group.
This is one dataset and one parameterization. Use NUTS for decisions about pooling and group tails here.

## Reproduce the comparison

Use the [baseline environment and timing procedure](README.md#checks-and-reproduction). Run the first command twice
in separate processes. The other two commands check additional datasets and intermediate settings without timing.

```shell
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- stress
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- stress replicate
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- stress sweep
```

[Stress.cs](Stress.cs) defines the cases. [Logistic.cs](Logistic.cs) shares fitting and prediction with the baseline.
Keep its six coefficients and independent normal priors of standard deviation 2. Training seeds are 3 and 11–14.
Add 20261223 for the test seed. Reuse the same random inputs across settings within each seed.

- For correlation, replace the second predictor with `0.99 x₁ + √(1 − 0.99²) x₂` in both samples.
- For class overlap, alternate the first predictor between −1 and 1. Reverse the usual outcome on exactly `k` rows
  per side. Match each exception to a training row with identical predictors and the opposite outcome to prevent
  complete separation. Reverse test outcomes independently with probability `k/256`.
- Compare the estimated precision with analytic derivatives at each mode. The largest entrywise difference was
  below `4e-9`. For the hierarchy, starts at log spread −2, 0 and 1 agreed within `1e-4` in every coordinate.
  The eight mean rates computed from the reference coordinates agreed with the compiled model within `1e-12`.
- Keep target acceptance 0.8 for the regressions. A pilot hierarchy reference at 0.95 had one retained divergence.
  Discard it and use 0.99 for all reported hierarchy runs. Each reference has four parallel chains with 1,000 warmup
  and 8,000 retained draws each. Short runs use 500 of each per chain.

All 56 references had zero retained divergences and depth hits, maximum rank-normalized R-hat below 1.001, minimum
bulk and tail effective sample sizes above 7,200 and 9,300 respectively and minimum E-BFMI above 0.66. Warmup had
12–36 divergences per reference. No short run had a retained divergence or depth hit. Two short hierarchy fits
(seeds 5 and 8) missed the R-hat limit of 1.01 and the effective sample size minimum of 400. Both remain in the
timings and short-run summaries. Only the longer runs serve as references.

The [scores](stress-scores.csv) use probabilities on the 0–1 scale. `limit` is direct integration for regressions
and the larger Gaussian sample for the hierarchy. `halves` compares the first two reference chains with the last
two and reports scores for the first pair. `focus_mean` covers the 52 highest true risks, the negative side for
class overlap or the new group for the hierarchy. The two timed processes repeated all scores and diagnostics.

The intercept series uses `control`, `balanced`, `moderate`, `lower`, `uncommon` and `rare` in descending order.
The overlap series uses `split64`, `split32`, `overlap` and `near` in decreasing order of exceptions. To repeat a
single timed case, append its name to `stress`. The other two timed cases are `correlated` and `groups`.

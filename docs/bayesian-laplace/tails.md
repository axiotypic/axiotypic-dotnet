# Checking Laplace intervals and tails

**Add a paired check alongside the [skew warning](screen.md) in the trial.** It caught every inaccurate symmetric
single-peak example in this experiment, including the uniform probability that defeated the skew check. It missed
some separated peaks, even when given the direction of the prediction. Keep a separate search for competing modes
when those are plausible.

## Two checks using the same fitted Gaussian

Let `ℓ` be the unconstrained log target, `m` its mode and `LLᵀ` the precision. For each coordinate solve
`Lᵀ v = eᵢ`. On that line a displacement of `t v` has Gaussian log density `−t²/2` relative to the peak.

1. **Check both sides.** Evaluate `r(t) = ℓ(m + t v) − ℓ(m) + t²/2`. Warn if `|(r(3) + r(−3))/2|` reaches
   `log(1.25)` on any line. Averaging cancels the odd part of the departure, separating width from skew. A positive
   average means more density relative to the peak than the Gaussian predicts at that distance.
2. **Look farther out.** On each ray `u = v` and `u = −v`, compare the outward slopes `s(t) = uᵀ ∇ℓ(m + t u)`.
   Warn if `s(8) − s(3) > 1e-6`. An increasing slope violates concavity along that segment. A heavy tail or a
   second peak can cause this. The slope can increase while the density is still falling.

For a specific linear prediction `aᵀθ`, also probe along `v = C a / √(aᵀ C a)`, where `C = (LLᵀ)⁻¹`. Obtain
`C a` by solving a linear system. This checks the line that moves that prediction most for a given Gaussian distance.
The wider search also checks for a slope increase from 8 to 16. The distances and warning thresholds are exploratory.
The checks sample the shape at a few points. They do not estimate how much probability lies beyond those points.

## Exact tail probabilities

For each fitted Gaussian, find its nominal 5% and 1% quantiles on each side. Use the known target distribution
to compute the actual mass outside each endpoint. Count a failure when any tail differs by at least 20% of its
nominal mass. That allows 1 percentage point of error at 5% and 0.2 points at 1%. Checking each tail separately
prevents opposite errors from canceling. These are new tolerances for this experiment.

| Target family | Inaccurate | Accurate | Axes alone | With prediction direction | With direction and wider search |
| --- | ---: | ---: | ---: | ---: | ---: |
| Symmetric, single peak | 20 | 10 | 20 / 3 | 20 / 3 | 20 / 4 |
| Separated components | 24 | 12 | 12 / 3 | 16 / 6 | 23 / 10 |
| Extra challenges | 6 | 0 | 1 / 0 | 1 / 0 | 2 / 0 |

Each pair gives **failures detected / false alarms**. Among the first 30 cases, 14 missed the 5% criterion and
20 missed the 1% criterion. The paired shape test at distance 3 alone caught 17 of the 20 with one false alarm.
The slope check caught the remaining three at the cost of two additional false alarms.

- **Symmetry.** Start with a uniform probability on [0, 1] and fit the Gaussian on the log odds scale. Its nominal
  5% and 1% tails hold 8.90% and 3.59% each under the exact distribution. Both means are 50% on the probability
  scale. The paired check also caught tails that were too light. For equal normal components centered at ±0.7 with
  unit variance, each nominal 5% tail held just 2.79%.
- **Direction.** Give a central standard normal 90% of the mass and put 5% at each of two other unit-variance
  components along a diagonal in six dimensions. The axis checks missed all six failures. Adding the diagonal
  as the prediction direction caught four. The wider search caught all six, but also warned on five of six
  matching cases where the extra components shared only 0.1% of the mass.
- **Distance.** With two equal unit-variance components eight units apart, the Gaussian at the first peak puts
  1% above its upper endpoint. The true mass there is 50.5%. The log density at distance 3 looks almost Gaussian.
  The outward slope increases by about 3 between distances 3 and 8, triggering the warning.
- **Blind spots.** Put 5% in each of two narrow components centered at ±5 with standard deviation 0.1. All the
  probes miss them, including the wider search. Each nominal 1% tail holds 5.9%. A sufficiently narrow peak can
  fit between any fixed set of probes. Moving the outermost probe farther away cannot solve this problem.

## What this adds on the existing benchmarks

The [57 saved comparisons](screen.md#comparison-on-the-existing-fits) have a different endpoint criterion. A failure
means the 95th percentile of absolute differences from the saved NUTS interval endpoints reached 1 percentage point
on the predicted probability scale. No new reference chains were needed.

| Rule | Endpoint failures caught out of 21 | False alarms out of 36 |
| --- | ---: | ---: |
| Absolute log density departure on either side at 2 or 3, or increasing slope | 21 | 25 |
| Paired departure at 3 or increasing slope | 18 | 0 |

Three regressions with intercept −3 escaped the paired check. The skew warning caught them. All 21 endpoint
failures also failed on the means, so these data alone cannot show how well the checks detect isolated interval
errors. Combining the skew and paired checks kept the original 42 detections and two false alarms on the joint
criterion. The symmetric examples above show where the second check contributes.

The paired check takes `4d + 1` evaluations of the log target and gradient, including the mode. Each requested
direction adds four. With six coefficients the 25 evaluations took a median 0.22–0.27 ms across two warmed Release
processes. Each process used the median of eight checks per fit, then the median over the 55 small regressions.
Times exclude fitting, scoring and extra probes at 2 and 16. Both processes reproduced every warning.

## Reproduction

Use the [benchmark environment](README.md#checks-and-reproduction) from the repository root. The first two commands
print CSV. The third reads the archived results, including the earlier benchmarks. None runs a sampler.

```shell
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- tails
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- tails models
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- audit
```

[Tails.cs](Tails.cs) uses the same probes for the [analytic cases](tails.csv) and [fitted models](tail-models.csv).
The analytic cases use the local maximum reached from zero and its analytic curvature. Only scoring uses the exact
cumulative probabilities. The CSV stores probabilities as fractions. `warning` uses the absolute departure on either
side. `paired` averages the two log departures at 3 and checks the slope out to 8. `extended` adds the slope check
out to 16. Projection columns include the direction of the requested marginal.

- **Single peak.** Use a standard normal, symmetric Beta(a, a) densities transformed to log odds with the Jacobian,
  Student's t distributions, two equally weighted overlapping unit normals at opposite offsets and mixtures of
  centered normals. The `setting` field gives the shape, degrees of freedom, offset or broad component scale and
  weight respectively.
- **Separated components.** The `two` cases have unit-variance components at zero and a positive distance. The
  `satellites` cases divide the extra mass equally between opposite offsets. Settings give distance and total extra
  weight. In six dimensions the specified marginal is along the normalized all-ones vector. Orthogonal directions
  are independent standard normals.
- **Extra challenges.** Test narrow peaks at and between probe locations and distant peaks at ±40. Settings give
  distance and standard deviation. These constructed cases illustrate how the probes can fail. The counts cannot
  predict how often errors will occur on new models.

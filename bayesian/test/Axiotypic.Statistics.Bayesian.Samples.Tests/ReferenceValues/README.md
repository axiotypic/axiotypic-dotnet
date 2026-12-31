# Reference values for the samples

[`QuickStartTests`](../QuickStartTests.cs) runs the [C#](../../../samples/QuickStart/QuickStart.cs) and
[F#](../../../samples/QuickStart/QuickStart.fsx) samples and compares what they print with `quickstart.json`. The .NET
build and tests only read the file, so they do not need NetMC. All the data are made up.

## Precision

The prior and the three measurements each contribute precision 1. The posterior mean is (0 + 0.5 + 1 + 1.5) / 4
and the posterior standard deviation is 1 / √4. The normal upper tail at 0.5 is 0.3085375387. The median is 0.75
and the 95th percentile is 0.75 + 0.5 × 1.644853627 = 1.5724268135. The chance of exceeding 5 is the normal tail
at 8.5, less than 1e-16.

For seed 720, allow errors of 0.07 for the first probability, 0.09 for the median, 0.12 for the upper quantile
and 0.05 for the standard deviation. These are smoke checks on 4,000 correlated draws. The
[fixed-chain tests](../../Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#monte-carlo-precision) check the
errors themselves and the repeat study checks their scale.

## CustomDistribution

The [sensor sample](../../../samples/CustomDistribution/README.md) uses twelve synthetic temperature errors.
The [tests](../CustomDistributionTests.cs) compare both languages and check the results against a one-dimensional
integral. The sampler uses seeds 1 for prior draws, 2 for fitting and 3 for simulation.

For any subset of the errors, let `n` be its size, `m` its mean and `S` the sum of squared deviations from `m`.
For all twelve, `m = 1` and `S = 8.25`. Given the noise standard deviation `s`, the errors are independent normal
values with a common bias. The prior for that bias is normal with mean 0 and variance 4. Completing the square
and integrating out the bias gives the following weight, including the rate 1 exponential prior for `s`.

```text
D = s² + 4n
w(s) = (2π)^(-n/2) s^(1-n) exp(-s - S/(2s²) - nm²/(2D)) / sqrt(D)
Z = integral of w(s) over positive s
```

At a given `s`, the conditional bias has mean `b = 4nm/D` and variance `v = 4s²/D`. Average `s`, `b`, `v + b²`
and `v + b² + s²` with weights `w(s)/Z`. The last two quantities give the second moments of the bias and the next
error. Subtract the squared mean from each before taking the square root. The log score for a reading is
`log Z` for all twelve minus `log Z` for the other eleven.

Midpoint sums from 0 to 40 with steps of 0.002 and 0.001 agree to four decimals. The posterior means of the
noise SD and bias are 0.9302 and 0.9815. The bias and next error have standard deviations 0.2725 and 0.9927.
The twelve log scores sum to −16.7696.

The prior mean tolerance of 0.05 allows seven standard errors for 20,000 independent draws. For 4,000 posterior
draws, the tests allow 0.06 for the mean noise SD, 0.07 for mean bias and 0.12 for mean simulated error. The
standard deviation tolerances are 0.05 for bias and 0.10 for a new reading. The leave-one-out approximation may
differ by 0.30 per reading and 0.80 in total. Omitting the normalizing constant alone shifts each score by about 0.92.

## Diffusion

[`DiffusionModelTests`](../DiffusionModelTests.cs) checks the C# density and simulation of the
[Diffusion sample](../../../samples/Diffusion/README.md), and [`DiffusionTests`](../DiffusionTests.cs) checks what both
programs print. All the data are simulated.

### Density

Write v for the drift, a for the boundary distance, t for the decision time and u = t / a². The density of a trial is
`exp(±v a / 2 − v² t / 2) f(u) / a²`, with a plus for the upper boundary. For a start midway, f has two series ([Navarro
and Fuss, 2009](https://doi.org/10.1016/j.jmp.2009.02.003)). Both add terms for k = 0, 1, 2 and so on.

```text
f(u) = (2π u³)^(-1/2) Σ (−1)^k (k + 1/2) exp(−(2k + 1)² / (8u))
f(u) = π Σ (−1)^k (2k + 1) exp(−(2k + 1)² π² u / 2)
```

[`diffusion.py`](diffusion.py) writes `diffusion.json` with mpmath 1.4.1. It has the log density and its slopes for the
drift, the boundary distance and the delay at 20 points, with u from 0.002 to 2,000 and two points at exactly 0.5. Run
it with uv in this directory:

```shell
uv run --locked diffusion.py
```

The script takes each input as the exact value of its `double`, and stops if any of these checks fails:

- The two series agree to 80 digits at every point. It uses up to about 4,500 digits, because at u = 2,000 the terms of
  the first series cancel down to exp(−9,870).
- The slopes agree with finite differences to 20 digits.
- At five values of u from 0.02 to 12, log f(u) agrees to 20 digits with an inverse Laplace transform. The transform of
  f is `1 / (2 cosh(sqrt(s / 2)))`. This check uses neither series.

The tests allow an error of 1e−12 (1 + |x|) for a reference x. We set this limit before the first comparison. The
largest error on Linux x64 was 4e−16 (1 + |x|). With only the series for short times, the tests require an error above
1e−3 (1 + |x|) from u = 4 with 11 terms, and from u = 8 with 31 or 200 terms.

### Chance, mean and variance

The Laplace transform of the decision time is `cosh(v a / 2) / cosh(a sqrt(v² + 2s) / 2)`. The derivatives of its
logarithm at s = 0 give the mean and the variance. With h = a / 2, they are

```text
chance of the upper boundary = 1 / (1 + exp(−v a))
mean     = h tanh(h v) / v
variance = h tanh(h v) / v³ − h² / (v cosh(h v))²
```

Without drift they are 1/2, h² and 2 h⁴ / 3. The integrals of the density must agree within 1e−10. For 100,000 simulated
trials, allow four standard errors for the chance, for the mean, and for the share of trials with each choice up to five
different times.

### Posterior

At a given boundary distance and delay, the posterior of the drift is normal. Its precision is the sum of the decision
times plus 1/4 from the prior. Its mean is a / 2 times the number of upper choices minus the number of lower choices,
divided by the precision. So the tests need a grid for the boundary distance and the delay only. They calculate f as the
product of (1 − exp(−n / u))³ over n = 1, 2 and so on, times the first term of the series for short times. The sample's
log density does not use this product.

| Parameter | Mean | SD |
| --- | ---: | ---: |
| `drift` | 1.0106187 | 0.1173833 |
| `boundary` | 1.3268447 | 0.0497425 |
| `delay` | 0.3063282 | 0.0085682 |

Halving both steps of the grid changes none of these digits. Allow a quarter of the SD for each printed mean and SD, and
0.0005 for rounding. That is five standard errors of a mean from 400 effective draws, the fewest that pass the sampling
check. For the mean of a single chain, allow half of the SD, for 100 effective draws.

These weak priors hardly move the estimates, so this check would miss a small change to them.

### Chains

A fit with both series must pass `CheckSampling` for four datasets, with two chains started at a boundary distance of
0.03 and two at 1. We repeated these fits with 60 other sampler seeds each. All 240 passed, with a largest R-hat of
1.005 and a smallest effective sample size of 1,618. A failure therefore points to a change in the code and not to bad
luck.

## Rethinking

[`RethinkingSampleTests`](../RethinkingSampleTests.cs) compares the [sample](../../../samples/Rethinking/README.md) with
midpoint sums. All the data are made up. The tests repeat the simulations with the same `Philox` seeds as the programs:
61 for the legs, 133 for the ponds and 123 for the monks. The integrals use only .NET arithmetic.

- **Legs.** Let `u` be the average of the two legs and `d` their difference. The mean height is then
  `a + (bl + br) u + (bl − br) d/2`. These three coefficients have independent normal priors with means 10, 4 and 0 and
  variances 10,000, 200 and 200. Given the noise standard deviation, their posterior is normal and its integral has a
  closed form. Integrate over the standard deviation from 0.3 to 1.5 in steps of 0.0005.
- **Admissions.** With gender alone, each log odds has its own integral over (−4, 4) with 4,000 cells. With departments,
  use 120 cells for the male log odds over (−6, 6) and 100 for the gap over (−1, 1). At each pair, every department has
  an independent integral over (−8, 8) with 800 cells.
- **Ponds.** Use 40 cells for the mean over (0.3, 3.3) and 40 for the standard deviation over (0.4, 2.8). At each pair,
  every pond has an independent integral over (−8, 12) with 300 cells. The same integrals give the mean probability of
  survival, and so the mean error for each size of pond.
- **Monks.** Only the number of zeros and the sum of the counts matter. Use 500 cells for the log odds of drinking over
  (−8, 2) and 260 for the log rate over (−0.6, 0.7).

Doubling the cells in every grid except that for the legs changes no moment by more than 2e−8.

Allow a quarter of the posterior standard deviation for each mean and each standard deviation. That is five standard
errors of a mean from 400 independent draws, the smallest effective sample size that passes the sampling check. Allow
0.01 for the mean error of the model in each size of pond.

## Behavior models

[`BehaviorModelsTests`](../BehaviorModelsTests.cs) compares what the [sample](../../../samples/BehaviorModels/README.md)
prints with midpoint sums. All the data are simulated or invented. The tests repeat the simulations with the same
`Philox` seeds as the programs, 1432 for forgetting and 1440 for learning. The integrals use only .NET arithmetic.

- **Forgetting.** Given the start, b, the center and the spread, the people are independent, and each one needs an
  integral over the logarithm of the rate. Use 55 cells for it over (−3.5, 2), 16 for the center over (−1.8, 0.6), 14
  for the spread over (0.1, 1.2), 14 for the start over (0.6, 1) and 20 for the logarithm of b over (−3, 2). Doubling
  the cells in all five grids changes each posterior mean by less than 0.005 of its standard deviation, and no predicted
  share by more than 0.00004.
- **Least squares.** For each b and rate, the best start has a closed form. Search the other two on 40 grids, each 0.7
  times as wide as the last. The bootstrap refits have no reference. Without the log odds, the test asks for 1 to 40
  failed refits, 20 to 180 starts above 1 and a largest start below 10. With them, no refit may fail or go above 1. The
  largest start guards against counting a refit that did not converge, because one of those reaches 420.
- **Detection.** For signal detection, integrate over the two normal scores d/2 − b and −d/2 − b in steps of 0.01 from
  −3.5 to 3.5. For the threshold model, use 1,000 cells for each of t and g.

Allow a quarter of the posterior standard deviation for each mean and each standard deviation, as for
[Rethinking](#rethinking). Allow 0.01 for the mean errors on day 28, and five of the printed standard errors for each
Bayes factor.

| Quantity | SciPy 1.18.1 |
| --- | ---: |
| Log evidence, signal detection, prior SD of 1 for d | −8.693491 |
| Log evidence, signal detection, prior SD of 2 for d | −9.286306 |
| Log evidence, threshold | −9.103757 |
| Bayes factor, prior SD of 1 | 1.5072 |
| Bayes factor, prior SD of 2 | 0.8331 |

A separate calculation with SciPy gave this table. The midpoint sums in the test agree with it within 0.00002.

### Learning model

[`LearningModelTests`](../LearningModelTests.cs) checks the C# model in two ways.

- **Log odds.** The log density of the model changes by the log odds of the last choice when only that choice changes.
  The test compares this with values worked out by hand for two people and five trials, within 1e−12.
- **Ranks.** Each of 100 datasets draws its true values from the prior and simulates 20 people for 12 trials. Count how
  many of the last draws of four chains lie below the truth. This gives five ranks, each with a chance of 1/5. The
  chi-squared statistic of the counts must be at most 22.1. The chance of more is 0.000196, from a sum over every
  possible set of counts. With five quantities, the chance of a false alarm is at most 0.001. One person's rate stands
  for all 20, because the people in a dataset share a center and a spread.

We chose the number of people, trials and datasets by trying three mistakes in a copy of the model. Those were an update
before the choice, an update of both options, and a value that fades when its option is not taken. With 20 people, 12
trials and 100 datasets, the statistic of at least one quantity was over the limit for each mistake. The right model
gave values of at most 5.9 in 1,000 datasets with other seeds.

The program scores the 20 choices in the last trial with `Loo`. Those are the only choices that no later term depends
on, as the test of the log odds shows. `BehaviorModelsTests` fits the first 59 trials alone and predicts the last one
from those draws in plain arithmetic. This leaves out all 20 choices at once instead of one at a time. In 40 simulated
datasets, the difference between the two mean log scores had a standard deviation of 0.0012 and was never above 0.0033.
The test allows 0.006 on the scale of the chance. With 21 other sampler seeds, the program printed 0.740 every time, and
no score was unreliable.

### Many datasets of forgetting

The README of the sample quotes averages over 100 other datasets. A separate program simulated dataset i with seed
50,000 plus 10i, for i from 0 to 99, and fitted it with the settings of the sample and the next seed. The seed after
that drew the 200 refits. Every fit passed its sampling check. In 99 datasets, at least one refit converged to a start
above 1. The mean errors on day 28 averaged 0.033 and 0.112 for people with six tests, and 0.064 and 0.110 for people
with two. The first number of each pair is for their own rates and the second for the typical rate. No test repeats this
study.

## Workflow

[WorkflowReferenceTests](../WorkflowReferenceTests.cs) checks the [batch fixture](../../../samples/Workflow/Batches.csv)
and calculates the references using only .NET arithmetic. These are invented data, version 1, December 27, 2026,
under the repository's MIT license. The [C#](../../../samples/Workflow/Workflow.cs) and
[F#](../../../samples/Workflow/Workflow.fsx) examples read the same rows. [WorkflowTests](../WorkflowTests.cs)
checks their output separately for each assignment.

### Independent scores

Leave out all ten trials of one batch. For a common rate, add the remaining successes and failures to the two prior
shapes of 2. For separate rates, use only the remaining batches with the same process label. If the two shapes are
a and b, the probability of the omitted count k is

`choose(10, k) × rising(a, k) × rising(b, 10 − k) / rising(a + b, 10)`.

Here `rising(a, k)` is the product of the k consecutive factors starting at a. Sum logarithms of the factors. For
the varying rate take a = p × c and b = (1 − p) × c, where c = exp(1 + z). Integrate the product of all batch
probabilities against 6p(1 − p) and a standard normal density for z. Divide by the same integral omitting just one
batch. Equal counts have the same score. Sum the log ratios once per batch, including repeats.

The midpoint grid has 120 cells in p over (0, 1) and 240 in z over (−8, 8). Halve each resolution separately, then
reduce the limits to ±7 at fixed spacing. Check every log score to 1e−10. This measures sensitivity to these choices.
It gives no formal error bound. A second calculation multiplying the factors on a 240 by 480 grid out to ±9 supplied
the constants. The paired standard error is the sample standard deviation of the 20 differences times √20.
Changing labels leaves the common and varying scores unchanged.

A Python script calculates the same scores with exact fractions and Gauss-Legendre points. It also gives the exact
shares of simulated datasets. The [reference values](../../Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#workflow-batches)
of the library tests explain it.

### Simulation allowances

Before testing the programs, run the three models at the sample settings with 100 × r added to each seed, for
r from 1 through 32. Use the same seed schedule for the two label assignments. The following are between-run
standard deviations on Windows x64 with .NET SDK 11.0.101, Release JIT. The tests use about six times the larger
relevant deviation, rounded up. The bounds measure run-to-run variation, separately from the paired standard error.

| Quantity | Original | Balanced | Allowance |
| --- | ---: | ---: | ---: |
| Common log score | 0.04327 | 0.04327 | 0.30 |
| Varying log score | 0.02827 | 0.02827 | 0.20 |
| Separate log score | 0.04200 | 0.08132 | 0.30 or 0.50 |
| Varying minus common | 0.05229 | 0.05229 | 0.35 |
| Its paired standard error | 0.01140 | 0.01140 | 0.07 |
| Separate minus varying | 0.04897 | 0.09448 | 0.30 or 0.60 |
| Its paired standard error | 0.01351 | 0.01611 | 0.10 |
| Estimated B minus A | 0.00664 | 0.00975 | 0.06 |

[WorkflowSimulationTests](../../Axiotypic.Statistics.Bayesian.Tests/WorkflowSimulationTests.cs) repeats this with 200
other seeds for each set of labels, on Linux x64. The averages agree with the exact results within five standard errors.
Every allowance above is at least six times the larger standard deviation in those runs.

For selected-row influence, update the beta parameters independently of the sampler. Under the original labels
the two posterior distributions are Beta(30,74) and Beta(74,30). Deleting batch 09 subtracts five from each
shape for A. Deleting batch 11 does the same for B. Under the balanced labels either deletion changes one
Beta(52,52) to Beta(47,47). The mean of Beta(a,b) is `a / (a + b)`. Multiply the difference of the two means
by ten and subtract the corresponding full estimate.

The tests allow 0.06 expected successes per ten for each mean and 0.08 for the change. For each fit add
the two beta variances `a b / ((a + b)² (a + b + 1))` and multiply by 100. Add the full and omitted variances
for independent fits. Divide that sum by a budget of 2,000 effective draws per fit and take the square root.
The resulting standard error is about 0.01990 for the original change and 0.02211 for the balanced change.
The 0.08 allowance covers about 4.02 and 3.62 standard errors respectively. Use seeds 32, 7158 and 7160 for
the full fit and the two omissions. Reuse this schedule across label assignments.

Compare each prior and posterior share with its exact value q. Allow 5 √(q (1 − q) / 5000), plus 2/8000 for events that
are almost impossible. The 8,000 datasets simulated after a fit are not independent, because the draws of the sampler
are not. The largest standard deviation of a share in the 200 runs was 0.00575, as for about 7,500 independent datasets.
The rule assumes 5,000. The balanced gap is zero, so every inclusive upper share is exactly one, and the lower share is
the chance of a tie.

The exact shares show that both richer models often produce the observed spread, and that only separate rates
routinely produce the original gap. The samples also keep a failed depth-one pilot out of both comparisons and the list
of candidates for averaging.

## Calibration

[`CalibrationTests`](../CalibrationTests.cs) checks the [sample](../../../samples/Calibration/README.md) against answers
that use neither its code nor the libraries. All the data are invented.

| Quantity | Reference in the test | Limit |
| --- | --- | --- |
| Supplier probabilities | Exact fractions in whole numbers | √(p(1 − p)) / 8 |
| Faulty rate, mean and SD | Beta(8, 22) and Beta(12, 28) | Exact SD / 8 |
| Mean noise for each prior | Midpoint sum over the log of the noise, 20,000 cells from −5 to 3 | Exact SD / 8 |
| Average error in 200 datasets | 0.8 × 3 − 3 = −0.6 and 0.8 × 5.5 − 3 = 1.4 | 5 × 0.8 / √200 = 0.283 |
| Coverage in 200 datasets | 0.8571108327 and 0.5352939706 | 5 × √(p(1 − p) / 200), 0.124 and 0.176 |
| Error of the sampler alone | The exact posteriors of the same 200 datasets | 5 × 0.8944 / √(400 × 200) = 0.0158 |
| Average interval width | 2 × 1.6449 × 0.8944 = 2.9424 | 3 × 0.0158 = 0.0474 |
| Rank counts in 500 datasets | Binomial with probability 1/5 | 65 to 139 |

- **One fit.** One eighth of the SD is five standard errors at an effective sample size of 1,600. The tests require that
  size in the second and third tables. The conditional probabilities of a supplier vary less than a yes or no answer
  would, so √(p(1 − p)) is an upper bound for their SD.
- **Many fits.** The sampling check asks for an effective sample size of 400, so use that for each of the 200 fits. A 5%
  or 95% quantile of a normal posterior has about 2.1 times the error of its mean. The difference between two of them has
  about 3 times.
- **Closed form.** With four readings, sum of squares q and the change of variables, the mean variance is q / (√q + 1),
  a ratio of modified Bessel functions. For q = 4 it is 4/3. The midpoint sum agrees to 1e−10 for q = 1, 4 and 9.
- **Coverage.** In SciPy 1.18.1, use `norm.cdf` for the chance that a normal posterior mean with SD 0.8 falls within
  1.4712 of the truth.
- **Ranks.** The limits are `binom(500, 0.2).ppf` at 0.001 / 60 and one minus that, for two tails, five ranks, two
  quantities and three priors. A separate integration over the truth and the data puts the chances of ranks 0 to 4 at
  0.344, 0.238, 0.179, 0.138 and 0.102 without the term. The check then finds the error with probability 0.999 or more.
- **No posterior.** The chance of four zero readings is (2Φ(1) − 1)⁴ = 0.2172. Every such dataset must fail its check.

These limits, seeds and numbers of datasets were set before the first run. Two choices followed it.

1. With the default target acceptance of 0.9, between 107 and 148 of the 500 calibration fits for each prior had a
   warning, nearly always for divergences. A study with 300 other datasets and other seeds compared targets. At 0.99 the
   fits with a divergence fell from 69 to 1 for the prior on the standard deviation, and from 88 to 6 for the prior on
   the variance without the term. The noise models use 0.99. Every row of ranks gave the same verdict with both targets.
2. The study left 2% to 4% of fits with a warning, mostly an R-hat just above 1.01. The tests allow warnings in 5% of the
   fits with the normal model, in 10% of the calibration fits and in three of the rounded datasets that have a posterior.

## GrowthDiscrepancy

[`GrowthDiscrepancyTests`](../GrowthDiscrepancyTests.cs) checks the
[sample](../../../samples/GrowthDiscrepancy/README.md) against [sums over a grid](../GrowthReference.cs). The sums use
neither the code of the sample nor the model library. The test makes the same readings from the same seeds.

- **What the sum covers.** The final height has a normal prior and multiplies the curve, so its integral has a closed
  form. The two readings on a day enter through their average and their difference. That leaves the midpoint, the time
  scale, the noise, and the size and length of the gap. The sum gives the mean, the SD and the probability below the
  truth for every quantity in the tables.
- **Accuracy.** With steps 1.4 times smaller, no mean or SD moved by more than 0.3% of a posterior SD. On every axis,
  the first and last points together must hold less than 0.0001 of the probability. In SciPy 1.18.1,
  `multivariate_normal.logpdf` with the 32 × 32 covariance gives −75.91791010242304 for the first dataset at one
  point, and the grid code agrees to 13 digits. A fast test checks a second point.

| Quantity | Limit |
| --- | --- |
| One dataset, mean | Exact SD / 8, with an effective sample size (ESS) of at least 1,600 |
| One dataset, SD | 1.5 times that |
| 20 datasets, average mean | 5 × average SD / √(400 × 20) |
| 20 datasets, average SD | 1.5 times that |
| Intervals that contain the truth | The central range of the count at an ESS of 400, or 1,600 for one dataset, with 0.001 / 144 in each tail |
| Fits with a warning | None for one dataset. In 20 datasets, 4 with the larger gap and 2 with the others |

The limits for a mean are five standard errors at the stated ESS. The sampling check asks for 400. An SD has a larger
error than a mean if the tails are long, so it gets 1.5 times the limit.

**The rule for counts.** The grid gives the probability below the truth for each dataset. If a sampler had as many
independent draws as the ESS, the number of draws on the shorter side would be binomial. The interval contains the
truth if that number is more than 5% of the draws. This gives each dataset its own chance to count, and the chances
give the distribution of the total. For the larger gap the rule accepts 7 to 18 for the final height and 5 to 17 for
the midpoint. There are 72 counts with two tails each, so the chance of any false alarm is at most about 0.001.

The formula, the true gap, the days, the seeds and the limits for the means were set before the first fit. A trial
then used another formula, another gap and seeds from 3826000. It led to these choices, all before the first fit to
the data of the sample:

1. The first priors for the size of the gap were half-normal, with scales 10 and 2. They allow a gap of zero, where
   the other settings are known far better than elsewhere. The sampler cannot suit both. All 20 fits with the larger
   gap had a warning, and 12 with the smaller. The log-normal priors stay away from zero.
2. One chain got stuck far from the readings, because the sampler starts every parameter near zero. The final height
   and the midpoint are now sampled in standard units.
3. The target acceptance is 0.98 instead of 0.9, with 1,000 draws from each chain. In 40 trial datasets that left two
   warnings with the larger gap and none with the others. The allowed numbers of warnings come from this.

Three checks changed later.

1. The sum showed that passing the size of the gap as its variance moves the mean final height by 0.38, inside the
   limit of 0.70, but reduces its SD from 5.60 to 2.98. The deliberate mistake is therefore checked with the SD. That
   came before the first fit to these data.
2. The rule for the counts changed twice after the results were known. The first rule could not reject a count that
   was too high. The second let every uncertain dataset move in the same direction, so it still accepted 20 of 20 for
   the final height and the midpoint. The rule above rejects both. The printed counts were known when it was
   chosen. Its two settings are the ESS that the sampling check asks for and a total false alarm chance of 0.001.
3. The first grid was too short for the size and length of the gap, and no test looked at those edges. Both axes now
   have one more step at each end, and every axis is checked. The midpoint and the time scale lost points that held no
   probability. No mean or SD in the tables changed by more than 0.1% of a posterior SD.

The first run had no warnings. It passes the final version of every limit.

## QuickStart

### Origin

The model and the data come from the NetMC sample
[QuickStart](https://github.com/frankbuckley/netmc/blob/8ab0ff35f58d/samples/QuickStart/Program.cs) at commit
`8ab0ff35f58d`. NetMC has another license. Its author [agreed](https://github.com/axiotypic/axiotypic-dotnet/issues/52)
that this repository can use its samples under the MIT license.

NetMC wrote the file at the same commit, on 24 December 2026, with SDK 11.0.101 on Linux x64. It fitted the model 200
times, with the settings of the sample: four chains, 1,000 warm-up steps, 1,000 draws per chain and a target acceptance
of 0.95. The seeds were 1 to 200. After each fit it predicted the rate of a new group, `newRate`, which the NetMC sample
does not do.

For each of the 19 NetMC rows, the file has the mean, the standard deviation, the 5% quantile and the 95% quantile:

- `average` is the average of the 200 runs.
- `error` is the standard deviation between the 200 runs. It is the Monte Carlo error of one run.

In the 200 NetMC runs, the highest R-hat was 1.012, and there was one divergence.

### Bounds

These rules were committed before the first run of the samples here.

- **One run.** A printed number must lie within 5√(1 + 1/200) times `error` of `average`. The 1 is for the error of the
  run here, and assumes that a run here is as precise as a run of NetMC. The 1/200 is for the error of the average. A
  random error this large is rare: less than one in a million for each number, if the errors are normal.
- **R-hat** must be below 1.05.
- **Many runs.** The tests do not do this. To compare more closely, fit the model here with the seeds 1 to 200 too. Each
  average must lie within 5√((a² + b²)/200) of the NetMC average, where a and b are the standard deviations between runs
  in the two libraries.

The bounds for one run can catch a wrong model. NetMC itself falls outside them if the prior scale of the spread is 1.5
instead of 1, or if the prior standard deviation of the average is 0.5 instead of 1.5.

### What more runs showed

These figures came after the bounds, and did not change them.

- **200 seeds here.** All 76 averages agree within 2.5 standard errors of the difference. The bound is 5.
- **1,000 seeds in each library.** Five runs of each fell outside the bounds for one run. The errors are therefore not
  quite normal. Now and then a chain stays in one place for many draws, which often shows as divergences. Of the 1,000
  runs, 28 had a divergence in NetMC and 26 here.

A new platform, or a change to the sampler, can give other draws for seed 1. If the test then fails, look at the
divergences and R-hat, and try other seeds. A wrong result fails for nearly every seed, and a stuck chain for about one
in 200.

### Population predictions

The [independent quadrature estimates](https://github.com/axiotypic/axiotypic-dotnet/issues/473) use the eight groups
in QuickStart. The prior for the average log odds m is normal with mean 0 and standard deviation 1.5. The prior for the
spread s is half-normal with scale 1. For each pair (m, s), integrate each group's binomial likelihood over its own
standard normal z, with `p = logistic(m + s z)`. Multiply the eight integrals and the two prior densities. Normalize
over m and s.

Average `logistic(m)` under this posterior for the zero-deviation rate (0.442). For the population rate (0.448), first
integrate p over a fresh z at each pair. For the probability of zero or ten successes in one new group, integrate
`p^10 + (1-p)^10` instead. Average the result under the prior (0.188) and the posterior (0.035).

Composite Simpson integration reproduces these rounded values. Use 320 intervals from −9 to 9 for m, 160 from 0 to 6
for s and 512 from −9 to 9 for z. Halving all three interval counts changes each estimate by less than 0.00001.

The sample tests allow for Monte Carlo error separately from rounding. Use five standard errors plus 0.00055 for
rounding both numbers, then round the bound up. For the prior event use a standard deviation of at most 0.5 and
20,000 independent draws. For the two posterior rates calculated without a random deviation, assume 600 effective
draws and a standard deviation of 0.075, about a quarter of the spread of the fitted average log odds. For the
posterior event use 0.055 and the same effective size. For one random group use the between-run error in
`quickstart.json`. The [fixed-parameter tests](../../Axiotypic.Statistics.Bayesian.Tests/GroupRateTests.cs) check the inner
integrals separately against adaptive quadrature.

### Averages over a population of trials

Two draws of the rates in two groups are (0.2, 0.8) and (0.8, 0.2). The groups have 1 trial and 3 trials. By hand, the
average in the first draw is (1 × 0.2 + 3 × 0.8) / 4 = 0.65, and in the second (1 × 0.8 + 3 × 0.2) / 4 = 0.35.
Equal draw weights give 0.5. With weights 3 and 1 on the draws, the mean is (3 × 0.65 + 1 × 0.35) / 4 = 0.575.
Both samples must print these numbers to four decimal places.

For the fitted model, the mean of a weighted average equals the weighted average of the means, because all the rows use
the same draws. So `studyRate` must equal the sum of the printed means of the eight rates, each multiplied by its share
of the 296 trials. `planRate` must equal 0.3 `rate[2]` + 0.2 `rate[4]` + 0.5 `populationRate`. Allow 0.0001: up to
0.00005 for rounding the average, and as much for rounding the means. The checks above compare those means with NetMC
and with quadrature.

For `oneGroupRate`, replace `populationRate` with `newRate` at the same weight of 0.5. A fresh effect shared by
100 trials widens the interval in this example. The mean, standard deviation and both quantiles of `planCount`
and `oneGroupCount` must be 200 times those of their respective rates. Allow 200 × 0.00005 + 0.00005 for rounding.

### The program

Save this as a sample in NetMC, run it in the Release configuration, and send its output to `quickstart.json`:

```csharp
using System.Text.Json;
using NetMC;
using static NetMC.Functions;

const int Runs = 200;
int[] trials = [12, 45, 8, 110, 30, 22, 64, 5];
int[] successes = [3, 21, 1, 62, 9, 14, 25, 4];
var runs = Enumerable.Range(1, Runs).Select(Run).ToArray();
var rows = runs[0].Select((row, i) => new
{
    name = row.Name,
    average = Columns(i).Select(values => Math.Round(values.Average(), 6)),
    error = Columns(i).Select(values => Math.Round(Deviation(values), 6)),
});
Console.WriteLine("[\n  " + string.Join(",\n  ", rows.Select(row => JsonSerializer.Serialize(row))) + "\n]");

ElementSummary[] Run(int seed)
{
    var model = new Model();
    var group = new Dimension("group", trials.Length);
    var average = model.Normal("average", 0, 1.5);
    var spread = model.HalfNormal("spread", 1);
    var deviation = model.Normal("deviation", 0, 1, group);
    var rate = model.Deterministic("rate", Sigmoid(average + (spread * deviation)));
    model.Binomial("successes", trials, rate, observed: successes);
    var fit = model.Sample(draws: 1000, tune: 1000, chains: 4, targetAccept: 0.95, seed: (ulong)seed);

    var next = new Model(fit);
    var newDeviation = next.Normal("newDeviation", 0, 1);
    next.Deterministic("newRate", Sigmoid(next.Fitted("average") + (next.Fitted("spread") * newDeviation)));
    var prediction = next.Update(drawsEach: 1, seed: (ulong)seed);
    Console.Error.WriteLine($"{seed} {fit.Divergences} {fit.Summary().Max(row => row.RHat)}");
    return [.. fit.Summary(), prediction["newRate"].Summary(0)];
}

// The four estimates in row i of the table, each with one value per run.
double[][] Columns(int i) =>
[
    [.. runs.Select(run => run[i].Mean)], [.. runs.Select(run => run[i].StandardDeviation)],
    [.. runs.Select(run => run[i].Lower)], [.. runs.Select(run => run[i].Upper)],
];

double Deviation(double[] values) =>
    Math.Sqrt(values.Sum(value => Math.Pow(value - values.Average(), 2)) / (values.Length - 1));
```

## GrowthCurve and Updating

The synthetic data, models and rounded estimates come from NetMC at `8ab0ff35f58d`, read on December 26, 2026.
See [GrowthCurve](https://github.com/frankbuckley/netmc/blob/8ab0ff35f58d/samples/GrowthCurve/Program.cs),
[Updating](https://github.com/frankbuckley/netmc/blob/8ab0ff35f58d/samples/Updating/Program.cs) and the
[migration baseline](https://github.com/frankbuckley/netmc/blob/8ab0ff35f58d/docs/migration-baseline.md).
The permission in [#52](https://github.com/axiotypic/axiotypic-dotnet/issues/52) covers both samples under MIT.
Run the programs as described in that baseline to reproduce the following central 90% intervals at 60 months.

| Expected score | Mean | 5% | 95% |
| --- | ---: | ---: | ---: |
| GrowthCurve | 25.3 | 23.6 | 27.0 |
| Updating after three tests | 30.8 | 28.5 | 32.9 |
| Updating with a joint refit | 30.8 | 28.3 | 33.0 |

Both fits use four chains with 1,000 warm-up steps and 1,000 draws per chain, and target 0.9 acceptance. The data and
the first fits use seed 1. Each update uses ten proposals per draw and seed 1. The refit uses seed 2. The tests need
only the published numbers, with no dependency on NetMC.

NetMC's GrowthCurve targets 0.97 acceptance. The target sets the step size of the sampler, not the model, so both
estimate the same intervals. On one x64 machine with seed 1, the fit at 0.9 took about a third less processor time, or
about a sixth less without vector instructions. With seeds 1 to 7 it had no divergences, an R-hat below 1.01 and an
effective sample size of at least 1,700, above the 1,000 that the bounds below assume.

### Bounds for the published estimates

These are single runs. The baseline gives a minimum effective sample size of 2,984 for GrowthCurve and a weight
effective sample size of 9,609 for the last update. Weights alone do not measure the precision of the population
fit. For the error calculation assume 1,000 effective draws per run, a quarter of the original draws. This is an
approximation, including for the refit and the tails, for which the baseline gives no effective sizes.

- Estimate the standard deviation s from the reference interval width divided by 3.29, using a normal approximation.
  Allow five standard errors of the difference of two means, 5 s √(2/1000), plus 0.05 for rounding the reference
  and 0.00005 for printing four decimal places.
- For each endpoint multiply the sampling term by 2.12. The standard error of a sample quantile at probability p
  is approximately √(p (1 − p) / n) divided by the density there. At p = 0.05 or 0.95 the standard normal density
  is about 0.103. Check the log odds of the growth curve by transforming the endpoints, since the link is increasing.
- Compare the three-test update with the independent refit using the larger of their two sampling errors and
  allowing for rounding both printed values.
- At every age check the simulation separately. The variance of a new score equals the variance of the expected
  score plus the average conditional variance, 60 p (1 − p) (60 + c) / (1 + c), where c is the concentration.
  Conditional on the 4,000 fitted draws the new scores use independent random numbers. Allow five standard errors
  for their mean and standard deviation, using the predictive standard deviation divided by √4000 for each.
  For a normal distribution the standard deviation needs only about 1/√2 as much margin as the mean.
  The larger margin allows for skew in the counts. Allow 0.001 more for printed values.

## Change year and normal mixture

[`MarginalizationTests`](../MarginalizationTests.cs) runs both languages with seed 279 and compares the printed
results. For [ChangeYear](../../../samples/ChangeYear/), use the [exact posterior over years][years] and the same bounds
as the model tests. The leading three years have probabilities 0.220803 for 1892 and 0.170341 each for 1890 and 1891.

For [NormalMixture](../../../samples/NormalMixture/), enumerate the eight assignments of the three readings.
For each assignment multiply the three normal densities at their assigned scales. If k readings use the precise
instrument, integrating the uniform mixing fraction p multiplies the product by k! (3 − k)! / 4!. Normalize the
eight products. Sum the weights of the assignments that use the precise instrument for a given reading to get its
probability. The conditional mean of p given an assignment is (k + 1) / 5. Average it with the same weights.

Allow 0.04 for the estimated mean of p and the first two probabilities. For the last reading the exact probability
is only 0.005183, so use 0.002. These bounds cover Monte Carlo error and exclude zero for all three probabilities.

[years]: ../../Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#coal-mining-counts

## Study planning

[`StudyPlanningTests`](../StudyPlanningTests.cs) checks the [StudyPlanning sample](../../../samples/StudyPlanning/README.md).
It makes the same simulated studies as the programs, from the same seed, and works out each posterior without a sampler.

Let each group have n pupils, and let d be the difference between the two averages and m the average of the two. S is the
sum of squared deviations of all scores from the average of their own group. Given the noise standard deviation s, these
three are independent:

```text
d ~ Normal(gain, s √(2/n))      m ~ Normal(center, s / √(2n))      S / s² ~ chi-squared with 2n − 2 degrees of freedom
```

The priors are Normal(0, 5) for the gain, Normal(50, 20) for the center and half-normal with scale 20 for s. With the gain
and the center integrated out, s has this weight:

```text
w(s) = s^(2 − 2n) exp(−S / (2s²) − s² / 800) N(d; 0, 25 + 2s²/n) N(m; 50, 400 + s²/(2n))
```

N(x; a, v) is the normal density at x with mean a and variance v. Given s, the gain is normal with mean k d and variance
2k s²/n, where k = 25 / (25 + 2s²/n). The test adds up the weights at 300 values of s from 3 to 32.9.

The probability of a gain and the ends of the interval from a fit have random errors, so a fit can meet a goal that the
exact posterior just misses. For each study, the test works out the chance that a fit with 1,000 independent draws would
meet the goal. The fits have more effective draws than that. The number of studies that meet the goal then has a mean and
a variance, which are sums over the studies. The limit is 4.5 standard deviations and half a study. For the last goal the
test multiplies two chances, as if the two errors were independent.

The fourth plan draws from the earlier fit, which the test does not repeat. There it checks only that the shares agree
with each other. The mean and standard deviation of the gain in the earlier fit may differ from the exact values by a
quarter of a standard deviation, and by rounding.

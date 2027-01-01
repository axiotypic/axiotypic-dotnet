# Trial of opt-in Laplace predictions

**Recommendation for [#591](https://github.com/axiotypic/axiotypic-dotnet/issues/591): stop.** The approximation was
fast. When its checks were quiet, its means and 90% intervals for a logistic regression were accurate on average over a
batch of 512 new rows. One row could still be off by more than the limit. The maintainer has decided that users do not
need fast answers for single rows. The approximation did not give accurate tail probabilities or handle a grouped model,
and joint draws do not repair it. Keep using NUTS.

- **Speed.** The target was three times as fast as NUTS through the mean probabilities. With the checks included, the
  median speedup was 9.7 to 79.5 across nine cases. No single pair of runs was below 4.2.
- **Means and 90% intervals.** Each set holds 512 rows, and the limits apply to the set as a whole. 136 of 348 sets met
  both. The checks gave no warning on 90 sets, and 89 of those met both limits. The other had a mean gap of 0.202
  percentage points against a limit of 0.2.
- **Single rows.** Of those 89 sets, 59 held at least one row whose mean was off by 0.2 points or more. The largest such
  gap was 0.47 points. The trial did not test the warnings on one row at a time, so it does not show that a quiet check
  makes a single answer accurate.
- **Tails.** No set met both tail limits. The checks were quiet on 43 of the 281 sets that missed the limit at 5%.
- **Failures.** All 165 fits succeeded at the first attempt, including the inaccurate ones. A successful fit is no
  evidence of accuracy.

## Try it

The [example](Example.cs) builds one model, compiles it once and gives it to both methods.

```shell
dotnet run --file docs/bayesian-laplace/Example.cs -c Release --
```

[LaplaceFit.cs](LaplaceFit.cs) holds the method. It is trial code and part of no package. `TryFit` always returns a
report of each search. It returns a fit only if every step succeeds, and only a fit can draw or predict. The draws have
no chains, so they offer no R-hat, effective sample size or divergences. Every summary carries the label "Laplace, local
approximation".

| Report | Cause |
| --- | --- |
| `Optimization` | A search stopped before the gradient was small, or too far from the peak for the width of the Gaussian |
| `Curvature` | The second derivatives are not finite, change with the step, are asymmetric or do not describe a peak |
| `ConflictingModes` | Two searches ended more than 0.01 fitted standard deviations apart |

The fit measures the curvature twice with different steps. That takes four gradients per coordinate, where the [earlier
benchmark](README.md#checks-and-reproduction) took two. Nothing retries, adds jitter or switches to NUTS.

**Units can prevent a fit.** Put the predictors on similar scales first. The first curvature step has a fixed size,
which is too wide for a coefficient with a very small standard deviation. One of
[the tests](../../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/LaplaceTrialTests.cs) uses the same ten rows in
three sets of units and changes the prior to match, so the posterior is the same. The fit succeeded in the original
units. It failed with the predictor multiplied by 10,000, and again with it divided by a million.

## What the warnings say

- **Skew check.** It uses the lopsidedness of the log target near its peak to estimate how far each mean probability is
  off. It warns at 0.2 percentage points or more.
- **Paired tail check.** It compares the log target with the fitted Gaussian on both sides of the peak. It
  averages the two log differences at three standard deviations and warns if the size reaches log(1.25). It also warns
  if the slope away from the peak rises by more than 1e-6 between three and eight standard deviations. A rise can mean
  another peak or a heavy tail.

Each check shows its value, its threshold and the prediction or direction with the largest effect. This is the output of
the example for three new people:

```text
quiet   Skew, mean absolute shift in probability: 0.0003409, threshold 0.002, largest for prediction 2 at +0.052 points
quiet   Paired tails, average log departure at 3 SD: 0.006947, threshold 0.2231, fitted direction 2 of 3, mostly beta[1]
quiet   Paired tails, rise in outward slope from 3 to 8 SD: -4.061, threshold 1E-06, fitted direction 3 of 3, mostly beta[2]
```

**When to check with NUTS.** Do so after any warning, and before a decision that depends on a tail, a rare event or a
group with little data. The checks need no draws from NUTS, no outcomes and no saved scores.

**When to use dispersed starts.** With normal priors a logistic regression has one peak, because its log target is
strictly concave. More starts add nothing there. Use them for Student t priors, grouped models, mixtures and custom log
factors. Across all 165 fits, four extra starts always reached the same peak. They multiplied the search evaluations by
about four to seven.

Dispersed starts can also miss a peak. Put 5% of the mass in a normal at 5 with standard deviation 0.1, beside a
standard normal. A search from 4.9 found the narrow peak. One from 5.05 jumped over it on the first step and ended at
the main peak.

## Limits set before the comparison

[Trial.cs](Trial.cs) held these limits in a commit made before the first comparison. The first two come from the
[earlier benchmark](README.md#what-counted-as-useful) and the third from the [tail
checks](tails.md#exact-tail-probabilities).

- **Mean.** The mean absolute gap in predicted probability, averaged over the rows, is below 0.2 percentage points.
- **Interval.** The 95th percentile over rows and ends of the absolute gaps in 90% intervals is below 1 point.
- **Tails.** Take the points that should have 5% and 1% of the probability beyond them. The mass that the reference puts
  there differs by less than a fifth, which is 1 point at 5% and 0.2 points at 1%. The regressions use the 95th
  percentile over rows and sides.

## Exact answers

These 59 cases have exact means, quantiles and tail masses. A case is wrong if it misses a limit for the mean or the
interval, or for the tails. Each pair gives **wrong cases caught / false alarms**.

| Cases | Wrong | Right | Skew | Paired tails | Either |
| --- | ---: | ---: | ---: | ---: | ---: |
| Symmetric probability | 5 | 5 | 0 / 0 | 5 / 0 | 5 / 0 |
| Probability after `k` hits in `n` tosses | 11 | 2 | 6 / 0 | 5 / 0 | 7 / 0 |
| Standard normal | 0 | 1 | 0 / 0 | 0 / 0 | 0 / 0 |
| Extra mass on both sides, one or six dimensions | 12 | 12 | 0 / 0 | 8 / 6 | 8 / 6 |
| Extra mass on one side | 6 | 0 | 0 / 0 | 4 / 0 | 4 / 0 |
| Narrow peaks | 5 | 0 | 0 / 0 | 2 / 0 | 2 / 0 |
| **All** | **39** | **20** | **6 / 0** | **24 / 6** | **26 / 6** |

- **The checks do different work.** A symmetric probability has zero skew, and only the paired check caught it. The
  paired check missed one hit in nine tosses and five in 50, where the skew check caught an error in the mean.
- **The direction matters.** In six dimensions the extra mass lies along the diagonal. Probes along the fitted
  directions alone missed all six wrong cases. Adding the direction of the prediction caught four. All six false alarms
  had 0.1% of the mass in the extra components.
- **Thirteen wrong cases gave no warning.** Nine have a separate peak that every probe misses. The other four are
  probabilities with mild skew, such as 60 hits in 90 tosses. Their means and intervals met the limits, and only the
  tails did not.

## Regressions

The [earlier cases](stress.md) use six coefficients and 512 training rows, or 11 and 4,096. Repeat them with five
training sets each, one for the largest size, and four priors on every coefficient. Those are normal with standard
deviation 0.5, 2 and 10, and Student t with three degrees of freedom and scale 2.5. Add four cases with 2,048 rows and
the original prior of standard deviation 2.

Predict 512 rows like the training data. Then multiply every predictor by three to reach beyond it. For the correlated
predictors, also predict rows where the two are independent. The references are 64,000 NUTS draws for each fit.

| Case | Rows | Like the training data | Beyond it | Correlation removed |
| --- | ---: | ---: | ---: | ---: |
| Original | 512 | 16/20 | 0/20 | |
| Intercept −1 | 512 | 2/20 | 2/20 | |
| Correlation 0.99 | 512 | 20/20 | 3/20 | 12/20 |
| Intercept −3, 21–36 events | 512 | 0/20 | 0/20 | |
| Intercept −5, 2–8 events | 512 | 0/20 | 0/20 | |
| Class overlap, 8 of 256 | 512 | 0/20 | 20/20 | |
| Class overlap, 1 of 256 | 512 | 0/20 | 18/20 | |
| Original | 2,048 | 5/5 | 5/5 | |
| Intercept −1 | 2,048 | 5/5 | 5/5 | |
| Intercept −3, 89–125 events | 2,048 | 5/5 | 5/5 | |
| Intercept −5, 14–19 events | 2,048 | 5/5 | 0/5 | |
| Original, 11 coefficients | 4,096 | 4/4 | 4/4 | |

The counts are sets that met the limits for both the mean and the interval. The [scores](trial-scores.csv) hold every
set.

- **Data matters more than the prior.** On rows like the training data, the largest mean gap in the original case was
  0.18 to 0.21 points across the four priors. Four times the rows cut it to 0.05. The prior mattered most with few
  events. At intercept −5 the largest gap was 0.39 points with the tightest prior and 1.05 with the widest.
- **Reaching beyond the data costs accuracy.** The largest gap was at intercept −5, with 3.4 points for the mean and 37
  for the interval.
- **Two rows of the table flatter the method.** With overlapping classes, the rows beyond the data have probabilities
  near 0 or 1. Their gaps are small in points. The tails were still wrong, by up to 35 points at the 5% level.

### Did the warnings help?

| Failure | Wrong | Right | Skew | Paired tails | Either |
| --- | ---: | ---: | ---: | ---: | ---: |
| Mean or interval | 212 | 136 | 209 / 8 | 96 / 39 | 211 / 47 |
| 5% tail alone | 281 | 67 | 197 / 20 | 135 / 0 | 238 / 20 |
| Either tail | 348 | 0 | 217 / 0 | 135 / 0 | 258 / 0 |

- **The skew check does most of the work.** It missed three failures of the mean. The paired check caught two of them,
  which were nearly separated classes predicted beyond the data. That was all it added, at the cost of 39 more false
  alarms. Of those, 34 were in the two flattering rows and five at intercept −5 with 2,048 rows. The tails were wrong in
  all 39.
- **Its success is partly built in.** The check estimates the gap in the mean, and its threshold equals the limit. The
  median ratio of the estimate to the gap was 0.99 on rows like the training data. Every interval failure here came with
  a failure of the mean, so these data cannot show whether the checks find an interval that fails alone.
- **Quiet checks say little about tails.** Among the 90 sets without a warning, the mass beyond a 5% point was off by up
  to 4.4 points. The check measures a shift in probability. A shift can be small in points and still be large relative
  to a narrow interval.

The eight observed groups failed every limit, with a mean gap of 4.8 points. Both checks warned.

**How firm are these labels?** The reference is a sample. For the mean, 57 sets lie within 0.02 points of the limit. On
the original data at seed 3 the gap was 0.208 points here and 0.199 by [numerical integration](quadrature.csv), which
changes the label. For the 1% tail, 41 sets are between 0.2 and 0.3 points, and sampling error alone could put some of
them over the limit. At 5% the errors are much larger than that. The sets also share seeds and predictors, so 348 sets
are far fewer than 348 independent tests.

## Time

Times are medians in milliseconds over 16 pairs, eight seeds in each of two processes. They include the search, both
curvature passes and all the checks. The draws columns use 2,000 joint draws for both methods and the same code to
predict 512 rows. The integrated column gives the same means and intervals [without draws](#do-users-need-joint-draws).

| Case | NUTS, means | Laplace draws, means | Speedup | Speedup with intervals | Integrated, both | Speedup, both |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 4,096 rows | 1,235.8 | 36.7 | 33.8× | 13.0× | 18.2 | 72× |
| Original | 142.5 | 14.6 | 9.7× | 2.6× | 1.7 | 119× |
| Intercept −1 | 141.3 | 13.1 | 10.5× | 2.7× | 1.7 | 118× |
| Correlation 0.99 | 718.9 | 13.6 | 48.6× | 9.7× | 1.9 | 393× |
| Intercept −3 | 166.5 | 12.7 | 13.3× | 2.9× | 1.6 | 141× |
| Intercept −5 | 176.8 | 13.0 | 13.5× | 3.1× | 1.7 | 142× |
| Overlap, 8 of 256 | 148.7 | 12.3 | 12.0× | 2.8× | 1.6 | 135× |
| Overlap, 1 of 256 | 206.3 | 12.4 | 16.6× | 3.5× | 1.7 | 164× |
| Eight groups | 149.7 | 1.8 | 79.5× | 50.0× | | |

The checks took about 10 ms for 4,096 rows and less than 1 ms for 512. Each speedup is the median of the paired ratios.
The [times](trial-times.csv) and gaps for each run are in the CSV. With 2,000 draws, Laplace met the limits for the mean
and the interval on all eight seeds with 4,096 rows and with correlated predictors. It met them on five seeds for the
original case, on two at intercept −1 and on none in the other five.

## Do users need joint draws?

It depends on the question.

- **Each row by itself.** No draws are needed. On the log odds scale each row has a normal distribution under the fit.
  The interval ends follow directly, and a sum over 65 or more points gives the mean. This was faster than drawing and
  has no simulation error.
- **Comparing two rows.** The chance that one row has a higher probability than another depends on one difference of log
  odds. That has a normal distribution too, so it needs no draws.
- **The mean of an average.** The average probability over a population needs no draws for its mean. That is the average
  of the means for each row. For 4,096 training rows this gave 55.589%, against 55.587% from joint Laplace draws and
  55.598% from NUTS.
- **The interval for an average.** This does need joint draws, because it depends on how the rows vary together. For
  4,096 training rows the 90% interval was 54.4–56.8% from both NUTS and joint Laplace draws. Averaging the ends of the
  separate intervals gave 51.8–59.4%.

Joint draws do not repair the approximation. With 27 events the interval for the average was 4.0–7.3% from Laplace and
3.7–6.7% from NUTS. The [answers](trial-joint.csv) cover four cases.

## Why stop

The trial left one question open, whether users want fast answers for single rows. They do not. That removes the main
reason to go on, and the trial did not show that single answers are accurate. The other uses fail on accuracy or cost
more.

- **Joint draws.** They need new types and a new file format, set out in the [earlier
  proposal](../bayesian-laplace.md#keeping-approximate-draws-distinct). They also carry the errors of the approximation.
  [Weights](reweight.md) can remove some of those errors.
- **Tail probabilities.** No set of predictions met both limits, and quiet checks did not mean accurate tails.
- **Grouped models.** The one tested here failed every limit.

If a need for fast single-row answers appears later, first score each row with its own warnings. Then test the 0.2-point
rule on real data. All the data here are simulated, with predictors on similar scales. A warning about tails would need
a better check and new data.

## Reproduction

Run from the repository root. The accuracy command samples every NUTS reference and took about 11 minutes. It writes
references that the timing command reads, so sampling them never overlaps with a timed run.

```shell
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- trial exact
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- trial accuracy
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- trial starts
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- trial joint
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- trial times
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- trial audit
```

The first two, `joint` and `times` print [exact cases](trial-exact.csv), [scores](trial-scores.csv), [joint
answers](trial-joint.csv) and [times](trial-times.csv). Add a `process` column to the times from each of two runs. The
last command reads those files and prints the counts and medians behind this page. The CSVs store probabilities on the
0–1 scale.

- **Machine.** Linux x64 with four logical processors of an Intel Xeon at 2.1 GHz, .NET SDK 11.0.101 and the Release JIT
  defaults. The library sources were at `19b100aa`. Nothing else ran during the timing. The earlier page used a faster
  machine with 16 logical processors, so compare ratios within a page only.
- **NUTS.** The references use four chains with 1,000 warmup and 16,000 retained draws each, seed 20261227 and target
  acceptance 0.8. The groups use 0.99. A reference with a divergence or a failed check would be repeated at a higher
  target, and none was. The largest rank-normalized R-hat was below 1.001 and the smallest bulk and tail effective
  sample sizes were above 14,000 and 19,000. The timed runs use 500 warmup and 500 retained draws in each of four
  chains.
- **Requested direction.** For the paired check, request the new row with the largest standard deviation on the log odds
  scale. Finding it takes no gradients.
- **Agreement with earlier code.** On the 36 datasets shared with the [first diagnostic comparison](screen.csv), the
  skew values agreed within four parts in a million.

[The tests](../../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/LaplaceTrialTests.cs) check the fit against the
exact Gaussian posterior, the transforms, each failure report and the warnings. They sample nothing with NUTS.

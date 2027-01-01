# Does reweighting repair the Laplace draws?

**It repairs most means and 90% intervals, but not small tail probabilities. The
[recommendation](../bayesian-laplace.md) stays: keep NUTS.** Weighted draws met the limits for the mean and the interval
on 333 of 348 sets of predictions, where the plain approximation met them on 132. With very rare events or nearly
separated classes they missed the 1% tail on 19 of 20 sets, even with 16 times as many draws as NUTS. NUTS met it on all
20. The check of the weights gave no warning there.

## What reweighting does

The [trial](trial.md) draws from a normal distribution, the Gaussian, that has the peak and the curvature of the
posterior. Away from the peak the two differ. For each draw `u` the model gives its log density `ℓ(u)`, and the
Gaussian's log density `g(u)` is known. Give the draw a weight in proportion to `exp(ℓ(u) − g(u))`. A draw then counts
for more where the Gaussian puts too little probability, and for less where it puts too much.

- **It costs one evaluation of the model per draw.** The plain approximation needs none after the fit.
- **It wastes draws.** If a few draws have most of the weight, the rest add little. The effective number of draws,
  `1/Σw²` for weights that sum to one, says how many equal draws would do as well for a mean.
- **It cannot add what is missing.** A region that no draw reached has no draw to weight.

The largest weights are the least certain. Replace them with the quantiles of a Pareto distribution fitted to them. This
is [Pareto smoothing](https://jmlr.org/papers/v25/19-556.html), which the library already uses for its own weights. The
shape of that distribution, `k`, grows as fewer draws dominate. The usual advice is to distrust the result from about
0.7.

An [earlier comparison](screen.md#comparison-on-the-existing-fits) used such weights as a warning. It measured how far
they move a prediction. It did not test the weighted predictions as answers, which is the subject here.

## Rules set before the comparison

[Reweight.cs](Reweight.cs) held these rules before the first run. The limits are [those of the
trial](trial.md#limits-set-before-the-comparison): the mean, the 90% interval, and the mass in the 5% and 1% tails.
Reweighting is worth another look if both rules hold.

| Rule | Result |
| --- | --- |
| With 64,000 draws, at least 95% of the sets without a warning meet all four limits. | **Not met.** 227 of 322 did, or 70%. |
| With 2,000 draws, the median speedup over NUTS through the mean probabilities is at least 3 in every timed case. | **Met.** The smallest was 4.9. |

## Accuracy

The models, the predictions and the references are those of [the trial](trial.md#regressions). Each entry counts the
sets that met the limit, out of 348 from 164 regressions. The last row is a separate NUTS run of the length that the
trial timed.

| Method | Mean and interval | 5% tail | 1% tail | All four |
| --- | ---: | ---: | ---: | ---: |
| Plain approximation, no draw noise | 132 | 65 | 4 | 4 |
| 2,000 weighted draws | 240 | 64 | 0 | 0 |
| 64,000 weighted draws | 333 | 295 | 227 | 227 |
| 2,000 NUTS draws | 242 | 107 | 0 | 0 |

- **Means and intervals.** On rows like the training data, weighted draws met both limits on all 164 sets, with 2,000
  draws as with 64,000. The 15 sets that failed with 64,000 draws all come from the case with two to eight events,
  predicted beyond the data.
- **At equal draws, weighting was about as good as NUTS on these limits.** It met them on 240 sets and NUTS on 242. Its
  median gap in the mean was still about twice as large.
- **2,000 draws cannot settle a 1% tail.** The standard error is 0.22 points even for equal weights, and the limit is
  0.2. No method met it.

The trial's model with eight groups is not in the table. Of 2,000 draws, the weights left 10 effective ones. The mean
gap was 2.2 points and `k` was 1.09, so the check warned. With 64,000 draws the gap was 3.8 points.

### Do more draws help?

The rule on accuracy assumed that 64,000 draws leave little noise. Too many sets missed the 1% limit to take that for
granted. This follow-up was designed after that result, and no rule depends on it. It takes the four hardest cases with
the original prior, five datasets each, and two sets of predictions for each dataset.

| Case | 64,000 weighted | 1,024,000 weighted | 64,000 from NUTS |
| --- | ---: | ---: | ---: |
| Intercept −3, 21–36 events | 5/10 | 10/10 | 10/10 |
| Class overlap, 8 of 256 | 0/10 | 10/10 | 10/10 |
| Intercept −5, 2–8 events | 0/10 | 1/10 | 10/10 |
| Class overlap, 1 of 256 | 0/10 | 0/10 | 10/10 |

The counts are sets that met all four limits. In the first two cases all 20 sets met the limits with the larger number.
That is consistent with noise from the draws, but it does not prove it. Weighted answers also have a bias that shrinks
as draws are added, and each number of draws used one seed. Repeated seeds for the same fit could separate the two. In
the last two cases, 16 times as many draws as NUTS met the 5% limit on 17 of 20 sets and the 1% limit on one. The
effective number was 15,661 to 168,867 of 1,024,000. The largest gap in the 1% tail fell from 1.60 to 0.77 points, still
almost four times the limit. The likely reason is skew. With few events the posterior reaches further than the Gaussian
on one side, so the draws that matter most are the ones it rarely makes.

## Does the check of the weights warn?

Not reliably. It never warned about a set that met all four limits, but it caught only 26 of the 121 that did not. In
the last two cases above `k` was 0.54 to 0.67, so nothing warned.

| Failure, with 64,000 draws | Wrong | Right | Caught | False alarms |
| --- | ---: | ---: | ---: | ---: |
| Mean or interval | 15 | 333 | 3 | 23 |
| Any of the four | 121 | 227 | 26 | 0 |

The [exact cases](trial.md#exact-answers) give the same picture. Of 59 cases, 26 were still wrong with 64,000 draws,
down from 39 for the plain approximation. The check caught 12 and raised seven false alarms. All but three of the wrong
ones have a second peak. If that peak is far away, no draw comes near it. The weights are then equal, which looks like a
perfect fit.

## More unknowns

Each regression here has six or 11 coefficients. To see the effect of size alone, take several separate probabilities
that each have the same data. The exact answer for each one never changes. The table gives the effective number of
64,000 draws.

| Unknowns | 30 hits in 2,000 | 6 hits in 9 | No hits in 9 |
| ---: | ---: | ---: | ---: |
| 1 | 63,062 | 62,142 | 21,097 |
| 10 | 55,310 | 42,182 | 758 |
| 50 | 29,913 | 10,937 | 12 |
| 100 | 15,302 | 2,095 | 9 |

Each unknown adds its own error to the weight, so the loss compounds. With 100 unknowns and six hits in nine, the mean
gap was 0.26 points, above the limit of 0.2, and `k` was 0.67 with no warning. A model with many groups has this many
unknowns.

## Time

Times are medians in milliseconds over 16 pairs, as in [the trial](trial.md#time). They include the search, the
curvature, the weights and 512 predictions from 2,000 draws. NUTS runs its four chains at once, so the weights may use
four workers too. For the model with groups, both methods predict the eight observed groups.

| Case | NUTS, means | Weighted, means | Speedup | Speedup with intervals | Speedup with one worker, means |
| --- | ---: | ---: | ---: | ---: | ---: |
| 4,096 rows | 907.1 | 98.3 | 9.4× | 6.3× | 4.2× |
| Original | 110.4 | 21.3 | 5.1× | 2.1× | 3.3× |
| Intercept −1 | 106.9 | 21.2 | 4.9× | 2.0× | 3.2× |
| Correlation 0.99 | 515.3 | 21.8 | 23.9× | 7.2× | 14.0× |
| Intercept −3 | 121.7 | 20.6 | 5.8× | 2.3× | 4.0× |
| Intercept −5 | 135.7 | 21.1 | 6.6× | 2.4× | 4.3× |
| Overlap, 8 of 256 | 114.3 | 21.5 | 5.2× | 2.1× | 3.4× |
| Overlap, 1 of 256 | 156.3 | 21.5 | 7.0× | 2.6× | 4.9× |
| Eight groups | 65.9 | 2.3 | 25.5× | 18.7× | 19.2× |

The last row is fast and wrong. All 16 weighted runs of that model missed the limits for the mean and the interval. NUTS
missed them in eight of its 16, by less. Its largest mean gap was 0.28 points, and the smallest weighted one was 2.7.

## What this changes

- **The reasons to stop still hold.** The trial stopped because the approximation gave poor tails and failed on groups,
  and because users do not need fast answers for single rows. Weighting repairs neither the 1% tail with few events nor
  the groups.
- **If a need for fast means and intervals appears, start here.** Weighted draws did better than the plain
  approximation, and they give joint draws, which an interval for an average needs.
- **A wider proposal is untested.** Draws from a Student t distribution reach the tails more often. That might help with
  rare events. It is unlikely to remove the loss with more unknowns, because each one still adds its own error.

All the data are simulated, and the sets share seeds and predictors. 348 sets are far fewer than 348 independent tests.

## Reproduction

Run from the repository root. The accuracy command and the follow-up took about 20 minutes each. The timing command
reads references that the accuracy command writes.

```shell
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- reweight exact
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- reweight sizes
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- reweight accuracy
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- reweight more
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- reweight times
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- reweight audit
```

The first five print [exact cases](reweight-exact.csv), [sizes](reweight-sizes.csv), [scores](reweight-scores.csv), the
[follow-up](reweight-more.csv) and [times](reweight-times.csv). Add a `process` column to the times from each of two
runs. The last command reads those files and prints the counts and medians behind this page. The CSVs store
probabilities on the 0–1 scale.

- **Machine.** Linux x64 with four logical processors of an Intel Xeon at 2.3 GHz, .NET SDK 11.0.101 and the Release JIT
  defaults. The library sources were at `d4fb5843`. Nothing else ran during the timing.
- **Agreement with the trial.** The library has changed since the trial, and NUTS now draws other references with the
  same seed. The plain approximation met the limits for the mean and the interval on 132 sets here and on 136 there. The
  trial's own code gives the new numbers too.
- **Fixes after the first run.** The first version of the check warned about distant peaks by accident, because it
  fitted a tail to rounding errors. If all the ratios agree to one part in a billion, the weights are now equal and
  nothing warns. A review then found two more faults. A quantile could be a draw without weight, or one draw too high.
  Draws with equal ratios could get different weights. All the numbers here come from after the fixes. They changed some
  exact cases, but no count on this page. The regression scores stayed the same.
- **Other processors.** Sums round differently on processors with other vector instructions. With some of those switched
  off, at most two of the 118 rows of the exact cases change. Both have a distant peak, both warn either way, and
  neither changes whether a limit is met.

[The tests](../../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/LaplaceTrialTests.cs) compare the weights with those
of the library and with exact answers. They sample nothing with NUTS.

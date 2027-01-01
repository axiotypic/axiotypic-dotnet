# Trial of an embedded Laplace approximation

The recommendation is to [stop](../bayesian-embedded-laplace.md). The embedded method missed the speed limit on all 12
models. It was accurate for curves, where a faster method exists. It was wrong for small groups, where it gained the
most speed.

## The method

A model has a few settings, such as the length scale of a curve, and many hidden values, such as its heights. NUTS
samples only the settings. At each position, the method does three things:

1. It searches for the most probable hidden values by Newton's method, from zero.
2. It fits a normal distribution there, with the same curvature as the true density.
3. It uses that distribution to average the hidden values out, which gives a log density for the settings alone.

After the fit, it draws the hidden values from the normal distribution at each draw of the settings. If a search finds
no most probable values, NUTS rejects that position, and a counter records it.

[EmbeddedLaplace.cs](EmbeddedLaplace.cs) holds the method, [HiddenPrior.cs](HiddenPrior.cs) the priors and
[RowLikelihood.cs](RowLikelihood.cs) the likelihoods. They use `Functions.Custom` and `AddLogDensity`, so the library
did not change.

## The models

| Name | Data | Hidden values |
| --- | --- | --- |
| `normal-20` | Simulated values with normal errors | A curve at 20 points |
| `poisson-20`, `poisson-100`, `poisson-300` | Simulated Poisson counts | A curve at 20, 100 and 300 points |
| `negative-binomial-100` | Simulated negative binomial counts | A curve at 100 points |
| `groups-2`, `groups-5`, `groups-10`, `groups-30` | Simulated yes/no answers, 2 to 30 in each group | The log odds of 200 groups |
| `coal` | Real accidents in British coal mines, 1851 to 1961 | A curve over 111 years |
| `factory` | Real choices of 279 people, about four each | The log odds of each person |
| `faces` | Real answers of 35 people, 390 each | The log odds of each person |

[Cases.cs](Cases.cs) names the sources and sets the priors. Each model has up to five forms. All have the same settings:

- **Embedded.** The method of this trial.
- **Standard normal.** NUTS samples every hidden value, as a standard normal value that the model scales.
- **Group means.** NUTS samples the log odds of each group.
- **Waves.** `ApproximateGaussianProcess` replaces the curve with a weighted sum of waves, and NUTS samples the weights.
- **Exact.** `ObserveGaussianProcess` averages the curve out. This works only with normal errors.

## Speed

The table gives effective draws per second for the setting with the fewest, as the median of five seeds. The ratio
compares the embedded form with the fastest other form. The limit is 3.

| Model | Embedded | Standard normal | Group means | Waves | Exact | Ratio |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `normal-20` | 2,265 | 335 |  | 1,220 | 5,031 | 0.45 |
| `poisson-20` | 1,373 | 852 |  | 2,147 |  | 0.64 |
| `poisson-100` | 85.0 | 11.5 |  | 771 |  | 0.11 |
| `poisson-300` | 5.5 |  |  | 361 |  | 0.02 |
| `negative-binomial-100` | 120 | 22.9 |  | 921 |  | 0.13 |
| `groups-2` | 4,799 | 2,114 | 285 |  |  | 2.27 |
| `groups-5` | 4,203 | 1,915 | 1,114 |  |  | 2.19 |
| `groups-10` | 4,586 | 1,411 | 2,427 |  |  | 1.89 |
| `groups-30` | 3,556 | 457 | 5,991 |  |  | 0.59 |
| `coal` | 77.4 | 14.5 |  | 926 |  | 0.08 |
| `factory` | 467 | 391 | 46.1 |  |  | 1.20 |
| `faces` | 7,470 | 1,821 | 6,438 |  |  | 1.16 |

- **No model reached the limit.** Small groups came closest, and those fits take half a second.
- **More tuning would not rescue the larger curves.** To reach the limit, the embedded form would have to be 23 to 36
  times as fast with about 100 points, and 197 times with 300. Each search has to factor a matrix with a row for each
  point at least once. In a separate measurement, one factorization took about 0.13 ms at 100 points, 0.3 ms at 111 and
  1.4 ms at 300. One for each search would alone take between a thirteenth and an eighth of the sampling time. So faster
  code around the same factorization could make the fits at most about 13 times as fast.
- **The times come from one shared machine** with four x64 processors. They vary between seeds, so a ratio near 3 would
  have needed more runs. None was that close.

## Did the fits pass `CheckSampling`?

The table counts the fits that passed, out of five.

| Model | Embedded | Standard normal | Group means | Waves | Exact | Waves at 0.99 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `normal-20` | 5 | 1 |  | 0 | 5 | 5 |
| `poisson-20` | 5 | 0 |  | 0 |  | 4 |
| `poisson-100` | 5 | 2 |  | 1 |  | 5 |
| `poisson-300` | 5 |  |  | 1 |  | 5 |
| `negative-binomial-100` | 5 | 3 |  | 2 |  | 5 |
| `groups-2` | 5 | 5 | 0 |  |  |  |
| `groups-5` | 5 | 5 | 5 |  |  |  |
| `groups-10` | 5 | 5 | 5 |  |  |  |
| `groups-30` | 5 | 1 | 5 |  |  |  |
| `coal` | 5 | 3 |  | 2 |  | 5 |
| `factory` | 5 | 4 | 0 |  |  |  |
| `faces` | 5 | 4 | 5 |  |  |  |

Every wave fit that failed had divergences, which are steps where the sampler lost accuracy. The last column uses a
target acceptance of 0.99 instead of the default 0.9. The sampler then takes shorter steps, and the fits took about
twice as long.

By the rules below, no real model is slow or unreliable. On `coal`, the standard normal form took a median of 28 seconds
to reach 400 effective draws, and two of its five fits failed. On `factory`, four of five fits of the standard normal
form passed. On `faces`, all fits of the group means passed.

## Accuracy

Each gap is the posterior mean of the embedded form minus that of the reference, in posterior standard deviations of the
reference. The limit is 0.1. The ratio divides the two posterior standard deviations, and its limits are 0.9 and 1.1.
Each row shows the settings with the largest gap and the largest change, over all datasets of that model. The number
after ± is two simulation errors. For groups, the result counts the datasets.

The first runs of `groups-30` and `factory` were inconclusive, so the table shows runs with four times as many draws.

| Model | Setting | Largest gap in a mean | Setting | Largest change in an sd, as a ratio | Result |
| --- | --- | ---: | --- | ---: | --- |
| `normal-20` | `noise` | 0.022 ± 0.022 | `noise` | 1.03 | Met |
| `poisson-20` | `length` | 0.008 ± 0.021 | `beta` | 1.02 | Met |
| `poisson-100` | `length` | -0.007 ± 0.036 | `length` | 1.02 | Met |
| `poisson-300` | `beta` | -0.010 ± 0.062 | `beta` | 1.03 | Met |
| `negative-binomial-100` | `precision` | -0.016 ± 0.022 | `beta` | 1.03 | Met |
| `groups-2` | `sd` | -1.287 ± 0.022 | `beta` | 0.85 | missed 5 |
| `groups-5` | `sd` | -0.620 ± 0.021 | `sd` | 0.91 | missed 5 |
| `groups-10` | `sd` | -0.360 ± 0.023 | `sd` | 0.96 | missed 5 |
| `groups-30` | `sd` | -0.141 ± 0.013 | `sd` | 0.98 | missed 5 |
| `coal` | `sd` | 0.028 ± 0.029 | `length` | 1.03 | Met |
| `factory` | `sd` | -0.102 ± 0.017 | `sd` | 0.98 | Inconclusive |
| `faces` | `sd` | -0.017 ± 0.026 | `sd` | 1.01 | Met |

- **The errors have a cause.** With few yes/no answers, the density of a group's log odds is lopsided. A normal
  distribution at its peak misses the longer side. The estimate of the spread between groups is then too low. The
  [regression guide](../../site/guides/regression/mixed-models-of-counts.qmd#counts-with-few-observations-per-group)
  shows the same error for the same approximation.
- **`factory` lies on the limit.** Even the longer run cannot say on which side.
- **`CheckSampling` cannot see these errors.** Every embedded fit with two answers per group passed, with the wrong
  answer. That check asks whether the draws represent the density, and not whether the density is right.
- **The other forms agree with the reference.** The means of the waves were within 0.05 and those of the group means
  within 0.08, on every model and dataset. For the waves at 300 points, simulation error leaves the result inconclusive.

### Hidden values

The hidden values have no limit. For each one, the gap compares the embedded draws with those of the reference. The
table gives the median and the largest size over all hidden values and datasets, in posterior standard deviations.

| Model | Mean | 5% quantile | 95% quantile |
| --- | ---: | ---: | ---: |
| `normal-20` | 0.00, 0.01 | 0.01, 0.02 | 0.03, 0.06 |
| `poisson-20` | 0.06, 0.07 | 0.08, 0.11 | 0.10, 0.14 |
| `poisson-100` | 0.03, 0.05 | 0.02, 0.08 | 0.05, 0.08 |
| `poisson-300` | 0.02, 0.03 | 0.08, 0.12 | 0.01, 0.06 |
| `negative-binomial-100` | 0.01, 0.03 | 0.02, 0.05 | 0.08, 0.11 |
| `groups-2` | 0.40, 0.43 | 0.29, 0.89 | 0.29, 0.91 |
| `groups-5` | 0.21, 0.37 | 0.32, 0.74 | 0.34, 0.73 |
| `groups-10` | 0.17, 0.36 | 0.26, 0.72 | 0.24, 0.70 |
| `groups-30` | 0.11, 0.33 | 0.16, 0.62 | 0.17, 0.64 |
| `coal` | 0.04, 0.07 | 0.05, 0.13 | 0.05, 0.10 |
| `factory` | 0.03, 0.06 | 0.02, 0.11 | 0.07, 0.15 |
| `faces` | 0.05, 0.08 | 0.07, 0.13 | 0.09, 0.13 |

The gaps of the quantiles include more simulation error than those of the means. In `normal-20` the method is exact, so
its row shows how large that error is.

## Failed searches

| Model | Searches in five fits | Failed |
| --- | ---: | ---: |
| `normal-20` | 234,951 | 12 |
| `poisson-20` | 206,925 | 27 |
| `poisson-100` | 217,569 | 37 |
| `poisson-300` | 246,213 | 36 |
| `negative-binomial-100` | 223,529 | 20 |
| `groups-2` | 145,888 | 3 |
| `groups-5` | 140,450 | 25 |
| `groups-10` | 140,385 | 30 |
| `groups-30` | 140,251 | 43 |
| `coal` | 196,811 | 24 |
| `factory` | 287,746 | 23 |
| `faces` | 187,575 | 48 |

All of these failures came in warm-up. A failed search counts as a divergence, and no embedded fit had a divergence
after warm-up. In separate short runs of ten of the models, every failure was at an extreme position, with a prior
variance of 20 million or more. The derivative checks had no failures.

## Checks of the code

[EmbeddedLaplaceTests](../../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/EmbeddedLaplaceTests.cs) holds the tests.

- **Normal errors.** The log density matches `ObserveGaussianProcess` to a relative 1e-8 at 20 positions. The constants
  are the same too.
- **Derivatives.** `CheckDerivatives` passes for Poisson, negative binomial and binomial data. It also passes for all 12
  models through `Trial.cs check`.
- **Another program.** The log likelihood matches glmmTMB, which uses the same approximation, to 1e-6 for `factory` and
  `faces`.
- **Hidden values.** With normal errors, the draws have the known mean and covariance.

## Limits of the trial

- No correlated effects, such as a level and a slope for each group, and no beta-binomial counts.
- One simulated dataset for each curve, and one kind of covariance.
- At `poisson-300`, the standard normal form has one fit and not five. It took 63 minutes for 500 warm-up iterations and
  1,000 draws from each chain at a target acceptance of 0.99. That fit is also the reference. Other work ran on the
  machine for part of that time.

## The rules

We set these rules before the first comparison, except for two details of the accuracy rule. The two limits are those
that [issue 2130](https://github.com/axiotypic/axiotypic-dotnet/issues/2130) proposes. The rest fills in what the issue
leaves open.

- **Speed.** Take the setting with the fewest effective draws, by bulk effective sample size. Divide that number by the
  time to sample, plus the time to draw the hidden values. Take the median over five seeds at the default settings of
  the sampler. The embedded form must reach at least three times the value of the fastest alternative. An alternative
  counts even if some of its fits fail `CheckSampling`, and the report says so.
- **Accuracy.** Each posterior mean of a setting lies within 0.1 posterior standard deviations of a long run of NUTS on
  all the values, and each posterior standard deviation within 10%. For simulated groups, all five datasets of a size
  must meet both. The reference uses a target acceptance of 0.99, because the default of 0.9 gives divergences for some
  curves. The result is inconclusive if the reference fails `CheckSampling`, or if a gap is within two simulation errors
  of its limit. These two rules were added after the first timings and before any accuracy run.
- **A slow or unreliable model.** This applies to the real data. NUTS on all the values is slow if its faster form needs
  more than 60 seconds to reach 400 effective draws of every setting, which is the least that `CheckSampling` accepts
  from four chains. It is unreliable if at least three of five fits fail `CheckSampling` in each form.
- **Recommendation.** Add the method if a real model is slow or unreliable, and the embedded form meets both limits on
  it and on most of the other models. Narrow it if that holds for only one kind of model. Otherwise stop.

The hidden values have no limit. The report gives the gaps in their means and in their 5% and 95% quantiles.

## Run it again

```shell
dotnet run --file docs/bayesian-embedded-laplace/Trial.cs -c Release -- check
dotnet run --file docs/bayesian-embedded-laplace/Trial.cs -c Release -- times coal
dotnet run --file docs/bayesian-embedded-laplace/Trial.cs -c Release -- accuracy coal 1 5000
```

Run one command at a time, because each fit uses every processor. They print rows for [times.csv](times.csv),
[accuracy.csv](accuracy.csv) and [hidden.csv](hidden.csv), which hold all the results.

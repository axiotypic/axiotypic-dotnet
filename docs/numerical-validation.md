# Validating numerics and statistical models

This plan adds independent evidence that Numerics, Statistics, Regression and Bayesian give
correct results. It names the datasets and reference software to use, puts them in order and says when each part is
done. The [validation issue](https://github.com/axiotypic/axiotypic-dotnet/issues/37) shows which parts are done. A
[second round](#second-round) adds parts 6 to 10.

## What the tests cover today

| Area | Independent evidence | Gap |
| --- | --- | --- |
| Distributions, linear algebra, least squares | mpmath to 50 digits, NumPy, SciPy, all 11 NIST linear datasets | Ill-conditioned matrices with known factors |
| Nonlinear least squares | All 27 NIST datasets | None that needs work now |
| Descriptive statistics and tests | NumPy, SciPy, pandas, all 9 NIST univariate and all 11 analysis of variance datasets | None that needs work now |
| Root finding | SciPy and NumPy on 23 problems, and [199 published problems](#what-the-root-finding-check-does) with roots that mpmath confirms | None that needs work now |
| Optimizers, differential equations | SciPy on a few standard problems | [Published collections](#later-additions) of hard problems |
| Logistic and Poisson regression | R's `glm` on small synthetic examples and [six published datasets](../numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#published-datasets), which mpmath also fits | None that needs work now |
| Mixed models | `lme4`, `lmerTest` and `pbkrtest` on synthetic data, closed-form balanced designs, and real [Gaussian](../numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#gaussian-mixed-models), [binary](../numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#binary-mixed-models) and [count](../numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#poisson-mixed-models) data, each fitted with two engines. [Small-sample tests](#what-the-small-sample-check-does) also from MixedModelsSmallSample.jl | None that needs work now |
| Bayesian models and NUTS | Conjugate and Gaussian targets, finite differences, R and ArviZ values for diagnostics, [calibration](#what-the-committed-check-does) of a hierarchical model with Gaussian, binomial and Poisson data and of [three other kinds of data](#what-the-check-of-other-data-does), a negative binomial posterior from numerical integration, [nine published posteriors](#what-the-posterior-check-does), whose [gradients](#what-the-gradient-check-does) also match Stan's, [36 posteriors](#what-the-check-on-stans-densities-does) whose densities Stan calculates, [six NIST posteriors](#what-the-nist-posterior-check-does) | None that needs work now |

The [Numerics](../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/README.md) and
[Bayesian](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md) guides to reference values
list every Python generator. The largest gaps are in the models, so the work starts there.

## Results of a trial

A throwaway program ran the main candidates against the source in this repository. It is not part of the test suite.
The first step of each part below is to reproduce its result from committed scripts.

| Check | Result |
| --- | --- |
| Six logistic and Poisson fits to data from R's `datasets` and `MASS`, against `glm` | Coefficients agree to a relative 2e-14 |
| Rail, Orthodont, Machines, Oats and ergoStool by ML and REML, against `nlme` | Coefficients agree to 4e-14, variances to 8e-6 |
| Random-intercept logistic fit to `MASS::bacteria`, against a Laplace likelihood written directly in R | Coefficients and variance agree to 5e-8 |
| Eight Schools with 40,000 draws, against posteriordb | All ten posterior means within 0.9 combined Monte Carlo standard errors |
| Calibration of correlated varying intercepts and slopes | No systematic error found in 12,000 datasets, [with one parameter to watch](#calibration-of-the-slope-scale) |

`nlme` prints rounded variances, which limits that comparison.

### Calibration of the slope scale

Two smaller runs of 2,000 datasets and two larger runs of 4,000 ranked seven quantities: both population coefficients,
the residual scale, both group scales, the correlation and one group effect. Repeating the smaller runs with new
sampler seeds gave p = 0.001 for the slope scale in one of them. The first larger run gave p = 0.65 for that scale
using every tenth draw, and 0.014 using every thirtieth draw of the same chains.

The second larger run therefore fixed its rule in advance: new datasets, the slope scale, every thirtieth draw and a
threshold of 0.01. It gave p = 0.32. The ranks show no consistent shape across runs, so chance is the likely
explanation for the low values. About 2 in 100,000 transitions diverged.

The [committed check](#what-the-committed-check-does) includes this parameter. Its first long run, on 4,000 new
datasets, gave p = 0.91.

### The mean loses digits at large offsets

The trial also fitted a normal mean and standard deviation to 11 values near a large constant, as NIST's MCMC
datasets do. The posterior standard deviation is 0.034. Each chain started near the data, and the draws were correct at
every offset up to 1e13. Their plain mean was not, because `Stats.Mean` adds values without compensation, as
its documentation says. The rounding can go the same way at each step, so more draws can make the error larger.

`Summary()` therefore adds the average deviation from that mean in a second pass, for ordinary and weighted draws. A
later run of the same kind of fit compared the two:

| Offset | Draws | Error of the plain mean | Error of the corrected mean |
| --- | ---: | ---: | ---: |
| 1e8 | 40,000 | 1e-8 | 4e-9 |
| 1e12 | 20,000 | 0.006 | 8e-6 |
| 1e12 | 40,000 | 0.08 | 2e-5 |
| 1e13 | 20,000 | 0.18 | 4e-5 |
| 1e13 | 40,000 | 0.19 | 6e-4 |

The correction applies only when the mean is at least as large as the standard deviation. A smaller mean can come from
large draws that cancel, and then the deviations round more than the plain sum does.
[SummaryMeanTests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/SummaryMeanTests.cs) compares the mean with
exact fractions, from the smallest `double` to the largest.

What remains is the rounding of the result to `double`. Neighboring values are 0.0001 apart at 1e12 and 0.002 apart at
1e13, so a tolerance for the harder NIST datasets must allow for that spacing. `Stats.Mean` keeps its documented
order of addition and makes no second pass. `StandardDeviation` allows for the rounding of the mean itself.

The starting points matter. The trial also started every chain at zero, which is too far away at these offsets. The
posterior standard deviation then came out as 0.45 at 1e8 and 47,000 at 1e12. R-hat stayed near 1 in both runs, so it did
not reveal the failure. By default each chain starts at a random point within 2 of zero, which is just as far from
the data. Pass `initialPositions` near the data for these fits.

## Work in priority order

### 1. Simulation-based calibration

Draw parameters from the prior, simulate data, fit the model and rank each true value among the posterior draws.
Correct code gives uniform ranks ([Talts et al.](https://arxiv.org/abs/1804.06788),
[Modrák et al.](https://doi.org/10.1214/23-BA1404)). One check exercises the priors, Jacobians, likelihood and
sampler together and needs no external data.

It can miss a wrong gradient. The leapfrog steps [stay reversible and preserve volume](../proofs/README.md) whatever
gradient they use, if it depends only on the position. The log density decides which states to keep. So draws that
already follow the posterior still follow it after another transition. That does not mean that chains from elsewhere
reach the posterior. With a wrong gradient they can mix more slowly, or not at all, and the check fails only if they mix
too slowly for its length. In two trials, an error of 1 in one derivative passed with 500 datasets and took 12 times as
long, and an error of 100 failed with no divergences. Finite differences are the direct test of the gradients.

- Use varying intercepts and slopes under an LKJ prior, with Gaussian data and an unknown residual scale, then with
  binomial and Poisson data.
- Simulate parameters and data in the test, not with `SamplePrior`. Otherwise an error shared by the prior and the
  density would cancel.
- Give each dataset its own [Philox](../numerics/src/Axiotypic.Numerics/RandomNumbers/Philox.cs) stream. In the trial,
  `System.Random` with consecutive seeds failed the check for the population slope for both seed ranges tried.
  Philox streams with the same model and sampler seeds passed.
- Thin the draws before ranking, because uniform ranks assume independent draws. The slope scale had a median of 0.36
  effective draws per draw in the trial.
- Run a small fixed-seed version on pull requests and a larger one on a schedule. Two thousand datasets took about a
  minute on a desktop with 32 logical processors. Time the check on the CI runner before choosing its size.
- Fix the number of datasets, the seeds and the threshold in advance, and allow for the number of parameters tested.

**Done when** a deliberate error, such as an omitted Jacobian term, fails the check and the correct model passes.

#### What the committed check does

[CalibrationTests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/CalibrationTests.cs) fits varying intercepts and
slopes to Gaussian, binomial and Poisson data. Four groups of four rows leave the posterior wide, so an omitted Jacobian
moves it further. The four binomial rows of a group have 1, 8, 4 and 2 trials, and the Poisson rows have the same
numbers as exposures. They differ so that a density that reads the wrong row is wrong.

| Fitted model | Data | Datasets for each | Runs |
| --- | --- | ---: | --- |
| Correct | All three | 500 | In every test run |
| Correlation Jacobian omitted | Gaussian | 1,000 | In every test run |
| Jacobian of either group scale omitted | Gaussian | 500 | In every test run |
| Correct, with longer chains and a new seed each time | All three | 4,000 | Weekly |
| Correlation Jacobian omitted | Binomial, Poisson | 1,000 | Weekly |
| One added to each trial count or exposure | Binomial, Poisson | 500 | Weekly |
| Residual scale Jacobian omitted | Gaussian | 3,000 | Weekly |
| Data ignored | All three | 500 | Weekly |

- **Quantities.** It ranks the seven quantities of the trial and the log likelihood. Counts have no residual scale,
  which leaves seven. A model that ignores its data returns the prior, which is calibrated for every parameter. Only
  the log likelihood reveals that error.
- **Threshold.** A chi-squared test compares the counts of ranks in ten bins. The nominal level is 0.001 for each kind
  of data, shared between its quantities. A quantity fails if its p-value is below 0.000125 with Gaussian data, or
  0.000143 with counts. The true levels differ a little. The chi-squared distribution is an approximation: with 500
  datasets and uniform ranks, the exact chances are 0.000133 and 0.000153. Any correlation left between the draws
  after thinning also changes the ranks. With these three kinds of data and the
  [three others](#what-the-check-of-other-data-does), about 6 weekly runs in 1,000 should fail by chance.
- **Power for the priors.** Without the Jacobian of a group scale, the density has no finite integral. Chains drift
  until the scale rounds to zero, and the library stops with an error. An omitted correlation Jacobian fails the test
  of ranks. An omitted residual scale Jacobian is harder to see. 500 datasets missed it in all six trials, so only the
  weekly run can be relied on to find that error alone. All three scales share one method in the library, so an error
  there affects the group scales too and stops the run at once.
- **Power for the counts.** The binomial and Poisson models share their priors and group effects with the Gaussian one,
  so what they add is a test of the likelihood. Four errors were tried in a copy of the library: every trial counted as
  a failure, trial counts read from the next row, exposures ignored and half an event added to each count. The check
  with 500 datasets caught all four.
- **Constants.** It cannot see a missing factorial or binomial coefficient. Those terms depend only on the data, so they
  do not change the posterior.
  [BinomialGraphTests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/BinomialGraphTests.cs) and
  [PoissonGraphTests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/PoissonGraphTests.cs) compare them with hand
  calculations.
- **Seeds.** Every test run uses the same seed. The [weekly run](../.github/workflows/calibration.yml), which each
  release also makes, takes the number of the workflow run as its seed, so nobody chooses it. Each report gives the
  seed. If a fit stops with an error, the output also gives the number of the dataset.
- **Divergences.** About 1 in 1,000 retained transitions diverged in the first long run with Gaussian data, against 2
  in 100,000 in the trial. In a separate run they fell in 9% of the datasets, mostly those with a small residual
  scale. The first long runs with counts gave 8 in 10,000 for Poisson data and 5 in 100,000 for binomial data. The
  ranks show no effect.

If a check fails, repeat it with the same seed and look for the cause. Do not change the seed, the size or the
threshold to make it pass. To run the weekly checks yourself, which takes several minutes, use:

```sh
dotnet test --project bayesian/test/Axiotypic.Statistics.Bayesian.Tests -c Release --explicit only --output Detailed \
  --show-stdout All
```

To repeat a weekly run, set the environment variable `CALIBRATION_SEED` to the seed in its report.

### 2. Published posteriors

[posteriordb](https://github.com/stan-dev/posteriordb) stores data, Stan models and 10,000 reference draws for each
of its checked posteriors. Its summaries include Monte Carlo standard errors.

| Posterior | What it exercises |
| --- | --- |
| `eight_schools-eight_schools_noncentered` | A hierarchical scale with a half-Cauchy prior |
| `sblrc-blr` | Correlated regression coefficients |
| `kidiq-kidscore_momiq` | Gaussian regression on real data |
| `radon_mn-radon_pooled` | Gaussian regression with normal priors |
| `wells_data-wells_dist100_model`, `nes_logit_data-nes_logit_model` | Logistic regression with flat priors |

`Model.AddLogDensity` can express the priors that the library does not declare. Compare means and squared means using
the combined standard error of both runs.

**Done when** the six posteriors pass with fixed seeds, no divergences and thresholds chosen in advance.

#### What the posterior check does

[PublishedPosteriorTests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/PublishedPosteriorTests.cs) fits the six
posteriors above and the three of [part 8](#8-more-published-posteriors). On four processors they take about 2 minutes
20 seconds, and 7 to 8 minutes of processor time. So CI runs them on one of its five builds, Windows Arm64. The
[full checks](../.github/workflows/full.yml) run them on all five, one of which has no SIMD instructions, each night and
before a release.

- **Comparisons.** The nine posteriors have 47 parameters. Each has a mean and a mean square, which makes 94 comparisons.
- **Threshold.** The nominal chance that a correct sampler fails any of them is 0.001. An equal share for each, in two
  tails, gives a threshold of 4.40 combined standard errors. The test calculates it from the number of comparisons.
- **Chains.** Each fit has four chains of 20,000 draws after a warm-up of 1,000. The seed is the same in every run.
- **Mixing.** A fit must have no divergences and no trajectory that reaches the depth limit. Each quantity needs an
  R-hat of at most 1.01 and at least 8,000 effective draws. The reference has about 10,000. The depth limit is 12 for
  `gp_pois_regr-gp_pois_regr` and 10 for the others.
- **Step size.** The target acceptance is 0.99. At 0.95, which Stan used for Eight Schools, one of 30 trial runs had a
  divergence.
- **Power.** With 8,000 effective draws, the threshold is 0.07 posterior standard deviations. A second fit gives the
  scale of Eight Schools a half-Cauchy prior of 2.5 instead of 5 and must fail. In trials, the check also caught an
  omitted Jacobian for the residual scale of `sblrc-blr`. [Part 8](#what-the-three-new-posteriors-add) lists the errors
  tried on its models.
- **Limits.** Only Eight Schools and the two Gaussian processes test the priors closely. For Eight Schools, a half-Cauchy
  scale of 5.5 instead of 5 still passed. In the other six the data outweigh the priors. Two of those, the logistic
  regressions, have flat priors. In the other four, the check misses a prior scale that is wrong by 10%. It also misses
  an omitted Jacobian in `kidiq-kidscore_momiq` and `radon_mn-radon_pooled`. The [next check](#what-the-gradient-check-does)
  finds both kinds of error.

#### What the gradient check does

[PublishedGradientTests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/PublishedGradientTests.cs) compares the log
densities and gradients of the same nine models with Stan's at fixed points. It draws no samples, so its result has no
random noise, and it runs on every build. The [guide to the reference
values](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#gradients-from-stan) says how to
run Stan again.

- **Points.** Each model has five points near the posterior, and five random ones within 2 of zero in unconstrained
  coordinates. Near the posterior, each parameter that the model samples and the reference summarizes lies within one
  posterior standard deviation of its reference mean.
- **Standard normal parameters.** Eight Schools and the Gaussian process with Poisson data also sample values with
  standard normal priors, `theta_trans` and `f_tilde`. The references do not summarize them, so they lie within 1 of
  zero. The parameters calculated from them, `theta` and `f`, can lie far from their own means. For the Gaussian
  process, 54 of the 55 values of `f` at the first five points are more than one standard deviation away.
- **Limit.** At each point, the largest difference in any derivative may be 1e-8 of the largest derivative, or of 1 if
  that is larger. The [comparison with PyMC](../bayesian/benchmarks/PyMCComparison/README.md) uses the same limit. It was
  fixed before the first comparison.
- **Log densities.** Ours can differ from Stan's by a constant, such as the log 2 of a half-normal prior. The test
  compares the change from the first point to each of the others.
- **Result.** In the first run on Linux x64, eight models agreed to within 6e-14. The Gaussian process with Poisson data
  differed by up to 1.1e-9. Its covariance is close to singular near the posterior, with a condition number of up to 2e9,
  so both programs lose digits. A calculation at 60 digits put the error at up to 8e-10 for Stan and 4e-10 for us.
- **Deliberate errors.** Prior scales that are all 10% too large must fail at every point near the posterior, and so must
  an omitted Jacobian. The test tries both in `sblrc-blr`, `kidiq-kidscore_momiq` and `radon_mn-radon_pooled`. The
  smallest difference was 3.7e-7, which is 37 times the limit. At some of the random points, four of the six errors
  stayed within the limit, because the derivatives from the data are so large there.
- **What it leaves out.** It tests the density and not the sampler. It cannot see a constant that we leave out.

#### What the check on Stan's densities does

[StanPosteriorTests](../bayesian/test/Axiotypic.Statistics.Bayesian.Stan.Tests/StanPosteriorTests.cs) runs our sampler
on log densities and gradients that Stan calculates, through [BridgeStan](https://roualdes.us/bridgestan/latest/).
Nobody has to write each model again in C#, so the check covers many more posteriors. It needs a C++ compiler, so it is
skipped unless you [set it up](development.md#tests-that-need-bridgestan). A [workflow](../.github/workflows/stan.yml)
runs it each week.

- **Posteriors.** 36 of the 58 with reference draws in posteriordb. Only Eight Schools is also in the posterior check
  above. The [table of results](../bayesian/test/Axiotypic.Statistics.Bayesian.Stan.Tests/README.md) has each one, and
  the reason for each that is left out.
- **Rules.** The chains, the step size and the limits on mixing are those of the posterior check. The depth limit is 12,
  or 15 for `kilpisjarvi_mod-kilpisjarvi`. The 174 parameters make 348 comparisons. They share the same false alarm rate
  of 0.001, which gives a threshold of 4.68 combined standard errors.
- **Result.** The first comparison had 37 posteriors, and 36 passed. Their largest difference was 2.30. The other,
  `one_comp_mm_elim_abs-one_comp_mm_elim_abs`, agreed to within 2.43 but had 7,502 effective draws for one mean square
  where the rule asks for 8,000. The routine run now leaves it out.
- **Deliberate error.** An extra factor turns the prior of the scale of Eight Schools from a half-Cauchy of 5 into one
  of 2.5. It must fail, and was wrong by 32 standard errors. No other error was tried.
- **Power.** The threshold is 0.05 to 0.07 posterior standard deviations for a mean. A smaller error can pass. The check
  compares only the mean and the mean square of each parameter, so it can miss an error in the far tails or in how
  parameters vary together.
- **What it shows.** The sampler draws from the density it is given, for regressions, hidden Markov models, time series,
  a differential equation and a hierarchical model.
- **What it misses.** It does not test our own models, derivatives or transformations, because Stan supplies all three.
  The two checks above do. The reference draws come from Stan, which also uses NUTS, so a weakness of the method could
  affect both programs. The list leaves out posteriors that did not mix well in a trial, so it says nothing about those.
- **Time.** About 43 minutes on four processors, after about 3 minutes to compile the Stan programs the first time.

The [NUTS review](bayesian-nuts/README.md) checks a different risk. On Neal's funnel we know how often draws should
reach the narrow end and can compare two parameterizations against that exact probability.

### 3. The remaining NIST datasets

| Group | Datasets | Certified values | Compare with |
| --- | --- | --- | --- |
| [Univariate](https://www.itl.nist.gov/div898/strd/univ/homepage.html) | 9 | Mean, standard deviation, lag-1 autocorrelation | Descriptive statistics and `Signal.Autocorrelation` |
| [Analysis of variance](https://www.itl.nist.gov/div898/strd/anova/anova.html) | 11 | Sums of squares, F, R² and residual standard deviation | The overall F test of a Gaussian fit |
| [MCMC](https://www.itl.nist.gov/div898/strd/mcmc/mcmc.html) | 6 | Posterior means, standard deviations and quantiles | NUTS draws |

The harder sets share up to 14 leading digits, so rounding the data to `double` limits the digits any program can
recover. Report the number of correct digits and set the threshold for each dataset from that limit. Start the chains
for the MCMC datasets at the sample mean. The [default, within 2 of zero](#the-mean-loses-digits-at-large-offsets),
is too far away. Confirm the certified quantities on each dataset's own page. We checked one page in
each of the last two groups.

**Done when** `least_squares.py` or a sibling script writes the certified values, and all 26 datasets have a test.

#### What the NIST posterior check does

[NistMcmcTests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/NistMcmcTests.cs) fits the six MCMC datasets in
every test run. Each has 11 values with 9 to 14 constant leading digits.

- **Comparisons.** NIST certifies ten results for each dataset, which makes 60 comparisons.
- **Threshold.** The [guide to the reference values](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#nist-posteriors)
  explains how the digits to require follow from the rounding of the data and from Monte Carlo error. The mean of `mu` may
  differ by 0.0015 for the first four datasets and by 0.0034 for the last. The posterior standard deviation is 0.034.
- **What limits the digits.** Monte Carlo error decides the threshold for the first five datasets. In the last one,
  rounding adds as much again for the mean of `mu`, and half as much for the mean of `sigma`. The results for `sigma`
  must have one or two correct digits. To require more, the test would need more draws.
- **Chains.** Each fit has four chains of 20,000 draws after a warm-up of 1,000, and starts at the sample mean and
  standard deviation. The seeds are the same in every run.
- **Mixing.** A fit must have no divergences and no trajectory that reaches the depth limit. Each result needs an R-hat
  of at most 1.01 and at least 10,000 effective draws.
- **Power.** A second fit of the first dataset uses a flat prior on `sigma` and must fail. Without the correction of the
  [mean](#the-mean-loses-digits-at-large-offsets), the last three datasets fail.

### 4. Reproducible R and ArviZ fixtures

A constant that someone copied from R or ArviZ into a C# file is hard to check. Follow the Python pattern instead. The
[Regression guide](../numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#check-the-values)
shows how to check values from R.

- Write JSON from committed scripts and record package versions in it.
- Lock R packages with [renv](https://rstudio.github.io/renv/).
- Keep the .NET build and tests free of R and Python.

The ArviZ values follow this pattern. The Bayesian guide says how to
[check them](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#pareto-smoothing).

Do this before part 5, which adds the most R output.

**Done when** no expected value from R or ArviZ exists only as a constant in a test.

### 5. Real data for regression and mixed models

For regression without group effects, compare six logistic and Poisson fits with R's `glm`. The trial did not record
which datasets it used, so these are [six others](../numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#published-datasets),
typed from the original publications.

For mixed models, fit the same data with two engines. Agreement between separate implementations is stronger evidence
than another `lme4` fixture. Choose the data by the rules in [Where real data comes from](#where-real-data-comes-from).

| Response | Engines |
| --- | --- |
| Gaussian, nested or single groups | [`nlme`](https://cran.r-project.org/package=nlme) and [MixedModels.jl](https://juliastats.org/MixedModels.jl/stable/) |
| Gaussian, crossed groups or a variance of zero | `lme4` and MixedModels.jl |
| Binary and counts | [`glmmTMB`](https://glmmtmb.github.io/glmmTMB/) and MixedModels.jl |

`nlme` has no direct syntax for crossed groups. It estimates variances on a log scale, so it cannot return exactly zero.

Cover nested and crossed groups, unbalanced data, a variance of zero and binary responses with few rows per group.
For the last case also record an accurate integral, to show the size of the Laplace error that the
[guide to mixed models](../site/guides/regression/limits-of-mixed-models.qmd#estimation) warns about.

**Done when** the six regression fits agree with `glm`, and each mixed-model response family has at least two real
datasets whose fits agree with two engines.

### Later additions

| Area | Source |
| --- | --- |
| Optimizers | [Moré, Garbow and Hillstrom](https://doi.org/10.1145/355934.355936), and [Hock and Schittkowski](https://doi.org/10.1007/978-3-642-48320-2) problems with bounds only |
| Differential equations | The nonstiff problems of [Enright and Pryce](https://people.math.sc.edu/Burkardt/f77_src/toms648_nsd/toms648_nsd.html) |
| Linear algebra | Hilbert and graded matrices from mpmath, and small [SuiteSparse](https://sparse.tamu.edu/about) matrices |
| Random streams | [Random123 known-answer vectors](https://github.com/DEShawResearch/random123/blob/main/tests/kat_vectors) for Philox |
| Invariance | More cases for [part 9](#9-one-list-of-checks-for-every-regression-model), generated with [CsCheck](https://github.com/AnthonyLloyd/CsCheck) or [FsCheck](https://github.com/fscheck/FsCheck), and category coding |

More distribution tables and comparisons with Math.NET Numerics would add little to what the tests already cover.

## Second round

These parts follow a comparison with how SciPy, scikit-learn, Stan and R packages
test their own code. Part 6 comes first because no test compared fits to those kinds of data with a known answer.
Part 7 is next because, for unbalanced data, the small-sample tests rested on one group of related programs.

Throwaway programs tried parts 8, 9 and 10 against the source in this repository, and part of 7. They are not in the
repository. The first step of each of these parts is to reproduce its result from committed code.

| Part | Trial | Result |
| --- | --- | --- |
| 7 | One experiment of 50 rows, against the `lmerTest` and SAS results stored in the tests of the Julia package | Degrees of freedom agree with `lmerTest` to a relative 2e-10 for Kenward-Roger, and with SAS to 1.4e-7 for Satterthwaite. The trial did not run the package itself |
| 8 | Three posteriors with 60,000 draws each | All 42 comparisons within 1.9 combined standard errors |
| 9 | 28 checks on six small models | Largest relative difference 8e-10 |
| 10 | 199 problems with two solvers | All solved with an absolute tolerance of 1e-14 |

### 6. Calibration for more kinds of data

The tests compare the negative binomial, Student t and multivariate normal densities and their gradients with reference
values. That does not show that a fitted model is right. Extend the [calibration](#1-simulation-based-calibration) to all
three.

| Data | Estimate | Error that must fail |
| --- | --- | --- |
| Negative binomial counts | Mean and precision | Fit the counts as Poisson |
| Student t values | Location and scale, with the degrees of freedom fixed | Fit the values as normal |
| Multivariate normal rows | Means, standard deviations and correlation | Ignore the correlation |

- **Method.** Follow part 1. Simulate in the test, rank the log likelihood as well as the parameters, and fix the seeds
  and thresholds in advance.
- **Size.** Start with the present sizes, 500 datasets in every test run and 4,000 weekly. Time them on the CI runner
  first. The weekly job stops after 30 minutes.
- **Power.** If 500 datasets miss one of the errors, move that check to the weekly run.
- **False alarms.** Each kind of data has a 0.001 chance of failing when the code is correct. With six kinds, about 6
  weekly runs in 1,000 should fail by chance, instead of 3.
- **A fixed answer.** Calibration tests many fits together and gives no expected value for any one of them. A negative
  binomial model with only a mean and a precision has a posterior that numerical integration over two dimensions can give
  to many digits. Calculate its means and mean squares in Python, and compare them as in part 2.

**Done when** the correct models pass, each error in the table fails, and the integrated negative binomial posterior
agrees with the draws.

#### What the check of other data does

[CalibrationTests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/CalibrationTests.cs) also fits these three
models, which have no groups. Each dataset has 16 rows. The sizes, chains, threshold and seeds are those of
[part 1](#what-the-committed-check-does).

| Data | Model | Quantities |
| --- | --- | --- |
| Negative binomial | The log of the mean is a line, plus the log of an exposure that differs between rows. The precision is unknown | 4 |
| Student t | The location is a line and the scale is unknown. There are four degrees of freedom | 4 |
| Multivariate normal | Three columns with unknown means, standard deviations and correlations. Every second row lacks one or two values | 10 |

- **Independence.** The test has its own generators and densities. A negative binomial count is a Poisson count whose
  rate varies as a gamma value. The correlations are uniform draws. The test keeps each set of three with a probability
  equal to the determinant of its matrix, which gives the LKJ(2) prior.
- **Deliberate errors.** All three run with 500 datasets in every test run. A Poisson fit is too sure of the intercept.
  A normal fit overstates the scale. A fit that ignores the correlation is still right for each column alone, and the
  correlations keep their priors. So only the log likelihood reveals it, and the test requires exactly that.
- **Smaller errors.** In trials, 500 datasets also caught exposures read from the next row, a precision 25% too large and
  standard deviations 10% too large. Five degrees of freedom instead of four, and standard deviations 5% too large,
  failed only narrowly, so another seed could miss them. The check missed an LKJ(1) prior in place of LKJ(2).
- **Long run.** The first long run, on 4,000 new datasets of each kind, passed. Its smallest p-value was 0.027, among 18.
  About 2 in 100,000 transitions diverged with multivariate normal data, and none with the others.
- **The fixed answer.**
  [NegativeBinomialPosteriorTests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/NegativeBinomialPosteriorTests.cs)
  compares 80,000 draws with means and mean squares from
  [numerical integration](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#negative-binomial-posterior).
  The four comparisons share a false alarm rate of 0.001, which gives a threshold of 3.66 standard errors. A precision
  that is 10% too large must fail, and was wrong by 15 standard errors.

### 7. A second program for Kenward-Roger

With few groups, the usual standard errors of a mixed model can be too small. The Kenward-Roger method adjusts them and
the degrees of freedom. Other tests compare it with exact results for balanced designs, and with `pbkrtest` and
`lmerTest` for unbalanced ones. Both packages start from a fit by `lme4`, so for unbalanced data they are one group of
related programs.

[MixedModelsSmallSample.jl](https://github.com/ArnoStrouwen/MixedModelsSmallSample.jl) is a separate implementation. It
uses MixedModels.jl, which our Julia scripts already use. Its own tests compare it with SAS, JMP and `lmerTest`.

- **Data.** Use the three synthetic models that already have `pbkrtest` values, and the
  [NIST mass and resistivity data](../numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#gaussian-mixed-models).
  Add `pbkrtest` values for the NIST data. The package accepts only REML fits, which rules out the resistance data.
- **Why the synthetic models matter.** The resistivity data are balanced, and the method leaves their standard errors as
  they were. The mass data have one coefficient, whose standard error rises by 1%. Neither tests the method closely.
- **Offsets.** The synthetic models have one. Subtract it from the response before the Julia fit. For Gaussian data the
  estimates are the same.
- **Expected information.** The method needs the uncertainty of the estimated variances. It can come from the expected
  curvature of the likelihood or from the curvature at the data. The library and `pbkrtest` use the expected one, so
  pass `ExpectedFIM()`. The SAS results in the package use the other. In the trial that changed the degrees of freedom by
  up to 0.09%, so do not treat a difference of that size from SAS as an error.
- **Satterthwaite.** Record these degrees of freedom in the same run, with `ObservedFIM()`, which matches the library.

**Done when** the library agrees with both `pbkrtest` and MixedModelsSmallSample.jl on standard errors, degrees of
freedom and joint F tests for all five models. Set the limits from the differences between those two programs.

#### What the small-sample check does

[SmallSampleReferenceTests](../numerics/test/Axiotypic.Statistics.Regression.Tests/SmallSampleReferenceTests.cs) compares
the two programs with each other, and then the library with each one. The
[guide to the values](../numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#small-sample-tests-of-mixed-models)
gives the models, the limits and how to run the scripts.

- **Agreement.** The two programs agree to a relative 5.7e-8, except on two results for the resistivity data. Exact
  values show that R is further off on one and Julia on the other. The library is nearer to the exact value than either
  program on both. On the rest it agrees with both programs to 5.6e-8.
- **Joint tests.** The Julia package has its own joint F test, but it divides by the unadjusted covariance. That differs
  from `pbkrtest` by up to 3.3% on these models. The script calculates the statistic from the package's adjusted
  covariance, degrees of freedom and scaling. So the package is independent evidence for those three, but not for the
  last step of the statistic.
- **Expected information.** The other choice moves some degrees of freedom by up to 10% on the synthetic models, far
  more than in the trial.
- **Deliberate errors.** In trials, the test failed when the library left out the adjustment of the covariance, made it
  0.5% too small, or left out the scaling of the joint test. It also failed when the information about the group
  variances was 0.2% too large.

### 8. More published posteriors

Part 2 has no Gaussian process and no mixture. The present test of a fitted Gaussian process compares two methods in this
library with each other. Three more posteriors in posteriordb fill that gap.

| Posterior | What it exercises | Parameters |
| --- | --- | ---: |
| `gp_pois_regr-gp_regr` | A Gaussian process with the curve integrated out | 3 |
| `gp_pois_regr-gp_pois_regr` | A Gaussian process as the logarithm of a Poisson rate | 13 |
| `low_dim_gauss_mix-low_dim_gauss_mix` | A mixture of two normal distributions with ordered means | 5 |

- **Threshold.** The nine posteriors make 94 comparisons. Sharing the same 0.001 between them raises the threshold from
  4.27 to 4.40 combined standard errors.
- **Depth limit.** In the trial, 8 of 60,000 trajectories for the second posterior reached the default limit of 10, which
  part 2 forbids. With a limit of 12, none did. Set 12 for that model and keep the rule.
- **Translation.** Stan's program for the first posterior adds `sigma`, not its square, to the diagonal of the
  covariance. For the mixture, declare the lower mean and a positive gap, so that the means stay in order.
- **Time.** On two threads the three fits took 3, 63 and 11 seconds. Time the second on the CI runner. It may belong only
  in the full checks.
- **Limits.** The reference draws come from Stan, which also uses NUTS. They test our models and our code, but a weakness
  of the method itself could affect both programs. Both datasets are simulated. None of the 58 posteriors with
  reference draws has negative binomial or Student t data, so they cannot replace part 6.

**Done when** all nine posteriors pass the rules of part 2, with the depth limit of each fixed in advance.

#### What the three new posteriors add

[PublishedPosteriorTests](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/PublishedPosteriorTests.cs) fits them
with the rules of [part 2](#what-the-posterior-check-does).

- **Result.** The 42 comparisons agree within 1.9 combined standard errors. In a trial, each model also passed with eight
  other seeds, where the largest difference was 2.0.
- **Depth limit.** At the seed of the test, a limit of 10 would also have passed. Any later change to the sampler can
  change the path of every chain, as another seed does, so the limit of 12 stays.
- **Translation.** Stan's name `sigma` suggests a standard deviation, but its program adds the value itself to the
  diagonal. A second fit adds the square instead and must fail. It was wrong by 40 standard errors.
- **Deliberate errors.** In trials, both Gaussian processes failed with a prior 10% wrong on the scale of the curve or on
  its length scale. They also failed when the scale took the place of its square. The mixture failed with a uniform prior
  on the share of each component. With an omitted Jacobian for the gap between its means, the chains did not agree with
  each other.
- **Limits.** The mixture has 1,000 values, so it says little about the priors of its components. It passed without the
  prior on the upper mean, and with half the prior scale for the standard deviations. The Poisson model passed with
  0.001 added to the diagonal of the covariance in place of 1e-10.
- **Time.** On four processors the three fits took 2, 41 and 21 seconds. They run in the same builds as the first six.

### 9. One list of checks for every regression model

Some changes to the data have a known effect on a fit, whatever the correct answer is. Tests already check many of these,
but one model at a time. Nothing shows which model lacks which check, so a new family or method can miss some.
scikit-learn runs one [shared list](https://github.com/scikit-learn/scikit-learn/blob/main/sklearn/utils/estimator_checks.py)
on every model instead.

Run each check below on Gaussian, binomial and Poisson fits, with and without groups.

| Change | What must follow |
| --- | --- |
| Reorder the rows | The coefficients and their variances stay the same |
| Multiply a predictor by 1,000 | Its coefficient is divided by 1,000 |
| Add 0.3 times a predictor to the offset | Its coefficient falls by 0.3 |
| Repeat every row, or with groups, copy the data under new group names | The coefficients stay the same and their variances halve |
| Split a binomial row into single trials, or a Poisson row into parts of its exposure | The coefficients and their variances stay the same |

- **Exceptions.** Fit Gaussian models with groups by maximum likelihood for the fourth check, because REML does not give
  exactly half. Without groups, allow for the residual degrees of freedom. The last check does not apply to Gaussian
  data.
- **Weights.** scikit-learn also checks that a weight of 2 equals a repeated row. Our regression models take no row
  weights. Add that check if they ever do.
- **Limits.** A model can pass every check and still be wrong, for example if all its variances are too large by the same
  factor. The list adds to the reference values and does not replace them.

**Done when** one test runs the list on every family, and adding a family without it fails a test.

#### What the list does

[DataChangeTests](../numerics/test/Axiotypic.Statistics.Regression.Tests/DataChangeTests.cs) fits 60 rows in ten groups,
makes each change and fits them again. It covers every family without groups, and with groups by every method. Those are
maximum likelihood and REML for Gaussian data, and the Laplace approximation and adaptive quadrature for counts. The
nine models need 50 checks.

- **Comparison.** Each check compares the coefficients, their variances and their covariances. The limit is a millionth
  of a standard error, and a millionth of the product of two standard errors for a covariance. The largest difference
  was 1.2e-9.
- **Units.** One more check divides the predictor by a million. In a trial, a search for the group variances that
  ignored the units of the predictor passed with the factor of 1,000 and failed with this one.
- **Groups.** The models give each group a level and a slope of its own. Adaptive quadrature allows only one of them, so
  there the model has only the slope.
- **New models.** The test takes the families from the library, so a new one fails until the test has data for it. A
  second test fails when a family accepts a link or a method that the list does not have. In trials, a new family, a new
  link and a new method each failed.
- **Deliberate errors.** In trials, the list failed for eleven of twelve errors. Among them were a fit that ignores the
  offset, a binomial weight without the number of trials, and quadrature that expects the rows of a group to be
  together. It passed when the variances of the models with groups were 21% too large, as the plan expects.
- **Limits.** The older tests find all twelve errors, so the list adds little for the present families. It is there for
  the models that come later. It does not check robust or small-sample standard errors.

### 10. Published root-finding problems

The tests compare 23 cases with the results of SciPy's solvers.
[SciPy's test utilities](https://github.com/scipy/scipy/blob/main/scipy/optimize/_tstutils.py) also hold 154 problems of
[Alefeld, Potra and Shi](https://doi.org/10.1145/210089.210111) and 45 of Chandrupatla. Each has a starting interval
and a known root, so the expected value does not come from another solver.

- **Roots.** Confirm each listed root with mpmath when the script writes it.
- **Tolerance.** Use an absolute tolerance as well as a relative one. Near a root of zero, a relative tolerance alone
  shrinks with the answer. With almost no absolute tolerance, 8 of the 398 trial runs stopped at the limit of 200 steps.
  All eight had a root of zero.
- **Flat functions.** Six problems use x exp(-1/x²), which rounds to exactly zero around its root. Accept any point where
  the calculated function is zero.

**Done when** `RootFinding.Brent` and `RootFinding.Bisection` both solve all 199 problems.

#### What the root-finding check does

[RootFindingProblemTests](../numerics/test/Axiotypic.Numerics.Tests/Optimization/RootFindingProblemTests.cs) solves every
problem with both methods, within their default limit of 200 steps.
[A script](../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/README.md#published-root-finding-problems) reads
the problems from SciPy and confirms the roots with mpmath.

- **Tolerance.** The search uses an absolute tolerance of 1e-20 and a relative one of 1e-14. The trial used an absolute
  tolerance of 1e-14. That allows an error in the ninth digit of the smallest root other than zero, which is 1.2e-6.
- **Rounding.** Each function is calculated in `double`, so rounding can move the point where its sign changes. The test
  allows a further 2e-14 of the root for this. The script checks that every function has the right
  sign at that distance.
- **Flat functions.** With the smaller tolerance, x¹⁹ also rounds to zero around its root. The test accepts any point
  where the calculated function is zero, but only if the listed root is zero.
- **Deliberate errors.** In trials, the test failed for seven of fourteen errors. One was a Brent–Dekker step without the
  rule that falls back to bisection. Another multiplied two function values to compare their signs, and the product
  rounded to zero. Each of these two made only one of the older tests fail.
- **Limits.** The other seven errors still gave a root within the tolerance, so this test cannot see them. The older
  tests found six. The last one removed the smallest step that Brent–Dekker may take, and the function calls rose by 8%.
  No test sets a limit on the calls for these problems.

## Rules for every reference

- Prefer certified or exact values, then two independent programs, then one program.
- Set the tolerance from the precision of the reference, before looking at our result.
- Record the source, version, retrieval date and license of each dataset beside it.
- Investigate a mismatch before changing a tolerance. Check the test and the reference as well as the library.
- Keep long statistical checks out of the default test run. Report the seed so that a failure can be repeated.

## Licensing

This repository uses the MIT License, so settle the terms of each dataset before committing it.

| Source | Terms found | What we do |
| --- | --- | --- |
| posteriordb | BSD 3-Clause for the repository. A dataset under another license names it in its own entry. The entries above name none | Commit summaries and data with the [notice](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/THIRD-PARTY-NOTICES.txt), after [checking each source](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#published-posteriors) |
| SuiteSparse matrices | CC BY 4.0 | Commit with attribution |
| Random123 | BSD-style, three clauses | Commit the vectors with the notice |
| SciPy | BSD 3-Clause | Run it to make reference values. Commit its root-finding problems with the [notice](../numerics/test/Axiotypic.Numerics.Tests/THIRD-PARTY-NOTICES.txt) |
| scikit-image | BSD 3-Clause. The terms of the paper behind its CIEDE2000 test data were not checked | Commit the 34 color pairs with the [notice](../plot/test/Axiotypic.Plot.Tests/THIRD-PARTY-NOTICES.txt) |
| MixedModelsSmallSample.jl | MIT | Run it to make reference values. Do not copy its data files |
| NIST | No reuse statement on the pages checked | Continue the current practice of recording source URLs |
| Scans of old articles on Zenodo | Marked CC0 1.0 by the uploader | Type the values from the scan. Cite the article, link the scan, and record its license mark and the authors' years of death |
| `lme4`, `nlme`, `MASS`, `glmmTMB`, `catR`, `ltm` and `mirt` | GPL or AGPL | Run them to make reference values. Do not copy their code or data files |

### Where real data comes from

These rules apply to a source that the table above does not settle. The .NET tests need the data to fit it, so commit
the data as well as the fitted results. Take it from one of two sources:

- **A publication.** Type the values from the original, and cite it. Prefer publications that are out of copyright. For
  a newer one, type only the measurements, and agree it in the task first.
- **An open deposit.** Copy the file that the data's owners published under CC0, CC BY or a similar license, with any
  notice that it needs. [Dryad](https://datadryad.org/terms) publishes its datasets under CC0.

Do not copy data from an R or Julia package, even one with an MIT license. That license may not cover the source that
the package took the data from. If neither source works, choose another dataset.

Each kind of source has its own checks:

- **Typed values.** The author makes two independent readings, and a script compares them with any totals that the
  publication prints. A reviewer other than the author then compares every value with the source, and says so in the pull
  request. AI may make any of these readings if the pull request says so.
- **Copied files.** A script converts the file and checks its checksum. The reviewer confirms the source and the license.

The [data issue](https://github.com/axiotypic/axiotypic-dotnet/issues/54) records this decision of 24 December 2026.

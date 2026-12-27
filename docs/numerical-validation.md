# Validating numerics and statistical models

**Accepted on 23 December 2026.** This plan adds independent evidence that Numerics, Regression and Bayesian give
correct results. It names the datasets and reference software to use, puts them in order and says when each part is
done. The [validation issue](https://github.com/axiotypic/axiotypic-dotnet/issues/37) shows which parts are done.

## What the tests cover today

| Area | Independent evidence | Gap |
| --- | --- | --- |
| Distributions, linear algebra, least squares | mpmath to 50 digits, NumPy, SciPy, all 11 NIST linear datasets | Ill-conditioned matrices with known factors |
| Nonlinear least squares | All 27 NIST datasets | None that needs work now |
| Descriptive statistics and tests | NumPy, SciPy, pandas, all 9 NIST univariate and all 11 analysis of variance datasets | None that needs work now |
| Root finding, optimizers, differential equations | SciPy on a few standard problems | Published collections of hard problems |
| Logistic and Poisson regression | R's `glm` on small synthetic examples and [six published datasets](../numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/README.md#published-datasets), which mpmath also fits | None that needs work now |
| Mixed models | `lme4`, `lmerTest` and `pbkrtest` on synthetic data, and closed-form balanced designs | Real datasets, and an engine other than `lme4`, which the other two packages use |
| Bayesian models and NUTS | Conjugate and Gaussian targets, finite differences, R and ArviZ values for diagnostics, [calibration](#what-the-committed-check-does) of a hierarchical model with Gaussian, binomial and Poisson data, [six published posteriors](#what-the-posterior-check-does), [six NIST posteriors](#what-the-nist-posterior-check-does) | None that needs work now |

The [Numerics](../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/README.md) and
[Bayesian](../bayesian/test/Axiotypic.Bayesian.Tests/ReferenceValues/README.md) guides to reference values list every
Python generator. The largest gaps are in the models, so the work starts there.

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
every offset up to 1e13. Their plain mean was not, because `SpanPrimitives.Mean` adds values without compensation, as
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
[SummaryMeanTests](../bayesian/test/Axiotypic.Bayesian.Tests/SummaryMeanTests.cs) compares the mean with exact fractions,
from the smallest `double` to the largest.

What remains is the rounding of the result to `double`. Neighboring values are 0.0001 apart at 1e12 and 0.002 apart at
1e13, so a tolerance for the harder NIST datasets must allow for that spacing. `SpanPrimitives.Mean` keeps its documented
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
- Give each dataset its own [Philox](../numerics/src/Axiotypic.Numerics/Philox.cs) stream. In the trial,
  `System.Random` with consecutive seeds failed the check for the population slope for both seed ranges tried.
  Philox streams with the same model and sampler seeds passed.
- Thin the draws before ranking, because uniform ranks assume independent draws. The slope scale had a median of 0.36
  effective draws per draw in the trial.
- Run a small fixed-seed version on pull requests and a larger one on a schedule. Two thousand datasets took about a
  minute on a desktop with 32 logical processors. Time the check on the CI runner before choosing its size.
- Fix the number of datasets, the seeds and the threshold in advance, and allow for the number of parameters tested.

**Done when** a deliberate error, such as an omitted Jacobian term, fails the check and the correct model passes.

#### What the committed check does

[CalibrationTests](../bayesian/test/Axiotypic.Bayesian.Tests/CalibrationTests.cs) fits varying intercepts and slopes to
Gaussian, binomial and Poisson data. Four groups of four rows leave the posterior wide, so an omitted Jacobian moves
it further. The four binomial rows of a group have 1, 8, 4 and 2 trials, and the Poisson rows have the same numbers as
exposures. They differ so that a density that reads the wrong row is wrong.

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
  after thinning also changes the ranks. With three kinds of data, about 3 weekly runs in 1,000 should fail by chance.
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
  do not change the posterior. [BinomialGraphTests](../bayesian/test/Axiotypic.Bayesian.Tests/BinomialGraphTests.cs) and
  [PoissonGraphTests](../bayesian/test/Axiotypic.Bayesian.Tests/PoissonGraphTests.cs) compare them with hand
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
dotnet test --project bayesian/test/Axiotypic.Bayesian.Tests -c Release --explicit only --output Detailed \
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

[PublishedPosteriorTests](../bayesian/test/Axiotypic.Bayesian.Tests/PublishedPosteriorTests.cs) fits all six
posteriors. They take about a fifth of the processor time of all the tests, so CI runs them on two of its five builds,
Ubuntu x64 and Windows Arm64. The [full checks](../.github/workflows/full.yml) run them on all five, one of which has no
SIMD instructions, each night and before a release.

- **Comparisons.** The six posteriors have 26 parameters. Each has a mean and a mean square, which makes 52 comparisons.
- **Threshold.** The nominal chance that a correct sampler fails any of them is 0.001. An equal share for each, in two
  tails, gives a threshold of 4.27 combined standard errors. The test calculates it from the number of comparisons.
- **Chains.** Each fit has four chains of 20,000 draws after a warm-up of 1,000. The seed is the same in every run.
- **Mixing.** A fit must have no divergences and no trajectory that reaches the depth limit. Each quantity needs an
  R-hat of at most 1.01 and at least 8,000 effective draws. The reference has about 10,000.
- **Step size.** The target acceptance is 0.99. At 0.95, which Stan used for Eight Schools, one of 30 trial runs had a
  divergence.
- **Power.** With 8,000 effective draws, the threshold is 0.06 posterior standard deviations. A second fit gives the
  scale of Eight Schools a half-Cauchy prior of 2.5 instead of 5 and must fail. In trials, the check also caught an
  omitted Jacobian for the residual scale of `sblrc-blr`.
- **Limits.** Only Eight Schools tests the priors closely, and its half-Cauchy scale of 5.5 instead of 5 still passed. In
  the other five the data outweigh the priors. The check misses a prior scale that is wrong by 10%, and an omitted
  Jacobian in `kidiq-kidscore_momiq` and `radon_mn-radon_pooled`.

The [NUTS review](bayesian-nuts/README.md) checks a different risk. On Neal’s funnel we know how often draws should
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

[NistMcmcTests](../bayesian/test/Axiotypic.Bayesian.Tests/NistMcmcTests.cs) fits the six MCMC datasets in every test
run. Each has 11 values with 9 to 14 constant leading digits.

- **Comparisons.** NIST certifies ten results for each dataset, which makes 60 comparisons.
- **Threshold.** The [guide to the reference values](../bayesian/test/Axiotypic.Bayesian.Tests/ReferenceValues/README.md#nist-posteriors)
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
[Regression guide](../numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/README.md#check-the-values)
shows how to check values from R.

- Write JSON from committed scripts and record package versions in it.
- Lock R packages with [renv](https://rstudio.github.io/renv/).
- Keep the .NET build and tests free of R and Python.

The ArviZ values follow this pattern. The Bayesian guide says how to
[check them](../bayesian/test/Axiotypic.Bayesian.Tests/ReferenceValues/README.md#pareto-smoothing).

Do this before part 5, which adds the most R output.

**Done when** no expected value from R or ArviZ exists only as a constant in a test.

### 5. Real data for regression and mixed models

For regression without group effects, compare six logistic and Poisson fits with R's `glm`. The trial did not record
which datasets it used, so these are [six others](../numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/README.md#published-datasets),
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
[Regression README](../numerics/src/Axiotypic.Numerics.Regression/README.md#estimation-and-limits) warns about.

**Done when** the six regression fits agree with `glm`, and each mixed-model response family has at least two real
datasets whose fits agree with two engines.

### Later additions

| Area | Source |
| --- | --- |
| Root finding | The problems of [Alefeld, Potra and Shi](https://doi.org/10.1145/210089.210111) and Chandrupatla in [SciPy's test utilities](https://github.com/scipy/scipy/blob/main/scipy/optimize/_tstutils.py) |
| Optimizers | [Moré, Garbow and Hillstrom](https://doi.org/10.1145/355934.355936), and [Hock and Schittkowski](https://doi.org/10.1007/978-3-642-48320-2) problems with bounds only |
| Differential equations | The nonstiff problems of [Enright and Pryce](https://people.math.sc.edu/Burkardt/f77_src/toms648_nsd/toms648_nsd.html) |
| Linear algebra | Hilbert and graded matrices from mpmath, and small [SuiteSparse](https://sparse.tamu.edu/about) matrices |
| Random streams | [Random123 known-answer vectors](https://github.com/DEShawResearch/random123/blob/main/tests/kat_vectors) for Philox |
| Invariance | Generated cases with [CsCheck](https://github.com/AnthonyLloyd/CsCheck) or [FsCheck](https://github.com/fscheck/FsCheck): row order, units, category coding and offsets |

More distribution tables and comparisons with Math.NET Numerics would add little to what the tests already cover.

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
| posteriordb | BSD 3-Clause for the repository. A dataset under another license names it in its own entry. The entries above name none | Commit summaries and data with the [notice](../bayesian/test/Axiotypic.Bayesian.Tests/THIRD-PARTY-NOTICES.txt), after [checking each source](../bayesian/test/Axiotypic.Bayesian.Tests/ReferenceValues/README.md#published-posteriors) |
| SuiteSparse matrices | CC BY 4.0 | Commit with attribution |
| Random123 | BSD-style, three clauses | Commit the vectors with the notice |
| NIST | No reuse statement on the pages checked | Continue the current practice of recording source URLs |
| Scans of old articles on Zenodo | Marked CC0 1.0 by the uploader | Type the values from the scan. Cite the article, link the scan, and record its license mark and the authors' years of death |
| `lme4`, `nlme`, `MASS` and `glmmTMB` | GPL or AGPL | Run them to make reference values. Do not copy their code or data files |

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

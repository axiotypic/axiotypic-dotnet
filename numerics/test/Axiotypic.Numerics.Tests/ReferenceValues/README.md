# Reference values

The Numerics, DataFrames and Statistics tests compare their results with the JSON files in this directory. Python
scripts write all of them except `nist.json` and the seven [from R](#values-from-r). The .NET build and tests only read
the files, so they do not need Python or R.

The [finite count checks](FiniteCounts.md) use analytic references and small enumerations in the tests themselves.

## Update the values

Install [uv](https://docs.astral.sh/uv/), edit a script, and run it from this directory. For example:

```shell
uv run --locked statistical_resampling.py
```

`uniformity.py` also needs ArviZ Stats, so add `--group arviz` after `--locked`.

To move to newer Python packages, edit `pyproject.toml`, run `uv lock`, and then run every script in the table.
uv installs the Python version and the packages that the project names. With nothing changed, a script should leave
its files as they were, apart from the last digits, and the signs of singular vectors and eigenvectors, on another
platform. Do not commit those differences.

Commit `uv.lock` and the JSON files with the change, and check any value that moved. Numerics follows
NumPy's random streams, so review a change to `random_sequences.json` separately. It affects reproducibility.

## Scripts

| Script | Writes | Contents |
| --- | --- | --- |
| `generate.py` | `statistics.json`, `categories.json`, `resampling.json`, `hypothesis_tests.json`, `regression_normality.json` | NumPy, SciPy and pandas results for statistics, categories, calendar periods, hypothesis tests, simple regression and the Shapiro–Wilk test. |
| `association.py` | `association.json` | Kendall's correlation from SciPy, distance correlations that NumPy works out from their definitions, and correlation ratios from SciPy, checked against NumPy. |
| `columns.py` | `columns.json` | Covariance and correlation matrices from pandas, and partial correlations from the correlation of regression residuals with SciPy. |
| `agreement.py` | `agreement.json` | Lin's concordance correlation from NumPy's covariances, and intraclass correlations from the mean squares of NumPy least-squares fits, checked against SciPy's analysis of variance and Cronbach's alpha. |
| `bins.py` | `bins.json` | pandas intervals between given edges and between quantiles, closed on either side. NumPy checks the positions, and exact fractions give the quantiles. |
| `kolmogorov_smirnov.py` | `kolmogorov_smirnov.json` | The [Kolmogorov-Smirnov test](../../../src/Axiotypic.Statistics/README.md#compare-two-whole-distributions) of two invented samples, with exact p-values from whole-number counts and the large-sample approximation from mpmath with 50 digits. It stops if a list of every way to share out the values disagrees, or if SciPy does. |
| `uniformity.py` | `uniformity.json` | The [POT-C test](https://arxiv.org/abs/2603.02928) of an even spread, which mpmath calculates from the definitions in the paper, and the p-values and contributions of ArviZ Stats 1.4.0. It stops if SciPy disagrees, or if the contributions of a short sample differ from their definition. |
| `contingency_tables.py` | `contingency_tables.json` | Cramér's V from SciPy, and mutual information, polychoric correlations and probabilities of two correlated normal variables from mpmath with 90 digits. It stops if two integrals for a probability disagree. |
| `exact_tests.py` | `exact_tests.json` | P-values of [Fisher's and McNemar's exact tests](../../../src/Axiotypic.Statistics/README.md#exact-tests-for-small-tables), from every table with the same totals and whole-number fractions, and of the [exact binomial test](../../../src/Axiotypic.Statistics/README.md#exact-test-of-one-proportion), from every count. It stops if SciPy disagrees. |
| `false_discovery.py` | `false_discovery.json` | [P-values adjusted](../../../src/Axiotypic.Statistics/README.md#adjust-p-values-for-several-tests) with the methods of Benjamini and Hochberg and of Benjamini and Yekutieli, which fractions calculate from the definitions. It stops if SciPy disagrees. |
| `kruskal_wallis.py` | `kruskal_wallis.json` | The [Kruskal-Wallis test](../../../src/Axiotypic.Statistics/README.md#compare-several-samples-by-rank), with the statistic from fractions and the p-value from mpmath with 50 digits. It stops if SciPy disagrees. |
| `welch_test.py` | `welch_test.json` | [Welch's test](../../../src/Axiotypic.Statistics/README.md#compare-the-means-of-several-samples) of several means, with the statistic and the degrees of freedom from fractions and the p-value from mpmath with 50 digits. It stops if SciPy disagrees. |
| `survival.py` | `survival.json` | [Survival curves](../../../src/Axiotypic.Statistics/README.md#survival-curves) with Greenwood's standard errors and medians, and the [log-rank test](../../../src/Axiotypic.Statistics/README.md#compare-survival-between-groups), from fractions, with square roots and p-values from mpmath with 50 digits. It stops if SciPy or NumPy disagrees. See [the trial and the tolerances](#survival-times). |
| `rank_tests.py` | `rank_tests.json` | P-values of the [Mann-Whitney U test](../../../src/Axiotypic.Statistics/README.md#compare-two-samples-by-rank), from whole-number counts of the label assignments, and normal approximations that mpmath calculates with 50 digits. It lists every assignment for small samples, and stops if a second way of counting or SciPy disagrees. |
| `signed_ranks.py` | `signed_ranks.json` | P-values of the [Wilcoxon signed-rank test](../../../src/Axiotypic.Statistics/README.md#compare-pairs-by-signed-rank), from whole-number counts of the sign assignments, and normal approximations that mpmath calculates with 50 digits. It lists every assignment for small samples, and stops if a second way of counting or SciPy disagrees. |
| `time_series.py` | `time_series.json` | pandas lags, changes, and rolling variances and correlations. NumPy checks each rolling window. |
| `distributions.py` | `distributions.json` | Distribution values and log densities that mpmath calculates to at least 50 digits, and the gamma and beta parameters that suit a range with a known probability. It stops if SciPy disagrees. |
| `triangular_log_normal.py` | `triangular_log_normal.json` | Probabilities, densities, quantiles and moments of the triangular and log-normal distributions, and log-normal parameters from a mean and a spread, which mpmath calculates to 700 digits. It stops if SciPy disagrees, and it prints how many values SciPy could check. |
| `noncentral_f.py` | `noncentral_f.json` | Tails, densities, means and variances of the noncentral F distribution, which mpmath calculates from every term of a series or, for a large noncentrality or many degrees of freedom, from an integral. It stops if the two disagree on six points where both work, or if SciPy disagrees. |
| `noncentral_t.py` | `noncentral_t.json` | Tails, densities, means and variances of the noncentral t distribution, which mpmath calculates from a published series or, for a large noncentrality or many degrees of freedom, from an integral. It stops if the two disagree on five points where both work, or if SciPy disagrees. |
| `studentized_range.py` | `studentized_range.json` | Tails, densities, means and variances of the [studentized range](../../../src/Axiotypic.Statistics/README.md#largest-difference-between-means), which mpmath calculates with 32 digits from other integrals than the library. It takes about 15 minutes on four cores. It stops if the tails do not add up to one, if two ways to calculate them disagree on five points, or if SciPy disagrees. |
| `tukey.py` | `tukey.json` | [Tukey's test](../../../src/Axiotypic.Statistics/README.md#compare-every-pair-of-groups) of invented groups of equal and unequal sizes, with the differences and the variance from fractions, and the p-values and intervals from SciPy. The smallest p-values come from the integrals in `studentized_range.py`. It takes about two minutes. It stops if SciPy's own Tukey test disagrees. |
| `discrete_distributions.py` | `discrete_distributions.json` | Probabilities, their logarithms, tails and quantiles of the Poisson, binomial, hypergeometric and negative binomial distributions, which mpmath calculates to at least 50 digits. It sums the two tails separately, and stops if they do not add up to one or if SciPy disagrees. Some negative binomial counts spread too widely for that. A power series gives their lower tail, and the script stops if the series disagrees with the sums for a case where both work. |
| `distribution_fits.py` | `distribution_fits.json` | Normal, exponential and Poisson distributions [fitted to samples by maximum likelihood](../../../src/Axiotypic.Statistics/README.md#fit-a-sample), from exact fractions, with log likelihoods that mpmath adds up with 80 digits. It stops if parameters nearby are more likely, or if a search by SciPy's `stats.fit` ends elsewhere. `fixed` records that the search keeps the start of the exponential and Poisson distributions at zero. SciPy cannot search 5 of the 23 samples, which have extreme values. |
| `lkj.py` | `lkj.json` | Factors, correlations and log densities of the [LKJ prior](../../../../docs/multiple-varying-slopes.md#implement-the-lkj-prior), which mpmath derives from the published density with at least 80 digits. It stops if the closed forms or SciPy disagree. |
| `random_vectors.py` | `random_sequences.json` | NumPy's seeded words, jumps, uniform draws, bounded integers, shuffles and bootstrap means, and SciPy quantiles of the uniform draws. |
| `statistical_resampling.py` | `statistical_resampling.json` | SciPy's [bootstrap intervals and permutation tests](../../../Statistical-resampling.md), checked against separate NumPy draws, NumPy's jackknife estimates, and NumPy resampling with a child stream per replicate. |
| `kernel_density.py` | `kernel_density.json` | SciPy's [density curves](../../../src/Axiotypic.Statistics/README.md#density-curves) at a fixed bandwidth, with and without limits, checked against direct NumPy sums, and the bandwidths that three rules choose. |
| `multivariate_kernel_density.py` | `multivariate_kernel_density.json` | Logarithms of the [density of several variables](../../../src/Axiotypic.Statistics/README.md#density-of-several-variables), which mpmath adds up from the definition with 60 digits. It stops if SciPy disagrees. |
| `clustering.py` | `clustering.json` | NumPy distances checked against SciPy, NumPy means and variances, and SciPy linkages, leaf orders and flat clusters. |
| `tensor_reductions.py` | `tensor_reductions.json` | NumPy and SciPy [statistics along each dimension](../../../Tensor-reductions.md) of a tensor. |
| `linear_algebra.py` | `linear_algebra.json` | NumPy and SciPy factors and solutions for [QR, LU, Cholesky and triangular systems](../../../Linear-algebra.md). |
| `dense_operations.py` | `dense_operations.json` | NumPy and SciPy BLAS and LAPACK references for [matrix products, symmetric updates and batched solves](../../../Linear-algebra.md#matrix-products), including scaled systems and log determinants. |
| `reciprocal_condition.py` | `reciprocal_condition.json` | Reciprocal condition numbers in the 1-norm from exact fractions, with LAPACK estimates from LU and Cholesky factors. |
| `sparse_matrices.py` | `sparse_matrices.json` | SciPy [sparse matrices](../../../Sparse-matrices.md) from entries that repeat, their products, selected rows and scaled columns, checked against dense NumPy arrays. |
| `spectral.py` | `svd.json`, `symmetric_eigen.json` | [Singular values](../../../Linear-algebra.md#singular-value-decomposition) and [symmetric eigenproblems](../../../Linear-algebra.md#symmetric-eigenproblems) from NumPy, checked against SciPy, with rank, pseudoinverses and minimum-norm solutions. |
| `tall_svd.py` | `tall_svd.json` | [Singular values](../../../Linear-algebra.md#singular-value-decomposition) and minimum-norm solutions of tall matrices, which mpmath calculates with at least 60 digits more than the scales of their rows and columns span. It stops if the normal equations disagree. |
| `scaled_eigen.py` | `scaled_eigen.json` | Eigenvalues of [symmetric matrices](../../../Linear-algebra.md#symmetric-eigenproblems) whose variables have different scales, which mpmath calculates with at least 60 digits more than the scales span. It stops if the residuals or the eigenvectors are not accurate enough. |
| `least_squares.py` | `least_squares.json`, `nist_least_squares.json` | NumPy and SciPy [regression fits](../../../Least-squares.md), and NIST's certified results for its 11 linear datasets. |
| `nist_univariate.py` | `nist_univariate.json` | The observations of NIST's nine univariate datasets, with the certified mean, standard deviation and lag-1 autocorrelation, and the [digits to require](#digits-to-require) of each. |
| `nist_anova.py` | `nist_anova.json` | The observations of NIST's 11 analysis of variance datasets, with every certified result and the [digits to require](#digits-to-require) of each. The Regression tests read it. |
| `cosine_errors.py` | `cosine_errors.json` | [Equal-weighted cosine errors](../../../../site/guides/regression/choose-standard-errors.qmd#nearby-periods) of five regressions, with NumPy solutions and SciPy's discrete cosine transform. mpmath gives the number of terms for each length of series. The Regression tests read it. |
| `interpolation.py` | `interpolation.json` | [Linear, cubic, PCHIP, Akima and Hermite interpolation, with derivatives, integrals and solutions, and moving averages](../../../Interpolation.md) from NumPy and SciPy. |
| `special_functions.py` | `special_functions.json` | The [log gamma and digamma functions](../../../src/Axiotypic.Numerics/README.md#special-functions) from mpmath with 60 digits, next to their zeros and at both ends of the range. It stops if SciPy disagrees, or a series where SciPy loses digits. |
| `savitzky_golay.py` | `savitzky_golay.json` | SciPy's [Savitzky–Golay](../../../Interpolation.md) coefficients and filtered signals, checked against NumPy polynomial fits. |
| `integration.py` | `integration.json` | [Sampled and adaptive integrals](../../../Integration.md) and Gauss–Legendre rules from SciPy, checked against NumPy and exact results, and Gauss–Hermite rules to 40 digits from mpmath. With `--print-rule` it writes no file and derives the Gauss–Kronrod constants. |
| `ode.py` | `ode.json` | [Trajectories, dense output and event times](../../../Differential-equations.md) from SciPy, checked against exact solutions where there are any, and fixed-step results from NumPy matrix powers. |
| `signal_processing.py` | `signal_processing.json` | [Fourier transforms, convolution and correlation](../../../Signal-processing.md) from NumPy and SciPy, checked against each other and direct lag products. |
| `hilbert_basis.py` | `hilbert_basis.json` | mpmath values, to 50 digits, of the [basis functions, weights and derivatives](../../../../docs/gaussian-processes.md#basis-functions-for-a-curve) for an approximate Gaussian process, and the largest error of the covariance that they imply. |
| `lbfgs.py` | `lbfgs.json` | SciPy's [unconstrained minima](../../../Optimization.md) of Rosenbrock functions and linear least squares, which NumPy also solves. |
| `lbfgsb.py` | `lbfgsb.json` | The same two kinds of problem with bounds. |
| `losses.py` | `losses.json` | NumPy and SciPy [losses and score gradients](../../../Optimization.md#batch-losses) for regression and binary and multiclass classification. |
| `reverse_mode.py` | `reverse_mode.json` | NumPy and SciPy [forward values and reverse derivatives](../../../src/Axiotypic.Numerics.AutomaticDifferentiation/README.md) for networks with repeated rows and shared weights. |
| `stochastic_optimizers.py` | `stochastic_optimizers.json` | NumPy [SGD and Adam steps](../../../Optimization.md#stochastic-gradient-updates) with Gaussian and logistic gradients checked by SciPy. |
| `levenberg_marquardt.py` | `levenberg_marquardt.json` | SciPy's nonlinear least-squares fits. NumPy checks the linear cases. |
| `bounded_least_squares.py` | `bounded_least_squares.json` | SciPy fits two synthetic decay curves with nonnegative parameters. The script checks both against solutions by hand. |
| `nist_nonlinear.py` | `nist_nonlinear.json` | The observations, starting points and certified results of NIST's 27 nonlinear regression datasets. |
| `optimization_models.py` | `optimization_models.json` | Gaussian fits from NumPy and logistic and Poisson fits from SciPy, with their objective values. |
| `scalar_minimization.py` | `scalar_minimization.json` | Minima on an interval from SciPy, checked against NumPy. |
| `root_finding.py` | `root_finding.json` | Zeros between two bounds from SciPy. NumPy checks the polynomials. |
| `root_finding_problems.py` | `root_finding_problems.json` | The starting intervals and roots of 199 [published root-finding problems](#published-root-finding-problems), which mpmath confirms. |

## Survival times

One case of `survival.py` is a trial of 42 patients with leukemia, from
[Freireich and others (1963)](https://doi.org/10.1182/blood.V21.6.699.699). The other times are invented.

The times of the trial were first entered from memory. On 1 January 2027, a script compared all 42 with the
[data for section 1.2](https://www.mcw.edu/-/media/MCW/Departments/Biostatistics/datafromsection12.txt?la=en) of Klein
and Moeschberger's *Survival Analysis*, which the Medical College of Wisconsin publishes. Every time and every mark for
a patient still in remission agreed. That file calls the times months. The issue and the
[University of Iowa](https://iowabiostat.github.io/data-sets/Freireich1963/Freireich1963.html) call them weeks. No one
has yet compared the times with the paper itself.

The trial put patients into 21 matched pairs and chose the treatment at random within each pair. The log-rank reference
treats the two groups as independent and ignores the pairs. So it checks the arithmetic, and is not an analysis to copy.

These relative tolerances were set before the library had any code to compare:

| Value | Tolerance | Reason |
| --- | --- | --- |
| Times, counts and medians | None | They are whole numbers or halfway between two |
| Probabilities and standard errors | 1e-13 | Each step of the curve can round, and the longest has about 200 |
| Log-rank statistic | 1e-12 | It adds up hundreds of tables and solves a small linear system |
| P-value | 1e-11 | An error in the statistic has a larger effect in the tail |

## Values from R

`intervals.R` writes `intervals.json`. It holds a bias-corrected and accelerated bootstrap interval from R's `quantile`,
and a paired t test from `t.test` on the sleep data of [Student (1908)](https://doi.org/10.2307/2331554).

`spread.R` writes `spread.json`. It holds median absolute deviations from `mad`, with a `constant` of 1 and of
`1 / qnorm(0.75)`, and interquartile ranges from `IQR` with each of its nine types. The samples are the same sleep data,
one with ties and one with a single value.

`growth_rate.R` writes `growth_rate.json`. It holds [growth rates](../../../src/Axiotypic.Statistics/README.md#growth-of-a-running-total)
from `glm` with the `quasipoisson` family and an offset for time. It stops if a fit with the identity link disagrees.
Libraries in other languages can copy the file to check that they give the same results:

- **`glmDispersion`** is what R gives. `dispersion` is the same value held at 1 or more, and `standardError`, `lower` and
  `upper` use it. The script also raises a `lower` below zero to zero.
- **A field that is missing** is not defined. This is NaN in .NET. `glm` cannot fit gains that are all zero, so the script
  states the result of that case.
- **`rejected`** gives the reason why a case has no result. The .NET method throws an exception.

Four more scripts write values for [counts, rates, several tests at once and pooled
estimates](../../../src/Axiotypic.Statistics/README.md#proportion-intervals-and-count-mixtures). They use the
[published data](#published-counts-and-correlations) below and a few made-up cases, such as a count of zero.

| Script | Writes | Contents |
| --- | --- | --- |
| `exact_intervals.R` | `exact_intervals.json` | Exact intervals for a proportion from `binom.test` and for a rate from `poisson.test`. It stops if a limit does not leave the right probability in its tail. |
| `standardized_rates.R` | `standardized_rates.json` | Standardized rates and gamma intervals from `ageadjust.direct` in [epitools](https://cran.r-project.org/package=epitools). It stops if the interval for 2018, weighted by its own births, differs from `poisson.test`. |
| `holm.R` | `holm.json` | Adjusted p-values from `p.adjust`. The p-values come from `poisson.test`, which compares the death rates of nine groups of mothers in 2018 and 2022. |
| `pooled_estimates.R` | `pooled_estimates.json` | Pooled estimates by the method of DerSimonian and Laird from [metafor](https://www.metafor-project.org/), with its intervals from a normal distribution and by the method of Hartung and Knapp. |

The [Regression guide](../../Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#check-the-values) says how
to install R and the locked packages. Its commands work in this directory too. To check the files, run:

```shell
Rscript intervals.R --check
Rscript spread.R --check
Rscript growth_rate.R --check
Rscript exact_intervals.R --check
Rscript standardized_rates.R --check
Rscript holm.R --check
Rscript pooled_estimates.R --check
```

The first two checks allow a difference of 5e-14, and `growth_rate.R` allows 5e-13. The next two allow a relative 1e-13,
`holm.R` allows 1e-13, and `pooled_estimates.R` allows 1e-12, or 1e-10 for Q. The .NET tests allow ten times as much as
the last four checks. We set those limits before we compared our results with R's.

To lock newer packages, name `epitools`, `jsonlite`, `metafor` and `renv` in `renv::snapshot`, and set
`options(renv.lockfile.version = 1L)` first to keep the format of the file. CRAN archived epitools on 30 November 2026.
renv still installs it from the archive. epitools and metafor use the GPL. The scripts run them, and this directory holds
none of their code or data.

`reference_file.R` holds the functions that every R script here and in the Regression and Bayesian tests uses to load
its packages, write its file and check it.

### Published counts and correlations

We retrieved all the sources on 30 December 2026.

- **Maternal deaths.** `maternal_deaths.csv` holds births and maternal deaths in the United States in 2018 and 2022 by age
  and by race and Hispanic origin. They come from Hoyert's *Maternal mortality rates in the United States*, by the
  National Center for Health Statistics, in the editions for
  [2020](https://www.cdc.gov/nchs/data/hestat/maternal-mortality/2020/maternal-mortality-rates-2020.htm),
  [2021](https://www.cdc.gov/nchs/data/hestat/maternal-mortality/2021/maternal-mortality-rates-2021.htm) and
  [2022](https://www.cdc.gov/nchs/data/hestat/maternal-mortality/2022/maternal-mortality-rates-2022.htm). The edition for
  2022 leaves out the 12 deaths of Hispanic women of 40 or over in 2018. The two earlier editions print them.
  `maternal_deaths.R` stops unless the three ages add up to the printed total of each group. The reports are works of the
  United States government and [in the public domain](https://www.cdc.gov/other/agencymaterials.html).
- **Seeds of peas.** `exact_intervals.R` holds counts from Mendel (1866), in the translation on pages 52 and 53 of
  Bateson's [*Mendel's Principles of Heredity*](https://archive.org/details/mendelsprinciple1902bate) (1902).
  They give the ratios that the book prints, 2.96 and 3.01 to 1.
- **Inoculation against typhoid fever.** `pooled_estimates.R` holds correlations and probable errors from the table on page
  1244 of [Pearson (1904)](https://doi.org/10.1136/bmj.2.2288.1243), read from a
  [scan](https://archive.org/details/sim_british-medical-journal_july-2-december-31-1904_2270-2296) at the Internet
  Archive. The script stops unless they give the two means that Pearson prints.

## NIST data

`least_squares.py`, `nist_nonlinear.py`, `nist_univariate.py` and `nist_anova.py` download the original `.dat` files of
NIST's [linear regression](https://www.itl.nist.gov/div898/strd/lls/lls.shtml),
[nonlinear regression](https://www.itl.nist.gov/div898/strd/nls/nls_main.shtml),
[univariate](https://www.itl.nist.gov/div898/strd/univ/homepage.html) and
[analysis of variance](https://www.itl.nist.gov/div898/strd/anova/anova.html) datasets. To read local copies instead,
pass `--nist-directory PATH`.

The univariate and analysis of variance files have no version number, so their JSON files record the day they were
downloaded. The files and the pages that describe them state no terms of use.

Nine of the analysis of variance datasets are generated. After its first value, each treatment repeats the next two. So
`nist_anova.json` holds three values for each treatment and the number of `replicates`, in place of up to 18,009
observations. `nist_anova.py` leaves out only what the three values give back exactly.

`nist.json` is recorded by hand. It holds the observations, published results and source URLs of the linear datasets
Norris, NoInt1 and NoInt2, and of the
[Dataplot Shapiro–Wilk example](https://www.itl.nist.gov/div898/software/dataplot/refman1/auxillar/wilkshap.htm).
`generate.py` also runs SciPy on the Dataplot observations.

### Digits to require

`nist_univariate.py` and `nist_anova.py` set the number of correct digits that a test requires. They use mpmath and never
our results, and they add two relative errors:

- **`dataError`** is the distance from the certified value to the exact result for the data in `double`. It includes
  the digits that NIST does not print.
- **`arithmeticError`** allows for rounding the mean once, rounding each deviation from it by half a unit in the last
  place, and adding n terms. The last part is the square root of n half units.

The joint test in `NistAnovaTests` allows two half units for each row instead, so it requires fewer digits for SmLs01,
SmLs02 and SmLs03.

The allowance is an estimate that depends on the data, not a limit on the error of our method. It ignores terms that
cancel. The PiDigits autocorrelation is a small sum of large terms of both signs, and its error is more than twice the
allowance on some processors. The regression fit adds each term to the length of a vector, which rounds more often than
a direct sum. Some results for SmLs02 and SmLs03 therefore exceed the allowance. All of them still have the digits that
the tests require.

The digits are −log10 of the sum, rounded down, and at most the 15 that NIST prints. A script stops if a certified
value is not the exact result for NIST's decimal data, to the digits printed.

## Published root-finding problems

`root_finding_problems.py` reads 154 problems of [Alefeld, Potra and Shi (1995)](https://doi.org/10.1145/210089.210111)
and 45 of [Chandrupatla (1997)](https://doi.org/10.1016/S0965-9978(96)00051-8) from the test utilities of SciPy 1.18.1,
as they were on 28 December 2026. Each problem has a function, a starting interval and a root.

SciPy uses the BSD 3-Clause License. Its [notice](../THIRD-PARTY-NOTICES.txt) covers the script, its JSON file and the
functions in `RootFindingProblemTests`.

The script repeats each function in mpmath with 60 digits. It stops in any of these cases:

- Its function and SciPy's differ at an end of the interval by more than a relative 1e-9.
- The exact function does not change sign within a relative 4e-16 of the listed root, or within 1e-30 of a root of zero.
- Rounding gives SciPy's function the wrong sign at a relative 2e-14 from the root. The test adds this distance to the
  tolerance of the search.

`lowerValue` and `upperValue` are the exact function at the ends of the interval. The test compares its own functions
with them, because some mistakes, such as a wrong scale, would leave the root in place.

## Distribution coefficients

`coefficients.py` derives the constants that the distributions use, and writes
[`DistributionCoefficients.cs`](../../../src/Axiotypic.Numerics/DistributionCoefficients.cs). Run it only to change a
fit.

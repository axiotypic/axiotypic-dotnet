# Reference values

The Regression tests compare their results with the JSON files in this directory. R and Julia scripts write most of
them. The [synthetic injury table](#c09-synthetic-injury-table) has an exact solution for its fitted means. The
.NET build and tests only read the files, so they need neither program. The
[sample tests](../../Axiotypic.Numerics.Samples.Tests/RegressionSampleTests.cs) also use `linear_models.json`
to check the C# and F# output for logistic and Poisson regression.

| Script | Writes | Contents |
| --- | --- | --- |
| `linear_models.R` | `linear_models.json` | A logistic and a Poisson regression from R's `glm`, with Wald, likelihood ratio and score tests, intervals for the means of new rows from [`predict.glm`](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/predict.glm.html), and the F statistics of a [Freedman-Lane permutation test](https://doi.org/10.1080/07350015.1983.10509354) from `lm`. |
| `mixed_models.R` | `mixed_models.json` | Gaussian, binomial and Poisson mixed models from [lme4](https://lme4.github.io/lme4/), including the errors of group effects, adaptive quadrature with likelihoods from R's `integrate` and [standard errors from second derivatives](#standard-errors-of-counts), and [small-sample tests](#small-sample-tests-of-mixed-models) from [lmerTest](https://doi.org/10.18637/jss.v082.i13) and [pbkrtest](https://hojsgaard.github.io/pbkrtest/). |
| `mixed_models.jl` | `mixed_models_julia.json` | The same [small-sample tests](#small-sample-tests-of-mixed-models) from [MixedModelsSmallSample.jl](https://github.com/ArnoStrouwen/MixedModelsSmallSample.jl). |
| `robust_errors.R` | `robust_errors.json` | Standard errors for unequal variance and for groups, from [sandwich](https://zeileis.codeberg.page/sandwich/), with t, F, normal and chi-squared tests, for a Gaussian fit, one with an offset and no intercept, a logistic and a Poisson fit. |
| `real_data.R` | `real_data.json` | Six [published datasets](#published-datasets), with logistic and Poisson regressions from `glm`. |
| `check_real_data.py` | Nothing | Compares `real_data.json` with fits that mpmath makes to 50 digits. |
| `binary_mixed.R` | `binary_mixed.json` | Two [binary mixed models](#binary-mixed-models) from `glmmTMB`, with a numerical integral for the smaller groups. |
| `Binary/fit.jl` | `binary_mixed_julia.json` | Independent fits from MixedModels.jl and a second calculation of the integral. |
| `gaussian_mixed.R` | `gaussian_mixed.json` | Three [NIST datasets](#gaussian-mixed-models) and fits from `nlme` and `lme4`. |
| `gaussian_mixed.jl` | `gaussian_mixed_julia.json` | Fits to the same rows from [MixedModels.jl](https://juliastats.org/MixedModels.jl/stable/). |
| `count_mixed.jl` and `count_mixed.R` | `count_mixed.json` | Two [Poisson mixed models](#poisson-mixed-models) from MixedModels.jl and `glmmTMB`. |
| `weighted_models.py` | `weighted_models.json` | Seven fits with [frequencies and precisions](#weighted-models) that mpmath makes to 50 digits. |
| `extended_models.py` | `extended_models.json` | Sixteen fits with [other links and variance laws](#other-links-and-variance-laws), and values of six links, to 50 digits. |
| `scaled_inference.py` | `scaled_inference.json` | Tests and intervals of ten fits for three choices of the [dispersion](#other-links-and-variance-laws). |
| `inverse_response.py` | `inverse_response.json` | Ten doses for a target, with their [confidence sets](#other-links-and-variance-laws). |

The data in `linear_models.json`, `mixed_models.json` and `robust_errors.json` are synthetic, and each script makes its
own. `mixed_models.R` also reads two NIST datasets from `gaussian_mixed.json`. The C# tests repeat the same numbers or
formulas, except that those of `robust_errors.json` read the data from the file. lme4, lmerTest, pbkrtest and sandwich
use the GPL. The scripts run them, and this directory holds none of their code or data.

## Weighted models

`weighted_models.py` makes its own small datasets and solves the weighted score equations with Newton's method in
[mpmath](https://mpmath.org/) to 50 digits. [WeightedReferenceTests.cs](../WeightedReferenceTests.cs) reads the data and
the results. It allows `1e−10 + 1e−8 × |expected|`, set before the first comparison. Run the script from this directory
with the environment of the Numerics reference values:

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked weighted_models.py
```

[GlmWorkedCheckTests.cs](../GlmWorkedCheckTests.cs) covers the part of four [worked
checks](../../../../docs/categorical-models-checks.md) that needs weights or the common fit. Its expected values do not
come from the solver:

- **C04.** The check gives the four counts. The odds ratio, its standard error and G² follow from formulas in those
  counts.
- **C07.** Invented readings, compared with one row per reading and with the centered information.
- **C14.** The synthetic grid of
  [TableFitReferenceTests.cs](../../Axiotypic.Statistics.Categorical.Tests/TableFitReferenceTests.cs), whose deviances
  come from a calculation on the margins.
- **C33.** The constructed observations 1, 2, 4 and 5, with the weighted mean as the solution.

These tests do not complete a comparison with the book. The [list of open
comparisons](../../Axiotypic.Statistics.Categorical.Tests/README.md#outstanding-source-comparisons) has C04, C07 and
C14. C33 is a constructed check, so it needs no source.

## Other links and variance laws

Three scripts use mpmath and the same tolerance and environment as the [weighted models](#weighted-models). Their data are
synthetic.

- `extended_models.py` solves the score equations of probit, cloglog, gamma, exponential and quasi models. It also gives
  each link, its inverse and its derivative at means close to the ends of their range.
  [ExtendedReferenceTests.cs](../ExtendedReferenceTests.cs) reads the results.
- `scaled_inference.py` adds the Pearson, deviance and fixed dispersions. It calculates each p-value from an incomplete
  beta or gamma function, and finds the critical values by bisection.
  [ScaledReferenceTests.cs](../ScaledReferenceTests.cs) reads the results.
- `inverse_response.py` finds the ends of each Fieller set without the quadratic equation that the library solves. It
  scans the transformed doses for changes in the decision of the test, and bisects each change.
  [InverseReferenceTests.cs](../InverseReferenceTests.cs) reads the results.

[GlmWorkedCheckTests.cs](../GlmWorkedCheckTests.cs) has the worked checks for these models:

- **C19.** The worked check gives the estimates and variances of the dose-response fit, and they are enough to test both
  delta intervals and the Fieller set. The fit itself needs the doses and counts of the book, which are not here.
- **C33.** The mean of the four observations, for a gamma and an exponential model.
- **C34.** The dispersion of five counts, from sums that the test writes out. With one trial in each row, the Pearson
  estimate is n / (n - 1) for any data, so it says nothing about extra variation.

## Binary predictions, deletions and subset criteria

[LogitDiagnosticsTests.cs](../LogitDiagnosticsTests.cs) and [SubsetSearchTests.cs](../SubsetSearchTests.cs) use the
same predeclared tolerance as the weighted models, `1e−10 + 1e−8 × |expected|`. Counts, selected terms and failures
must agree exactly. All checks run offline.

- **C07.** Two invented readings have probabilities 4/10 and 6/10. Each has two groups of equal size, so each
  leverage is one half. The two log odds and the offsets determine the line and its prediction at 31, outside the
  range of the readings. Sparse individual trials check the same association measures.
- **C13.** The six occupied intervals use the totals in the
  [worked check](../../../../docs/categorical-models-checks.md#c13). The allocation of 5, 10, 2, 5, 2 and 2 events
  was chosen to match the total of 26 and the given midpoint discrepancy. This is a check of the arithmetic alone.
  The deletion check compares a single Newton update with the log odds from the remaining counts. The subset
  coefficients, score and weighted residual sum of squares for eight synthetic groups use the independent 50-digit
  calculation in [OneStepTests.cs](../../Axiotypic.Statistics.Categorical.Tests/OneStepTests.cs). An orthogonal
  design gives a separate check of the penalty, offset and ordering. Complete enumeration checks the bounds.
- **C37.** The [synthetic injury table](#c09-synthetic-injury-table) gives the four fitted probabilities. The
  pooled two-proportion statistic checks the one-term score. The sum of the log binomial coefficients gives half
  the AIC difference between individual and grouped trials in every subset.

### Outstanding comparisons with the book

These checks leave the [source comparisons](../../Axiotypic.Statistics.Categorical.Tests/README.md#outstanding-source-comparisons)
open. C07 needs the original 23 flights and resolution of the printed slope error of 0.1073 versus 0.1082365216.
C13 needs the 200 original Chapman rows, their coding, deletion results, leading subset ranks and the intercepts
of −9.2559 and −9.21822. C37 needs the original grouped injury counts.

## C09 synthetic injury table

[`categorical_input.json`](categorical_input.json) counts 234 fictional occupants. The counts and
[`categorical_reference.json`](categorical_reference.json) are original work under the repository's MIT license. The
[manifest](categorical_manifest.json) records the version, source, permissions, conventions and comparison rules.
[CategoricalReferenceTests.cs](../CategoricalReferenceTests.cs) verifies the SHA-256 digest over UTF-8 with LF line
endings. The construction uses no random numbers, exclusions or offsets.

Use `C09-synthetic` for both the input manifest and the expected result. Reserve `C09` for the independently reviewed
book example. These two identifiers are deliberately incompatible. All eight synthetic cells are legal. The code checks
one keyed reading per profile, including the denominator, before calling Regression. The recorded Poisson fit uses a
rank tolerance of 10⁻¹³.

Run the check offline from the repository root with the SDK in `global.json`.

```shell
dotnet test --project numerics/test/Axiotypic.Statistics.Regression.Tests --filter-class Axiotypic.Statistics.Regression.CategoricalReferenceTests
```

Index rollover (A) and ejection (B) as no then yes, and severity (C) as less severe then severe. Use zero-based indices
with C varying fastest. The second reading gives the severe count and the total for each AB pair. Subtract the severe
count from its total to recover the other cell. Compare by key, including the level labels, before fitting.

### Reproduce the synthetic reference

Start with means `44, 11, 36, 27, 34, 17, 26, 39`. Add 2 where A + B + C is even and subtract 2 where it is odd. Summing
over any one axis cancels the changes. The observations and means therefore have the same margins for AB
`55, 63, 51, 65`, AC `80, 38, 60, 56` and BC `78, 28, 62, 66`.

Each parity group has a product of means of 525096, so the three-way log contrast is zero. The means
satisfy the score equations for independent Poisson counts under `[AB][AC][BC]`. With positive means and a full-rank
design, strict concavity gives a unique fit. The intercept, three main effects and three pairs give rank 7 and one
residual degree of freedom.

Fix the four AB totals and count a severe injury as the event. The fitted probabilities `1/5, 3/7, 1/3, 3/5` have log
odds `−log(4) + A log(2) + B log(3)`. The same margins satisfy the grouped binomial score equations. This fit has rank 3
and one residual degree of freedom.

For observed counts `n` and means `m`, both fits give Pearson X² = `Σ 4/m = 86848/65637` and deviance G² =
`2 Σ n log(n/m)` ≈ `1.336345908669788743955516129674454734`. To check G² with integers, set `z = (n − m)/(n + m)` in
each cell. Sum `4 n z^k / k` for odd powers 1 through 47, truncating each term toward zero at 40 decimal places after
exact division. The 192 terms lose less than 2e−38 in total. Since `|z| ≤ 0.1`, the omitted tail is at most
`4 × 234 × 0.1^49 / (49 × 0.99) < 2e−48`.

The test repeats the integer calculation and checks the final decimal before comparing either fit. For each profile,
divide its fitted severe count by the sum of its two fitted counts. The resulting probability must match the grouped
fit. Derive the trial counts from the observations, independently of the reference margins. Conditioning removes the log
masses of the four Poisson totals. For each observed total `N`, add `N log(N) − N − log(N!)` and compare their sum,
approximately −11.809848422134, to the Poisson log likelihood minus the grouped log likelihood.

Check counts, keys, ranks and degrees of freedom exactly. For fitted values, probabilities, X² and G² allow
`1e−10 + 1e−8 × |expected|`, which includes conversion to double precision. For G² add 5e−17 for rounding the reference
to 16 decimal places. Require each fitted margin to satisfy `|error| / max(1, target) ≤ 1e−9`.

### Verify the book example separately

The synthetic test makes no claim about the measurements in Christensen,
[third edition](https://doi.org/10.1007/978-3-031-69038-9) (2025), Example 3.2.4. Keep the book and unapproved readings
outside the repository.

For `C09`, follow the [source review rules](../../../../docs/numerical-validation.md#where-real-data-comes-from). Record
the source coordinates, access date, permission and independent reviewer before admitting a file. Use the original
measurement unit and check the inclusion rules. Rollover and ejection define the four profiles in the order above. Count
severe as the second severity level. The book check must reconcile a grand total of 820, eight cells and all twelve pair
margins. A successful run on the fictional occupants cannot complete this review.

1. Confirm permission for the measurements and record the source, version, date, license and checksum. Compare two
   independent readings by cell key against each other and all printed totals. Have another reviewer verify every entry
   against the source.
2. Verify the unit counted, exclusions, level order, severe event and AB denominators. Solve the zero three-way contrast
   with all pair margins fixed. Compare all means, margins, rank, residual degrees of freedom, X² and G² with the
   Poisson fit. Repeat from margins (§3.3) and matrix columns (§10.5), then compare grouped probabilities and G² with
   fixed AB totals (§11.1).
3. Allow half a unit in the last printed digit only for a single rounding. Trace intermediate rounding separately.
   Record discrepancies, inputs and conventions and keep the comparison open until a reviewer resolves each difference.

## Check the values

Install the version of R that `renv.lock` names, and then [renv](https://rstudio.github.io/renv/):

```shell
Rscript -e 'install.packages("renv", repos = "https://cloud.r-project.org")'
```

Run everything else from this directory. This installs the locked packages in `renv/`, which Git ignores:

```shell
Rscript -e 'renv::load()' -e 'renv::restore(prompt = FALSE)'
```

Then compare the files with new results:

```shell
Rscript linear_models.R --check
Rscript mixed_models.R --check
Rscript robust_errors.R --check
Rscript real_data.R --check
Rscript gaussian_mixed.R --check
```

These checks leave the files unchanged. They list each difference and then fail. A script stops if R or a package does
not have the locked version, or if R gives a warning. The last script downloads three files from NIST and checks their
SHA-256 hashes before it reads the measurements.

The check allows for rounding, which differs between processors and between linear algebra libraries:

| Values | Largest difference allowed |
| --- | --- |
| `linear_models.json` | 5e-13 |
| `robust_errors.json` | 5e-12 |
| `mixed_models.json`, except the next two rows | 5e-10 |
| `curvatureCovariance` in `mixed_models.json` | 1e-8 |
| Satterthwaite degrees of freedom in `mixed_models.json` | 5e-7 |
| Coefficients and standard errors in `real_data.json` | 5e-13 standard errors |
| Deviance and log likelihood in `real_data.json` | 5e-13 of the value |
| Everything else in `real_data.json` | None |
| `mixed_models_julia.json` | [Limits for both programs](#small-sample-tests-of-mixed-models) |
| Binary mixed models on individual trials | [Limits for both programs](#precision-and-approximation-error) |
| Gaussian mixed models on NIST data | [Limits for both programs](#gaussian-mixed-models) |
| Poisson mixed models on published counts | [Limits for both programs](#poisson-mixed-models) |

The likelihood of a mixed model is nearly flat at its maximum, so a search that only compares likelihoods stops at a
point that can change with the platform. `mixed_models.R` therefore ends each search with a Newton step. Every tolerance
in the .NET tests is at least ten times the difference allowed here.

To compare `real_data.json` with mpmath, install [uv](https://docs.astral.sh/uv/) and use the locked packages of the
Numerics tests:

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked check_real_data.py
```

## Standard errors of counts

Each binomial and Poisson fit in `mixed_models.json` has two covariance matrices of the coefficients.

| Field | Formula |
| --- | --- |
| `covariance` | The one of `lme4` with `use.hessian = FALSE`, which takes the group variances as known |
| `curvatureCovariance` | From the second derivatives of the deviance of `lme4`, for the group factors and the coefficients together |

`lme4` can calculate the second itself, with `use.hessian = TRUE`. It takes differences with one step. The script uses
`numDeriv`, which combines several steps. Second derivatives lose more digits than the rest of the file, so `--check`
allows 1e-8. The .NET tests allow 1e-7.

Two more cases have a singular fit. In `binomialCorrelationOne`, the intercept and the slope of a school have a
correlation of 1. In `poissonNoSlopeVariance`, the slope has no variance. As for the
[small-sample tests](#small-sample-tests-of-mixed-models), the script holds the factor at its limit of zero, and it takes
the derivatives for the others.

`glmmTMB` has only the second formula, and MixedModels.jl only the first. So `binary_mixed.json` and `count_mixed.json`
have a `covariance` for `glmmTMB` alone. The .NET tests allow a difference of 1e-6 in the first and 2e-7 in the second.

## Errors of group effects

`firstGroupErrors` holds the conditional standard deviations that `ranef` gives for the first level of each group.
`lme4` [takes the estimates as known](https://search.r-project.org/CRAN/refmans/lme4/html/ranef.html), as this library
does. `glmmTMB` adds the uncertainty of the estimates. In a Poisson fit with 16 groups it gave 0.203 where `lme4` gave
0.126, so it is no reference for these values.

## Published datasets

`real_data.json` holds these datasets as their publications print them. The values were typed from scans of the original
pages, not copied from an R package. The scans were read on 24 December 2026.

| Dataset | Source and scan | Fit | What it tests |
| --- | --- | --- | --- |
| `smallpoxHampstead` | [Review of Grieve (1873)](https://doi.org/10.1097/00000441-187301000-00038), pages 222-224. [Scan](https://zenodo.org/records/1679615) | Deaths among 6,221 cases, by sex, vaccination and age | Grouped counts and an interaction |
| `typhoidOfficers` | [Crombie (1902)](https://doi.org/10.1016/s0140-6736(01)41591-1), Tables II, III and V. [Scan](https://zenodo.org/records/1974790) | Whether each of 187 officers caught typhoid, by inoculation and age | A yes or no response, and a factor with three levels |
| `smallpoxIndia` | [Milnes (1897)](https://doi.org/10.2307/2979712), Table VII. [Scan](https://zenodo.org/records/2213683) | Deaths among cases, by calendar year | Unequal numbers of trials, a count of zero, and a predictor far from zero |
| `smallpoxEgypt` | Milnes (1897), Table VIII. The same scan | Admissions, by year | An exposure |
| `yeastCells` | [Student (1907)](https://doi.org/10.2307/2331633), pages 356-357. [Scan](https://zenodo.org/records/1620891) | Cells in each of 1,600 squares, by distribution | A factor with four levels, and many zeros |
| `alphaParticles` | [Rutherford and Geiger (1910)](https://doi.org/10.1080/14786441008636955), page 701. [Scan](https://zenodo.org/records/1430880) | Intervals with each number of particles, by experiment | An offset that is not an exposure, and an interaction with a number |

**License.** Zenodo marks each scan CC0 1.0. That mark is the claim of the person who uploaded it, and some of the scans
have a cover page with the terms of JSTOR or a publisher. This directory holds only numbers from the tables, not the
scans. The file repeats the source, the date and the license mark beside each dataset.

| Publication | Authors, with the year of death |
| --- | --- |
| American Journal of the Medical Sciences, 1873 | Robert Grieve, 1906. The reviewer signs only as D. F. C. |
| The Lancet, 1902 | Alexander Crombie, 1906 |
| Journal of the Royal Statistical Society, 1897 | Alfred Milnes, 1921 |
| Biometrika, 1907 | Student, the pen name of William Sealy Gosset, 1937 |
| Philosophical Magazine, 1910 | Ernest Rutherford, 1937, and Hans Geiger, 1945. A note to the article is by Harry Bateman, 1946 |

**Second reading.** Each table was read twice from the images of the pages. The second reading was made without the first,
and the two agreed in every cell, including the badly printed digit below.

**Checks on the values.** `real_data.R` stops if a table disagrees with the totals, means or rates that its publication
prints. These checks cannot catch every error:

| Dataset | What the script compares | What can still pass |
| --- | --- | --- |
| `smallpoxHampstead` | Cases and deaths by sex and by vaccination, and six of the eight percentages | Errors in several cells that keep all of these |
| `typhoidOfficers` | The totals of each table, the percentage in each row, and the table that adds two of the others | Errors in several cells that keep all of these. Nothing checks the age bands |
| `smallpoxIndia` | The totals of cases and deaths | Any errors that cancel, such as two rows exchanged. Nothing checks the years |
| `smallpoxEgypt` | Two rates in each row | This is the weakest check, because no totals are printed. An error of one in some admissions passes. So does a small error in a strength: up to 6 percent, depending on the year, and up to 21 percent in 1882. Nothing checks the years |
| `yeastCells` | The number of squares, the mean and two moments | In distribution IV, one square moved from 3 cells to 2, or from 6 to 7. In the others, no change to only two of the numbers |
| `alphaParticles` | The intervals and particles in each experiment, and the sum of each column | Errors in at least six cells that keep all of these |

In several places, the publication does not agree with itself or is hard to read:

- The review of Grieve prints 7.8 percent for 87 deaths in 1,210 cases, and 13.35 percent for 153 in 1,154. The correct
  figures are 7.19 and 13.26. The numbers of cases and deaths agree with all eight totals that the review gives.
- Crombie prints 32.3 percent for 34 cases among 102 officers, and 33.1 for 28 among 85. The correct figures are 33.3
  and 32.9, which Table I gives. Table IV also prints 27.7 percent for 9 of 33, which is 27.3. The numbers agree with
  the totals of every table, and with the percentages in the 17 rows of Tables II, III and V. The script compares
  Table IV by its counts only.
- The first year of Table VIII looks like 1832 in the scan. It is read as 1882, because the next rows run from '83 to
  '89. Nothing in the script checks the years.
- One digit of the strength in Egypt in 1885 is badly printed. It is read as 9,593. Of the ten numbers that it could be,
  this is the only one that gives both printed rates when they are rounded.
- Student prints 1.3574 for the third moment of distribution II, and the counts give 1.3572. A wrong count that kept the
  number of squares, the mean and the second moment would change it by at least 0.015.

**Tolerance.** In the units of the table above, mpmath showed that every result of `glm` was within 5.1e-14 of the exact
one. `--check` allows about ten times that, 5e-13, and the .NET tests allow ten times more, 5e-12. Both were set before
the first comparison with the library.

**Platforms.** The script gives `glm` two fits in a form that loses fewer digits. The yeast has a weight for each number
of cells, not a row for each square. The years in India count from 1887, and the script converts the results to
calendar years. The .NET tests use the 1,600 rows and the calendar years. With OpenBLAS, MKL, BLIS and the reference
BLAS on Linux, every result was within 1.1e-13 of the exact one.

## Binary mixed models

[BinaryMixedModelTests](../BinaryMixedModelTests.cs) fits a logistic regression to individual decisions. Each
participant has a random intercept, so their baseline probability can differ from that of other participants.
The models check the fitting method and do not attempt to reproduce the authors' analyses.

| Dataset | File from the authors | Participants | Trials each | Response of 1 | Predictor of 1 |
| --- | --- | ---: | ---: | --- | --- |
| `factory` | [Active avoidance](https://doi.org/10.5281/zenodo.13745011), `extractedData.csv` | 279 | 4 | Chose the active option | The possible loss exceeded the cost of acting |
| `faces` | [Attention to emotional faces](https://doi.org/10.5281/zenodo.20373275), `Master_Accuracy_Trials.csv` | 35 | 390 | Correct answer | Main task, with the control task as the reference |

Both deposits use [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Each entry in `binary_mixed.json` credits
the authors, identifies the version and records the download date, SHA-256 checksum and changes. The script checks
the checksum before it reads the file.

The first fit uses factory trials 0 through 3. After dropping five rows marked `noResponse`, each participant has one
decision per trial. The second fit uses all 120 control and 270 main trials per person, across all emotions. R fits
the original rows. For each participant, in order of first appearance, the file records the number of zeros and ones
at each predictor value. Julia and .NET expand the counts into individual trials. Treating them as grouped counts
would change the log likelihood.

### Precision and approximation error

The likelihood averages the probability of each participant's responses over their possible intercepts. The Laplace
method replaces the curve under that integral with a scaled normal curve that matches its height and curvature at the
peak. With few observations per person, the shape away from the peak can matter.

Both engines maximize the Laplace approximation to the log likelihood. R takes a final Newton step using the gradient
from `glmmTMB`. Julia estimates the fixed effects and the group standard deviation together (`fast=false`, `nAGQ=1`).
The tests compare both coefficients, the variance of the intercepts, the first participant's fitted deviation from
the population intercept and the log likelihood.

With two Julia optimizers (`LN_BOBYQA` and `LN_NEWUOA`) and stopping tolerances of 1e-10 and 1e-11 on the deviance,
the largest differences from R were below 3e-7 for the parameters and fitted deviation and 4e-10 for the log
likelihood. We set these absolute limits before comparing with .NET. Both the Julia script and the tests check
agreement between engines first.

| Comparison | Parameters and fitted deviation | Log likelihood |
| --- | ---: | ---: |
| R against its file | 1e-8 | 1e-9 |
| Julia against its file or R | 1e-6 | 1e-9 |
| .NET against each engine | 1e-5 | 1e-8 |

R also records the [covariance of the coefficients](#standard-errors-of-counts), with a limit of 1e-8 against its file and
1e-6 for .NET.

For the four factory choices per person, the Laplace approximation **underestimates the log likelihood by 0.096341**
at the parameters that R fitted.

| Calculation at the same parameters | Log likelihood |
| --- | ---: |
| Laplace | -576.363004770 |
| R integration | -576.266663875 |
| Julia quadrature | -576.266663875 |

For each person, R multiplies the four probabilities of the observed choices and integrates over the normal
distribution of the random intercept. It requests a relative error of 1e-13 for each integral and adds their logs.
Julia uses adaptive Gauss-Hermite quadrature. The sums with 21 and 41 points must agree within 1e-10, and the
41-point result must agree with R within 1e-9. Keeping the parameters fixed isolates the error in the likelihood.
This comparison does not measure how far the estimates would move if we maximized the integral.

### Check the binary fits

Restore the [R packages](#check-the-values) and install the Julia version in [the manifest](Binary/Manifest.toml).
Download the two CSV files linked above into one directory outside the repository. Keep their original names and line
endings. Run these commands from `ReferenceValues`, with `BINARY_DATA` set to the directory of the downloads.

```shell
Rscript binary_mixed.R --check
julia --project=Binary -e 'using Pkg; Pkg.instantiate()'
julia --project=Binary Binary/fit.jl --check
```

Julia needs only the committed JSON file from R. To regenerate both files, omit `--check` and run R first.

## Gaussian mixed models

Use the Julia version in `Manifest.toml`. The first command installs the locked packages. The second checks the fits.

```shell
julia --startup-file=no --project=. -e 'using Pkg; Pkg.instantiate()'
julia --startup-file=no --project=. gaussian_mixed.jl --check
```

To regenerate both files, run `Rscript gaussian_mixed.R` first, then
`julia --startup-file=no --project=. gaussian_mixed.jl`. Julia reads the rows in the R file and checks the fits against
R before it writes its own results. The .NET tests check the two sets of results against each other before they compare
the library with each one.

NIST gives no separate license in these files. We follow the [rule for NIST data](../../../../docs/numerical-validation.md#licensing).
Each entry records the source URL, the retrieval date and the checksum that identifies the version. The script keeps
the decimal places in each published response after subtracting a constant to reduce rounding error.

| NIST measurements | Response and groups | Fit in R |
| --- | --- | --- |
| [Mass calibration](https://www.itl.nist.gov/div898/handbook/mpc/section3/mpc3521.htm), 217 rows | Check standard value plus 19.5. Each of 14 years has one or two observed half-years. The 24 half-years have 1 to 36 readings each. | `nlme`, with random intercepts for year and half-year within year |
| [Resistivity](https://www.itl.nist.gov/div898/handbook/mpc/section6/mpc6111.htm), 300 rows | Daily average minus 100. Each of five probes measures each of five wafers on six days in each of two runs. | `lme4`, with crossed random intercepts for wafer and probe and a fixed difference between runs |
| [Resistance](https://www.itl.nist.gov/div898/strd/anova/SiRstv.dat), 25 rows | Resistance minus 196. Each of five instruments has five readings. | `lme4`, with a random intercept for instrument |

The first two fits use restricted maximum likelihood (REML). For the crossed fit, R also checks the estimates by
analysis of variance. The likelihood changes little near its maximum. With `minqa::bobyqa`, the wafer variance differed
from the direct calculation by about 1.22e-5 of its value. The difference was below 3e-7 for the default optimizer in
`lme4` and below 1.1e-6 for Julia.

The instrument fit uses maximum likelihood. The sum of squares between instruments divided by five is 0.01022925232.
It is less than the within-instrument mean square, 0.010831828. The unconstrained estimate of the instrument variance
is their difference divided by five, so the fit must return zero. REML would divide the first sum by four and give a
positive variance.

**Tolerances.** Each limit is a fraction of the absolute reference value. The scripts and the comparison between
engines use the same limits. The .NET fits allow ten times as much. Zero must match exactly. We set these limits from
the differences between the two programs before comparing the library with either one.

| Results | Largest relative difference, rounded up | Limit |
| --- | --- | --- |
| All results for instruments | 1.5e-15 | 1e-12 |
| Log likelihood for the other fits | 7.2e-13 | 1e-10 |
| Group variances and standard errors for the crossed fit | 1.4e-6 | 2e-5 |
| Remaining coefficients, standard errors, variances and first fitted values | 1.8e-8 | 1e-7 |

## Small-sample tests of mixed models

With few groups, the usual standard errors of a mixed model can be too small. The Kenward-Roger method adjusts them, the
degrees of freedom and the scale of joint F tests. The Satterthwaite method adjusts only the degrees of freedom. In R,
`pbkrtest` and `lmerTest` make these tests from a fit by `lme4`. MixedModelsSmallSample.jl makes them from a fit by
MixedModels.jl, and shares no code with the R packages. The fits are less independent than the tests, because Douglas
Bates is an author of both `lme4` and MixedModels.jl.

| Model | Data | Why it is here |
| --- | --- | --- |
| Correlated slopes | Synthetic scores from 16 schools of unequal size | The adjustment changes the standard errors |
| Uncorrelated slopes | The same scores | The same, with two variances and no covariance. The Satterthwaite tests use maximum likelihood |
| Crossed readers | 96 scores by five readers across the schools | Two kinds of group, three coefficients, and a joint test of two of their combinations |
| Mass calibration | [NIST](#gaussian-mixed-models) | Real data with groups of unequal size. The one standard error rises by 1% |
| Resistivity | [NIST](#gaussian-mixed-models) | Balanced data, for which the method must leave the standard errors as they were |
| Singular fits | Four sets of scores with a group variance of zero or a correlation of 1 | The Kenward-Roger tests must still work. Only R has these |

Set up R and Julia as described above. Then run these commands from this directory:

```shell
Rscript mixed_models.R --check
julia --startup-file=no --project=. mixed_models.jl --check
```

To regenerate the files, run both without `--check`, in that order. Julia compares its results with those from R before
it writes. The .NET tests repeat that comparison before they compare the library with each program.

- **Offset.** MixedModels.jl has no offset term, so the script subtracts the offset from the response.
- **Information.** Both methods need the uncertainty of the estimated variances. It can come from the expected curvature
  of the likelihood or from the curvature at the data. The library and the R packages use the first for Kenward-Roger
  and the second for Satterthwaite. The Julia package uses the second for both unless told otherwise, so the script
  passes `ExpectedFIM()` for Kenward-Roger. On these models that choice moves some degrees of freedom by up to 10%.
- **Singular fits.** `mixed_models.R` holds a variance at its limit of zero, checks that the likelihood falls when it
  rises, and finds the maximum for the others. These four cases compare R with the library only, in
  [SingularMixedModelTests](../SingularMixedModelTests.cs).
- **Joint tests.** The package's own `small_sample_ftest` divides by the unadjusted covariance, as its documentation
  says. `pbkrtest` and the library divide by the adjusted one, as Kenward and Roger (1997) do. The two statistics differ
  by up to 3.3% here. The script therefore calculates the statistic itself, from the adjusted covariance, degrees of
  freedom and scaling that the package gives.

**Tolerances.** Each limit is a fraction of the reference value. We set the limits from the differences between the two
programs before the first comparison with the library, which may differ by ten times as much. R also records p-values.
Their limit for the library is an absolute 2e-6.

| Results | Largest relative difference between programs, rounded up | Limit |
| --- | --- | --- |
| Satterthwaite degrees of freedom of the joint test for resistivity | 3.8e-5 | 1e-4 |
| Variance of the intercept for resistivity | 9.5e-7 | 5e-6 |
| Everything else | 5.7e-8 | 2e-7 |

The resistivity data are balanced, so an analysis of variance gives the exact values behind the first two rows. The
degrees of freedom are 5.9733703. R is off by a relative 4.0e-5, because `lmerTest` estimates second derivatives
numerically, and Julia by 2.7e-6. The variance is 1.6942140. R is off by 8e-8 and Julia by 1.0e-6.

## Poisson mixed models

Both scripts read the [published tables](#published-datasets) in `real_data.json`. Each table has its citation, scan,
retrieval date and license there. The scripts and the .NET tests each build the observations from the table.

- In `smallpoxHampstead`, the response is the number of deaths. The log of the number of cases is an offset. Doubling
  the number of cases doubles the expected deaths at the same rate. Vaccination has one coefficient, with no vaccination
  as the reference. The intercept varies across the four combinations of sex and age. This Poisson fit checks the offset.
  The binomial fit above accounts for the upper bound on deaths.
- In `alphaParticles`, each of the 2,608 intervals contributes its particle count, including zero. The intercept varies
  across the four experiments. The estimated variance between experiments on the log scale is about 0.00045. The test
  checks that the solver does not round this small variance to zero.

Both engines use the log link and the Laplace approximation to integrate out the group effects. In MixedModels.jl,
`fast=false` puts the fixed effects in the outer search and `nAGQ=1` selects Laplace. The scripts report each group's
most likely deviation from the intercept, called its mode, in order of first appearance.

Use the R setup above and the Julia version in `Manifest.toml`. Run these commands from this directory to install the
locked Julia packages and pipe the fits to R.

```shell
julia --startup-file=no --project=. -e 'using Pkg; Pkg.instantiate()'
julia --startup-file=no --project=. count_mixed.jl | Rscript count_mixed.R --check
```

R requires the engines to agree before it checks or writes the file. The .NET tests repeat that check before comparing
each fit with both engines. These absolute limits were set from the differences between engines before the first .NET
comparison. The check on a repeat run uses the same limits as the comparison between engines.

| Quantity | Largest difference between engines, rounded up | Limit between engines | Limit for .NET |
| --- | --- | --- | --- |
| Fixed coefficients and group modes | 2.6e-7 | 1e-6 | 1e-5 |
| Group variance | 5e-9 | 2e-8 | 2e-7 |
| [Covariance of the coefficients](#standard-errors-of-counts) | Only `glmmTMB` has it | 2e-8, for a repeat run | 2e-7 |
| Log likelihood | 1.9e-10 | 1e-9 | 1e-8 |

The largest difference was in the intercept for the particle counts. Near the maximum, the log likelihood changes
little as the intercept moves. To check the effect of the search, we repeated both R fits with `optim`, method `BFGS`
and `reltol = 1e-13`. The largest difference from Julia fell to 7.6e-8 for the coefficients and 6.4e-12 for the log
likelihood. The file uses the default optimizer of `glmmTMB`.

## Update the values

Edit a script and run it without `--check`. With nothing changed, it should leave its file as it was, apart from the
last digits on another platform.

To move to newer packages, change the date in the repository URL in `renv.lock`, and then run:

```shell
Rscript -e 'renv::load()' -e 'renv::update(prompt = FALSE)' -e 'options(renv.lockfile.version = 1)' \
  -e 'renv::snapshot(packages = c("codetools", "glmmTMB", "jsonlite", "lme4", "lmerTest", "nlme", "pbkrtest", "renv", "sandwich"), prompt = FALSE)'
```

Run the checks next, and explain any value that moved before you write the files. Commit `renv.lock` and the JSON
together. They record the versions of R and the packages.

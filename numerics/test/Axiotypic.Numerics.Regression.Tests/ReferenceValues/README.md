# Reference values

The Regression tests compare their results with the JSON files in this directory. R and Julia scripts write them. The
.NET build and tests only read the files, so they need neither R nor Julia. The F# examples
[`logistic-regression.fsx`](../../../../docs/logistic-regression.fsx) and
[`poisson-regression.fsx`](../../../../docs/poisson-regression.fsx) read `linear_models.json` too.

| Script | Writes | Contents |
| --- | --- | --- |
| `linear_models.R` | `linear_models.json` | A logistic and a Poisson regression from R's `glm`, with Wald, likelihood ratio and score tests, and the F statistics of a [Freedman-Lane permutation test](https://doi.org/10.1080/07350015.1983.10509354) from `lm`. |
| `mixed_models.R` | `mixed_models.json` | Gaussian, binomial and Poisson mixed models from [lme4](https://lme4.github.io/lme4/), and small-sample tests from [lmerTest](https://doi.org/10.18637/jss.v082.i13) and [pbkrtest](https://hojsgaard.github.io/pbkrtest/). |
| `robust_errors.R` | `robust_errors.json` | Standard errors for unequal variance and for groups, from [sandwich](https://zeileis.codeberg.page/sandwich/), with t, F, normal and chi-squared tests, for a Gaussian fit, one with an offset and no intercept, a logistic and a Poisson fit. |
| `real_data.R` | `real_data.json` | Six [published datasets](#published-datasets), with logistic and Poisson regressions from `glm`. |
| `check_real_data.py` | Nothing | Compares `real_data.json` with fits that mpmath makes to 50 digits. |
| `binary_mixed.R` | `binary_mixed.json` | Two [binary mixed models](#binary-mixed-models) from `glmmTMB`, with a numerical integral for the smaller groups. |
| `Binary/fit.jl` | `binary_mixed_julia.json` | Independent fits from MixedModels.jl and a second calculation of the integral. |

The data in the first three files are synthetic, and each script makes its own. The C# tests repeat the same numbers or
formulas, except that those of `robust_errors.json` read the data from the file. lme4, lmerTest, pbkrtest and sandwich
use the GPL. The scripts run them, and this directory holds none of their code or data.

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
```

This writes nothing. It lists each difference and then fails. A script stops if R or a package does not have the
locked version, or if R gives a warning.

The check allows for rounding, which differs between processors and between linear algebra libraries:

| Values | Largest difference allowed |
| --- | --- |
| `linear_models.json` | 5e-13 |
| `robust_errors.json` | 5e-12 |
| `mixed_models.json`, except the next row | 5e-10 |
| Satterthwaite degrees of freedom in `mixed_models.json` | 5e-7 |
| Coefficients and standard errors in `real_data.json` | 5e-13 standard errors |
| Deviance and log likelihood in `real_data.json` | 5e-13 of the value |
| Everything else in `real_data.json` | None |

The likelihood of a mixed model is nearly flat at its maximum, so a search that only compares likelihoods stops at a
point that can change with the platform. `mixed_models.R` therefore ends each search with a Newton step. Every tolerance
in the .NET tests is at least ten times the difference allowed here.

To compare `real_data.json` with mpmath, install [uv](https://docs.astral.sh/uv/) and use the locked packages of the
Numerics tests:

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked check_real_data.py
```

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

## Update the values

Edit a script and run it without `--check`. With nothing changed, it should leave its file as it was, apart from the
last digits on another platform.

To move to newer packages, change the date in the repository URL in `renv.lock`, and then run:

```shell
Rscript -e 'renv::load()' -e 'renv::update(prompt = FALSE)' -e 'options(renv.lockfile.version = 1)' \
  -e 'renv::snapshot(packages = c("codetools", "glmmTMB", "jsonlite", "lmerTest", "pbkrtest", "renv", "sandwich"), prompt = FALSE)'
```

Run the checks next, and explain any value that moved before you write the files. Commit `renv.lock` and the JSON
together. They record the versions of R and the packages.

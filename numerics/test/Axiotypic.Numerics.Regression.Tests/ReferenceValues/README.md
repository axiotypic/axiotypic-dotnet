# Reference values

The Regression tests compare their results with the JSON files in this directory. R scripts write them. The .NET build
and tests only read the files, so they do not need R. The F# examples
[`logistic-regression.fsx`](../../../../docs/logistic-regression.fsx) and
[`poisson-regression.fsx`](../../../../docs/poisson-regression.fsx) read `linear_models.json` too.

| Script | Writes | Contents |
| --- | --- | --- |
| `linear_models.R` | `linear_models.json` | A logistic and a Poisson regression from R's `glm`, with Wald, likelihood ratio and score tests, and the F statistics of a [Freedman-Lane permutation test](https://doi.org/10.1080/07350015.1983.10509354) from `lm`. |
| `mixed_models.R` | `mixed_models.json` | Gaussian, binomial and Poisson mixed models from [lme4](https://lme4.github.io/lme4/), and small-sample tests from [lmerTest](https://doi.org/10.18637/jss.v082.i13) and [pbkrtest](https://hojsgaard.github.io/pbkrtest/). |
| `robust_errors.R` | `robust_errors.json` | Standard errors for unequal variance and for groups, from [sandwich](https://zeileis.codeberg.page/sandwich/), with t, F, normal and chi-squared tests, for a Gaussian fit, one with an offset and no intercept, a logistic and a Poisson fit. |

All data are synthetic. Each script makes its own. The C# tests repeat the same numbers or formulas, except that those of
`robust_errors.json` read the data from the file. lme4, lmerTest, pbkrtest and sandwich use the GPL. The scripts run
them, and this directory holds none of their code or data.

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

The likelihood of a mixed model is nearly flat at its maximum, so a search that only compares likelihoods stops at a
point that can change with the platform. `mixed_models.R` therefore ends each search with a Newton step. Every tolerance
in the .NET tests is at least ten times the difference allowed here.

## Update the values

Edit a script and run it without `--check`. With nothing changed, it should leave its file as it was, apart from the
last digits on another platform.

To move to newer packages, change the date in the repository URL in `renv.lock`, and then run:

```shell
Rscript -e 'renv::load()' -e 'renv::update(prompt = FALSE)' -e 'options(renv.lockfile.version = 1)' \
  -e 'renv::snapshot(packages = c("jsonlite", "lmerTest", "pbkrtest", "renv", "sandwich"), prompt = FALSE)'
```

Run the checks next, and explain any value that moved before you write the files. Commit `renv.lock` and the JSON
together. They record the versions of R and the packages.

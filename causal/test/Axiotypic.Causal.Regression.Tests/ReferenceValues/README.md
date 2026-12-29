# Reference values

`tutoring.json` holds the answers that a frequentist fit of the [tutoring example](../../../../docs/causal-modeling.md)
must reproduce. `tutoring.R` writes it. The .NET build and tests do not need R.

The data are 200 synthetic students in four groups. The question is how much the probability of passing would change if
every student had tutoring, compared with none. Each level of prior attainment has 100 students, so each has a weight of
one half.

## What the file holds

| Field | Contents |
| --- | --- |
| `data` | The number of students in each group, and how many passed |
| `exact` | The answers as fractions, from whole-number arithmetic on the counts |
| `glm` | The same answers from R's `glm`, with the predictions averaged by hand |
| `marginaleffects` | The same answers from the [marginaleffects](https://github.com/vincentarelbundock/marginaleffects) package |

| Answer | Fraction | Decimal |
| --- | --- | --- |
| Probability of passing without tutoring | 9/20 | 0.45 |
| Probability of passing with tutoring | 3/5 | 0.60 |
| Difference | 3/20 | 0.15 |
| Variance of the difference | 173/32,000 | 0.00540625 |

The standard error is the square root of the variance, 0.0735272. It treats the two weights as fixed.

**Why fractions exist.** The intercept, tutoring, prior attainment and their interaction let the model fit all four
observed proportions exactly. The variance is the sum of `p (1 - p) / n` over the groups, divided by four.

**Compare with the fractions.** They have no error. The other two fields show that ordinary software gives the same
answers. The script stops if either differs from the fractions by more than these limits, which were set before the
first run:

| Values | Largest difference allowed |
| --- | --- |
| Standard error from marginaleffects, which uses numerical derivatives | 1e-9 |
| Everything else from `glm` and marginaleffects | 1e-12 |

## Check the values

Install the version of R that `renv.lock` names, and then [renv](https://rstudio.github.io/renv/):

```shell
Rscript -e 'install.packages("renv", repos = "https://cloud.r-project.org")'
```

Run everything else from this directory. This installs the locked packages in `renv/`, which Git ignores:

```shell
Rscript -e 'renv::load()' -e 'renv::restore(prompt = FALSE)'
```

Then compare the file with new results, which leaves it unchanged:

```shell
Rscript tutoring.R --check
```

The check allows the differences in the table above, and none in the data or the fractions. The script stops if R or a
package does not have the locked version, or if R gives a warning. To write the file again, leave out `--check`.

To move to newer packages, change the date in the repository URL in `renv.lock`, and then run:

```shell
Rscript -e 'renv::load()' -e 'renv::update(prompt = FALSE)' -e 'options(renv.lockfile.version = 1)' \
  -e 'renv::snapshot(packages = c("marginaleffects", "jsonlite", "renv"), prompt = FALSE)'
```

Write the file again, and commit it with `renv.lock`.

## Gaussian scores

These twelve synthetic scores were written for this repository on 2026-12-28 and are covered by its MIT license.
Each observation is one student's exam score in points. The model includes an intercept, tutoring, prior attainment
and their interaction. Least squares therefore fits each cell mean exactly.

| Prior attainment | Without tutoring | With tutoring | Difference | Weight |
| --- | --- | --- | ---: | ---: |
| Lower | 38, 42 (mean 40) | 46, 54, 48, 52, 49, 51 (mean 50) | 10 | 8/12 |
| Higher | 67, 73 (mean 70) | 64, 68 (mean 66) | −4 | 4/12 |

The mean without tutoring is `(2 × 40 + 70) / 3 = 50`. With tutoring it is `(2 × 50 + 66) / 3 = 166/3`.
The mean difference is `(2 × 10 − 4) / 3 = 16/3` points. Averaging the two differences equally would give 3.

The within-cell sums of squared residuals are 8, 42, 18 and 8. Pooling gives a variance of `76 / (12 − 4) = 9.5`.
The four cell means are independent under the model. With fixed weights, the variance of the difference is
`9.5 × ((2/3)² × (1/2 + 1/6) + (1/3)² × (1/2 + 1/2)) = 209/54`. Use 8 residual degrees of freedom for the t interval.

### Reproduce the least-squares reference

Run this block in base R 4.6.2. The test uses a centered and scaled treatment in C# and raw treatment codes in F#.
R uses raw codes and checks the contrast against the fitted coefficient covariance. The absolute tolerance of
`1e-10` was chosen before either fit to allow for rounding in the two least-squares solves and the t quantile.
The .NET tests use the recorded values and need no R installation.

```r
options(warn = 2, digits = 16)
students <- data.frame(
  prior = rep(c(0, 1), c(8, 4)),
  tutoring = rep(c(0, 1, 0, 1), c(2, 6, 2, 2)),
  score = c(38, 42, 46, 54, 48, 52, 49, 51, 67, 73, 64, 68)
)
fit <- lm(score ~ tutoring * prior, data = students)
without <- transform(students, tutoring = 0)
with_tutoring <- transform(students, tutoring = 1)
control <- predict(fit, without)
treated <- predict(fit, with_tutoring)
design <- function(rows) model.matrix(delete.response(terms(fit)), rows)
contrast <- colMeans(design(with_tutoring) - design(without))
error <- sqrt(drop(contrast %*% vcov(fit) %*% contrast))
difference <- mean(treated - control)
limits <- difference + qt(c(0.025, 0.975), df.residual(fit)) * error
stopifnot(df.residual(fit) == 8, abs(error^2 - 209 / 54) < 1e-10)
c(control = mean(control), treated = mean(treated), difference = difference,
  standard_error = error, lower = limits[1], upper = limits[2])
```

| Quantity | R result |
| --- | ---: |
| Control mean | 50.00000000000002 |
| Treated mean | 55.333333333333336 |
| Mean difference | 5.333333333333314 |
| Standard error | 1.9673256899584162 |
| Lower 95% confidence limit | 0.7966721569958164 |
| Upper 95% confidence limit | 9.86999450967081 |

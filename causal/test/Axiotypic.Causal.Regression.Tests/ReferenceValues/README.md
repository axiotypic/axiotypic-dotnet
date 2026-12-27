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

**Why fractions exist.** The model has one coefficient for each group, so its fitted probabilities are the four observed
proportions. The variance is the sum of `p (1 - p) / n` over the groups, divided by four.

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

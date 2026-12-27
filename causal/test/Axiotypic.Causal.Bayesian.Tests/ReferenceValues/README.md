# Reference values

`tutoring.json` holds the posterior summaries that a Bayesian fit of the
[tutoring example](../../../../docs/causal-modeling.md) must reproduce. `tutoring.R` calculates them by numerical
integration, with no random draws. The .NET build and tests do not need R.

The [frequentist reference](../../Axiotypic.Causal.Regression.Tests/ReferenceValues/README.md) describes the data and the
question. The model is a logistic regression with four coefficients: an intercept, tutoring, prior attainment and their
product. Each has an independent normal prior with mean 0 and standard deviation 2.

## What the file holds

| Field | Contents |
| --- | --- |
| `data` | The number of students in each group, and how many passed |
| `coefficients`, `prior` | The names of the coefficients in R, and the prior that they share |
| `difference` | The posterior mean of the difference in probability, 0.127738, an estimated bound on its error and the posterior standard deviation |
| `differenceSquared` | The same for the square of the difference, whose mean is 0.0214596 |
| `comparison` | How far a sampled summary may be from the reference |

The posterior mean is below the 0.15 of the frequentist fit because the priors pull the coefficients toward zero.

**No interval.** The file has no endpoints of a credible interval. An endpoint of sampled draws needs a standard error of
its own before a comparison means anything.

## Compare a sampled summary

1. Calculate the mean of the difference, or of its square, over the draws.
2. Divide the standard deviation of that quantity by the square root of its effective sample size to get its Monte
   Carlo standard error.
3. Take the square root of the sum of the squares of that error and `meanBound`. This treats the estimated integration
   error like a standard error. Its contribution here is negligible.
4. The allowed difference from the reference is the combined error times `multiple` (about 3.48).

The multiple follows from two choices made before any comparison. The nominal chance that a correct sampler
fails at least one comparison is at most 0.001, as in the
[check of published posteriors](../../../../docs/numerical-validation.md#what-the-posterior-check-does). The two
comparisons share it equally, each in two tails. If you compare more summaries, calculate a new multiple first. If a
comparison fails, look for the cause and do not change the seed.

## How the integral is calculated

The script adds up the likelihood times the prior over a grid of coefficients, and divides one such sum by another. It
does this three times:

| Rule | Coordinates | Step | Reach in each direction |
| --- | --- | --- | --- |
| Recorded | The coefficients | 1/8 | 14 |
| Coarser | The coefficients | 1/6 | 12 |
| Direct | Four combinations that are about standard normal and independent | 1/2 | 12 |

The first two rules sum over the interaction first, because only one group of students depends on it. The direct rule uses
no shortcut. It shares the data and the prior with them, and none of their code.

**The bound.** We estimate the error in each mean to be at most 1e-12. The script stops if either of the other rules
moves any of the first four moments by more than a tenth of that. The largest shift was about 1e-15. Agreement cannot
rule out an error common to all three grids. The script also checks that the bound is at most a tenth of the Monte Carlo
standard error of 4,000 independent draws, which is 0.0011 for the mean and 0.0003 for the mean square.

**Why the grids are this fine.** The bound was set first, and the first grids failed it. A step of 1/4 in the
coefficients moved the mean by 1e-8, because the likelihood of a group of 80 students is about that narrow. A direct rule
that reached only 8 moved it by 2e-11, because it cut off part of a tail.

**The earlier run.** The proposal quotes a posterior mean of 0.1272 from one run of the sampler, with an effective sample
size of 1,967. That is 0.33 standard errors from the reference. The script checks that it is within the multiple. The
same seed can give another mean on another processor, because the sampler magnifies differences in rounding.

## Check the values

Install the version of R that `renv.lock` names, and then [renv](https://rstudio.github.io/renv/):

```shell
Rscript -e 'install.packages("renv", repos = "https://cloud.r-project.org")'
```

Run everything else from this directory. This installs the locked packages in `renv/`, which Git ignores:

```shell
Rscript -e 'renv::load()' -e 'renv::restore(prompt = FALSE)'
```

Then compare the file with new results, which takes about 20 seconds and leaves the file unchanged:

```shell
Rscript tutoring.R --check
```

The check allows each mean, each standard deviation and the multiple to differ by 1e-12, and nothing else to differ. The
script stops if R or a package does not have the locked version, or if R gives a warning. To write the file again, leave
out `--check`.

The calculation uses base R only. The two locked packages load the library and read the file.

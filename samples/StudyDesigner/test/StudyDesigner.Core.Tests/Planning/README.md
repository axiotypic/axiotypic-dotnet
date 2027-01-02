# Shared plans

[study-designer-plans.json](study-designer-plans.json) has plans of studies with a t test and what Study Designer has to
calculate for each one. [StudyPlannerTests](../StudyPlannerTests.cs) reads it offline. A program in another language can
copy this single file unchanged and check that it gives the same results.

The cases cover one group, pairs and two equal groups, with fixed and uncertain gains and with one- and two-sided
claims. In some, only gains of a given size count as a success. Those with a two-sided claim also have the chance of a
narrow confidence interval. Five cases have a target that no size up to 1,000,000 reaches. In two of them no larger study
would help.

## Read the file

- **`fields`** gives the meaning and the unit of each field.
- **`comparison`** says how to compare each expected value. A name with `sizeFor*` applies to all three sizes.
- **`null`** means that there is no result. A fixed gain has no probability of success, which is not the same as a
  probability of 0. It does have a share of plausible gains that are too small, and that is 0.
- **`limits`** gives the smallest and the largest size that a search considers.
- **`status`** says why there is no size. With `largestSizeTooSmall`, a study above the limit would reach the target.
  With `outOfReach`, none would.

To check a size, calculate the probability for it and for one person fewer. Only the first reaches the target.

## Where the values come from

[plans.py](plans.py) calculates every value with mpmath from the normal and chi-squared distributions, and rounds it
once to the nearest `double`. It takes each input as the exact value of its `double`. It stops if one of these checks
fails:

- SciPy agrees within 1e-10, or within 1e-9 for a study of 1,000,000. The limit is relative for a value above 1. SciPy
  uses its noncentral t and chi-squared distributions and other integrals.
- Without a gain, the power is the level to 20 digits.
- A needed size reaches the target, and the size below it does not.

The tolerances were set before the .NET results were compared with the file. The limit of 1e-9 for probabilities allows
for the numerical integration in a planner. Zero is outside the limit for every expected value that is not zero, except
for a share of 6e-58 and a chance of 5e-245.

To check the file or to replace it, run one of these with [uv](https://docs.astral.sh/uv/) in this directory. Each takes
about a minute. The .NET build and tests need no Python.

```shell
uv run --locked plans.py --check
uv run --locked plans.py
```

# Sampling the level and slope of a whole curve

A growth model often adds a curve to a straight line: `level + slope * x + curve`. The curve can take up a level and a
slope of its own. The data then fix the sum well, but not the level and the slope alone, and the sampler has to follow a
narrow ridge. [Issue #1820](https://github.com/axiotypic/axiotypic-dotnet/issues/1820) asks when another form of the
same model samples better.

## The two forms

Fit a straight line to the curve at the rows by least squares. Call its value at zero `h` and its slope `t`.

| | Present form | Whole-curve form |
| --- | --- | --- |
| Sampled level | `level ~ Normal(m, s)` | `whole level ~ Normal(m + h, s)` |
| Sampled slope | `slope ~ Normal(n, r)` | `whole slope ~ Normal(n + t, r)` |
| Original values | `level`, `slope` | `level = whole level - h`, `slope = whole slope - t` |

Both describe the same model and have the same posterior. They differ only in what the sampler moves.

## Result

**Try the whole-curve form when the data fix the level and slope of the whole curve much more closely than the original
ones.** The [rules](#rules) give this advice. The whole-curve form was better on 10 of the 12 models, and on all nine
with a low [spread](#method). It was worse on `narrow-10`, which has few data and narrow priors.

| Model | Ratio of ESS per gradient | Whole-curve form | Spread of the level | Spread of the slope |
| --- | ---: | --- | ---: | ---: |
| `guide` | 1.85 (1.48 to 2.30) | Better | 0.49 | None |
| `level` | 5.55 (3.22 to 9.57) | Better | 0.17 | None |
| `narrow-10` | 0.24 (0.17 to 0.34) | Worse | 2.50 | 2.37 |
| `yes-10` | 0.88 (0.77 to 1.00) | No clear difference | 0.95 | 1.16 |
| `yes-100` | 2.33 (1.81 to 3.01) | Better | 0.47 | 0.69 |
| `line-100` | 4.06 (2.44 to 6.75) | Better | 0.25 | 0.40 |
| `line-1000` | 8.10 (4.60 to 14.29) | Better | 0.12 | 0.19 |
| `short` | 2.16 (1.83 to 2.53) | Better | 0.12 | 0.16 |
| `long` | 29.07 (13.46 to 62.82) | Better | 0.06 | 0.16 |
| `counts` | 13.55 (6.28 to 29.26) | Better | 0.15 | 0.33 |
| `sample` | 3.56 (2.76 to 4.59) | Better | 0.19 | 0.21 |
| `growth` | 3.80 (3.29 to 4.39) | Better | 0.16 | 0.15 |

Brackets hold 95% intervals. The ratio is the yield of the whole-curve form over that of the present form. A model with
a level only has no spread of a slope.

| Model | Form | Parameters | Fits | Passed | Divergences | Steps per draw | ESS per 1,000 gradients |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `guide` | Present | 18 | 20 | 11 | 13 | 23 | 14.37 |
| `guide` | Whole curve | 18 | 20 | 20 | 0 | 16 | 26.54 |
| `level` | Present | 18 | 20 | 4 | 541 | 53 | 2.61 |
| `level` | Whole curve | 18 | 20 | 7 | 70 | 28 | 14.49 |
| `narrow-10` | Present | 17 | 20 | 20 | 0 | 14 | 33.74 |
| `narrow-10` | Whole curve | 17 | 20 | 1 | 106 | 36 | 8.03 |
| `yes-10` | Present | 20 | 20 | 20 | 0 | 15 | 33.65 |
| `yes-10` | Whole curve | 20 | 20 | 20 | 0 | 15 | 29.56 |
| `yes-100` | Present | 20 | 20 | 16 | 4 | 27 | 12.16 |
| `yes-100` | Whole curve | 20 | 20 | 20 | 0 | 15 | 28.36 |
| `line-100` | Present | 21 | 20 | 4 | 204 | 46 | 5.01 |
| `line-100` | Whole curve | 21 | 20 | 18 | 4 | 20 | 20.31 |
| `line-1000` | Present | 21 | 20 | 4 | 817 | 87 | 1.53 |
| `line-1000` | Whole curve | 21 | 20 | 9 | 112 | 30 | 12.37 |
| `short` | Present | 36 | 20 | 11 | 26 | 79 | 3.63 |
| `short` | Whole curve | 36 | 20 | 16 | 10 | 45 | 7.82 |
| `long` | Present | 18 | 20 | 1 | 470 | 155 | 0.58 |
| `long` | Whole curve | 18 | 20 | 10 | 147 | 24 | 16.91 |
| `counts` | Present | 20 | 20 | 4 | 1398 | 97 | 1.09 |
| `counts` | Whole curve | 20 | 20 | 9 | 36 | 30 | 14.79 |
| `sample` | Present | 33 | 20 | 11 | 20 | 75 | 5.35 |
| `sample` | Whole curve | 33 | 20 | 17 | 3 | 30 | 19.04 |
| `growth` | Present | 986 | 10 | 0 | 137 | 191 | 1.15 |
| `growth` | Whole curve | 986 | 10 | 4 | 16 | 64 | 4.37 |

The last two columns are geometric means over the fits. The number of parameters of `growth` depends on the data set.
The table gives the first.

- **More fits passed.** The whole-curve form passed more often on ten models, as often on `yes-10` and less often on
  `narrow-10`.
- **It can fail where the present form passes.** The present form passed on 44 of the 148 data sets where the larger
  spread was at most 0.5. On 7 of those the whole-curve form failed, always with divergences. Seed 1 of `sample`, the
  data of the GrowthCurve sample itself, is one. The present form failed on the other 104, and the whole-curve form
  passed on 52 of them. So keep a fit of the present form that passes.
- **It does not cure every problem.** On `level`, `line-1000`, `counts` and `growth`, fewer than half of the fits passed
  in either form. Nearly all the failures of the whole-curve form were divergences. The scale of the curve was most
  often the value with the lowest ESS, or a scale of the groups on `growth`.
- **It took fewer steps where the spread is low.** On those nine models, the present form took about 1.5 to 6.5 times as
  many steps for each draw.

**The spread of one data set was a good guide to that data set.** The plan did not have this table, so read it as a
lead. Of the 148 data sets where the larger spread was at most 0.5, the whole-curve form had the higher yield in 147.

| Larger spread of the data set | Data sets | Ratio of ESS per gradient | Whole-curve form had more | Passed, present | Passed, whole curve |
| --- | ---: | ---: | ---: | ---: | ---: |
| At most 0.1 | 24 | 5.33 | 24 | 13 | 13 |
| 0.1 to 0.25 | 76 | 6.69 | 76 | 19 | 35 |
| 0.25 to 0.5 | 48 | 5.83 | 47 | 12 | 41 |
| 0.5 to 1 | 42 | 2.46 | 40 | 22 | 41 |
| 1 to 1.5 | 20 | 0.88 | 8 | 20 | 20 |
| Above 1.5 | 20 | 0.24 | 0 | 20 | 1 |

## Method

**The models.** Each seed makes a new data set, and both forms fit it with that seed. For the models marked "Priors",
the program draws the level, the slope, the curve and the scales of each data set from the priors of the model.

| Name | Model | Rows | Data |
| --- | --- | ---: | --- |
| `guide` | The first example in [Fit an approximate curve](../../Curves.md#fit-an-approximate-curve): a level only, successes in 10 trials | 8 | Priors |
| `level` | The same model with more rows | 200 | Priors |
| `narrow-10` | Level and slope, yes or no answers, prior standard deviation (SD) of 0.2 for the level and the slope | 10 | Priors |
| `yes-10` | Level and slope, yes or no answers, prior SD of 1 | 10 | Priors |
| `yes-100` | The same model with more rows | 100 | Priors |
| `line-100` | Level and slope, measurements with normal noise | 100 | Priors |
| `line-1000` | The same model with more rows | 1,000 | Priors |
| `short` | The same model with length scales a quarter as long, and a basis of 31 waves | 300 | Priors |
| `long` | The same model with length scales 2.5 times as long | 300 | Priors |
| `counts` | Level and slope, Poisson counts, most inputs near one end | 200 | Priors |
| `sample` | The [GrowthCurve sample](../../samples/GrowthCurve/README.md). Seed 1 gives its own data | 300 | As the sample |
| `growth` | The growth model of [ManyGroups](../ManyGroups/README.md), with about 475 groups and 980 parameters, and new data | 1,500 | As ManyGroups |

`growth` has seeds 1 to 10. The others have seeds 1 to 20.

**The settings.** Every fit has 4 chains, 1,000 warm-up draws, 1,000 retained draws and a target acceptance of 0.9.

**What counts as a pass.** Both forms are judged on the same quantities: the original level and slope, the scales, every
weight of the curve, and any other value that no group owns. A fit passes if `CheckSampling` with its default limits
finds nothing wrong with them.

**What counts as yield.** The effective sample size (ESS) is the number of independent draws that would be as
informative. The yield is the lowest ESS among those quantities, bulk or tail, for each gradient after warm-up. It does
not depend on the speed of the machine.

**The spread.** This is the posterior SD of the level of the whole curve, divided by that of the original level. The
slope has a spread too. The present form samples the original level, and the whole-curve form samples the level of the
whole curve. So a low spread should favor the whole-curve form. Either fit gives it.

## Rules

A comment on the issue fixed the models, seeds, measures and rules before the main run.

**For one model.** The whole-curve form is better if at least as many of its fits pass and its yield is at least 1.25
times as high, with a 95% interval above 1. It is worse if at most as many of its fits pass and its yield is at most 0.8
times as high, with an interval below 1. Otherwise there is no clear difference. The ratio is a geometric mean over the
seeds.

**For the guide.**

1. If the form is better on at least half of the models and worse on none, recommend it for all models of this kind.
2. Otherwise, take the models where the level and the slope each have a spread of at most 0.5, as the median over the
   seeds. If the form is better on at least half of those and worse on none of them, recommend it for that case.
3. Otherwise, describe it as something to try, without a rule for when.

**The trials.** Seeds 101 to 104 served to try the program, and the results leave them out. They already showed that the
form is worse on `narrow-10`, which I added because I expected that. The second rule for the guide came after them, so
the main run tests it on new data.

## Checks

**The two forms are the same model.** At 100 draws of every fit, the program works out the position of the other form
and evaluates its log density. The largest relative difference over all 460 fits was 1.7e-15. The limit was 1e-10. When
I left the slope of the curve out of one prior on purpose, the difference rose to between 0.008 and 0.34.

**They give the same answers.** Where both forms passed on a data set, the posterior means of the level and the slope
were at most 3.0 Monte Carlo standard errors apart, over 146 pairs. The limit was 5. The root mean square was 1.06, and
chance alone gives about 1. `growth` has no such pair, because no fit of its present form passed.

## Limits of the study

- The data are simulated from the model that is fitted, except in `sample` and `growth`. Real data can fit less well.
- Every curve is an approximate one with a squared exponential kernel.
- One set of sampler settings ran.
- The cost is in gradients, and not in time. A gradient of the whole-curve form also adds up the curve over the rows, so
  it takes longer: by up to 40% on the models with fewer than 40 parameters, and by about 2% on `growth`. If that is
  counted too, each model where the form was better still gains at least 1.5 times.

## Run it

Run these commands in this folder. The first checks the decision on made-up results, and compares the log density of the
two forms of each model. The second prints every table from the stored results. The third times one gradient in each
form.

```bash
dotnet run --file Run.cs -c Release -- check
dotnet run --file Run.cs -c Release -- report results.csv
dotnet run --file Run.cs -c Release -- time
```

This command repeats the whole study. It took about 70 minutes, with other work running at the same time, on a virtual
machine with four x64 processors, Linux and .NET SDK 11.0.101.

```bash
dotnet run --file Run.cs -c Release -- run > again.csv
```

To run a part, name the models, the first seed and the last seed, as in `run guide,level 1 5`. The report then gives the
tables, but no advice for the guide. That needs every planned model, seed and form.

**The columns of `results.csv`.** `failed` has a letter for each kind of check that the shared quantities failed, and
`failed_all` does the same for every value in the fit. The letters are D for divergences, M for the depth limit, R for
R-hat, B for bulk ESS, T for tail ESS and E for E-BFMI. `worst` is the shared quantity with the lowest ESS. The columns
that end in `_mcse` are Monte Carlo standard errors. The correlations are between the original level or slope and the
part that the curve holds.

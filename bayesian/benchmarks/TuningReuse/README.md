# Reusing the tuning of a fit when refitting

Cross-validation fits almost the same model many times. Each fit spends 500 of its 1,500 transitions on warm-up, where
the sampler learns a step size and a scale for each coordinate. This study asks whether a refit can start from values
that a fit to all rows has already learned.
[Issue #1692](https://github.com/axiotypic/axiotypic-dotnet/issues/1692) has the background.

## Result

**The [rule](#rule) is not met.** Reuse saved too little on one of the five models. On `whole-groups` it saved 23.4% of
the gradients, and the limit is 25%. The whole interval is below that limit. The other four models met both limits.

| Model | Refits | Gradients saved | Passed now | Passed with reuse | Change in points | Rule |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| `logistic` | 1,000 | 44.3% (44.2% to 44.4%) | 100.0% | 100.0% | +0.0 (+0.0 to +0.0) | Met |
| `groups` | 1,000 | 38.6% (37.8% to 39.5%) | 24.5% | 37.6% | +13.1 (+9.1 to +17.0) | Met |
| `whole-groups` | 1,000 | 23.4% (21.9% to 24.9%) | 30.5% | 60.8% | +30.3 (+25.6 to +34.9) | Too little saved |
| `correlated` | 1,000 | 42.2% (41.4% to 43.0%) | 34.7% | 44.9% | +10.2 (+5.3 to +15.0) | Met |
| `centered` | 1,000 | 34.3% (33.2% to 35.4%) | 57.5% | 56.9% | −0.6 (−2.7 to +1.5) | Met |

Brackets hold 95% intervals. [More results](#more-results) explains what lies behind the table.

## Method

**What is reused.** The fit to all rows has four chains. Each learns its own step size and its own scales (the diagonal
of the inverse mass). A refit starts every chain from the averages over the four chains, taken on the log scale. It
keeps the scales fixed. A warm-up of 50 transitions moves each chain from its random start and adjusts its step size.

**The methods.** Every refit has four chains and keeps 1,000 draws from each.

| Name | Warm-up | Scales | Starts | Data sets |
| --- | ---: | --- | --- | ---: |
| `current` | 500 | Learned | Random | 100 |
| `current-again` | 500 | Learned | Random | 100 |
| `reuse` | 50 | From the fit to all rows | Random | 100 |
| `reuse-near` | 50 | From the fit to all rows | Last draws of the fit to all rows | 50 |
| `short` | 100 | Learned | Random | 50 |

`current-again` repeats `current` with other seeds. The two differ only by chance, so they show how large a chance
difference is. The decision uses the first three methods.

**The models.** Each data set is new, and ten folds give ten refits. So the rule rests on 1,000 refits per model and
method.

| Name | Model | Coordinates | A fold leaves out |
| --- | --- | ---: | --- |
| `logistic` | A yes or no outcome with 8 predictors, 500 rows | 9 | 50 rows at random |
| `groups` | An intercept and a slope that vary over 40 groups, 800 rows | 85 | 80 rows at random |
| `whole-groups` | The same model | 85 | Every row of 4 groups |
| `correlated` | The same model with a correlation between intercept and slope | 86 | 80 rows at random |
| `centered` | A mean for each of 10 groups, declared with the common mean and spread as its prior, 80 rows | 13 | 8 rows at random |

In `whole-groups` the four groups stay in the model without any rows. Their values then follow only their prior, so they
spread more widely than in the fit to all rows, and the reused scales are too narrow for them. The first trial in the
issue used such folds.

**What counts as a pass.** A refit passes if `CheckSampling` with its default limits finds no problem. `CrossValidate`
scores a fold only then.

**What counts as cost.** The cost is the number of gradients, including those for starts and for step size searches. It
does not depend on the speed of the machine.

## Rule

The rule comes from the issue, and was fixed before the main run. Go on only if both statements are true for **each** of
the five models:

1. Reuse saves at least 25% of the gradients of the refits. 2. The share of refits that pass falls by no more than 3
percentage points.

"Now" is the average of `current` and `current-again`. The rule looks at the estimates. The report also gives 95%
intervals, which treat each data set as one observation because its ten refits share one tuning.

These measures do not enter the rule: the effective sample size (ESS), the held-out scores, the cost of the fit to all
rows, and the effect of running a failed refit again.

**The pilot.** I chose the settings with other data sets, numbered from 100,000. The spread between the groups of
`centered` was set to 0.8 so that about half of its refits pass today, looking only at `current`. The pilot had 4 to 16
data sets for each model. It suggested that reuse would save only about 20% on `whole-groups`, below the limit, and that
more of those refits would pass. The rule stayed as the issue proposed it.

## More results

**`whole-groups` saves less because its draws cost more.** Reuse cut its warm-up from 91,293 gradients for each refit to
6,162. But the gradients for the draws rose by 46%, from 92,185 to 134,412. On `groups`, the same model with rows left
out at random, they rose by only 10%. So the likely cause is the four groups without rows. The reused scales are too
narrow for them, and the sampler then takes more steps for each draw.

**Each gradient gave more information.** The ESS says how many independent draws would estimate a mean as well as the
draws of the refit do. Reuse gave 1.5 to 2.0 times as much ESS for each gradient, taking the coordinate with the lowest
ESS. The rule does not count this, because it compares cost at a fixed number of draws.

**Many refits fail today.** With 500 warm-up transitions, only 24.5% to 34.7% of the refits passed on the three models
with 40 groups. Their lowest ESS is close to the limit of 400 on average, so a small change in ESS moves many refits
across the limit. Reuse raised it from 378 to 414 on `groups`, from 394 to 598 on `whole-groups` and from 399 to 429 on
`correlated`. On `centered`, every refit that failed had divergences, both now and with reuse.

**The held-out scores show no clear change on four models. On `whole-groups` they were lower.** The score is the sum of
the log scores of all held-out rows of a data set.

| Model | Reuse minus now | Second run minus first run | Typical difference between the two runs |
| --- | ---: | ---: | ---: |
| `logistic` | 0.003 (−0.007 to 0.013) | 0.012 (0.002 to 0.023) | 0.05 |
| `groups` | 0.020 (−0.012 to 0.053) | −0.034 (−0.073 to 0.004) | 0.20 |
| `whole-groups` | −0.663 (−1.156 to −0.170) | 0.369 (−0.055 to 0.793) | 2.16 |
| `correlated` | −0.027 (−0.063 to 0.010) | 0.001 (−0.042 to 0.043) | 0.21 |
| `centered` | 0.010 (−0.007 to 0.027) | 0.006 (−0.018 to 0.031) | 0.12 |

On `whole-groups` the scores with reuse were lower by 0.66 on average, and the interval leaves out 0. This can be
chance. The two current runs on `logistic` differ only by chance, and their interval leaves out 0 too. It can also be
real, for example if a warm-up of 50 is too short for the groups without rows. The study did not test the cause.

**The fit to all rows costs something too.** The table under [Result](#result) leaves it out. A caller who would not run
that fit anyway saves less: 34.3% on `logistic`, 28.2% on `groups`, 14.3% on `whole-groups`, 31.9% on `correlated` and
24.5% on `centered`.

**Reruns change the saving.** Suppose that every failed refit runs once more with the current warm-up, both now and with
reuse. Reuse then saves about 44.3% on `logistic`, 28.5% on `groups`, 31.8% on `whole-groups`, 31.1% on `correlated` and
22.3% on `centered`. These figures are approximate. The results hold the total cost of the ten refits of a data set, so
each rerun is charged the average of the ten.

**The two other methods add little.** They ran on data sets 1 to 50, so these figures compare them with the other
methods on those data sets.

- **`reuse-near` cost 54% to 73% of the current gradients,** against 56% to 77% for `reuse`. Its share of passes was
  higher than that of `reuse` on `whole-groups` (63.8% against 61.0%) and `centered` (51.2% against 50.2%). It was lower
  on `groups` (38.2% against 43.2%) and `correlated` (34.2% against 44.2%).
- **`short` cost 101% to 127% on four models and 85% on `centered`.** A shorter warm-up without reuse gives poor scales,
  and the draws then cost more.

## Limits of the study

- The data are simulated, and the five models are small. Other models can behave differently.
- Only the default sampler settings ran, with four chains and 1,000 draws from each.
- The cost is in gradients. The study did not measure time.
- The comparisons outside the rule were not planned as tests. Read them as leads to follow up.

## Run it

Run these commands in this folder. The first checks the decision on made-up results, and compares the draws and the fold
scores with those of the library. The second prints every table from the stored results.

```bash
dotnet run --file Run.cs -c Release -- check
dotnet run --file Run.cs -c Release -- report results.csv
```

This command repeats the whole study. It took 1 hour 48 minutes on a virtual machine with four x64 processors, Linux and
.NET SDK 11.0.101.

```bash
dotnet run --file Run.cs -c Release -- run > again.csv
```

To run a part, name the models, the methods, the first data set and the number of data sets. For example,
`run centered reuse,current 7 1` repeats two methods on one data set.

**The seeds.** `first_seed` in `results.csv` is 1,000,000,000 times the number of the model, plus 100 times the number
of the data set, plus 10 times the number of the method. Models and methods count in the order of the tables above,
models from 1 and methods from 0. Fold `f` adds `f`. The fit to all rows adds 99 instead of a method and a fold. The
simulated data use the seed of the data set, with nothing added for a method or a fold.

**The failed refits.** The last column of `results.csv` lists them. Each entry gives the number of the fold, and then a
letter for each check that failed. So `3RB` means that fold 3 failed on R-hat and bulk ESS. The fit to all rows has
letters only.

| Letter | Check |
| --- | --- |
| `D` | Divergences |
| `M` | Trajectories that reached the depth limit |
| `R` | R-hat |
| `B` | Bulk ESS |
| `T` | Tail ESS |
| `E` | E-BFMI |
| `U` | A check that could not run |

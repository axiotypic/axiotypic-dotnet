# Reusing the tuning of a fit when refitting

Cross-validation fits almost the same model many times. Each fit spends 500 of its 1,500 transitions on warm-up, where
the sampler learns a step size and a scale for each coordinate. This study asks whether a refit can start from the values
that a fit to all rows has already learned. [Issue #1692](https://github.com/axiotypic/axiotypic-dotnet/issues/1692) has
the background.

## Method

**What is reused.** The fit to all rows has four chains. Each learns its own step size and its own scales (the diagonal
of the inverse mass). A refit starts every chain from the averages over the four chains, taken on the log scale. It keeps
the scales fixed. A warm-up of 50 transitions moves each chain from its random start and adjusts its step size.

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

1. Reuse saves at least 25% of the gradients of the refits.
2. The share of refits that pass falls by no more than 3 percentage points.

"Now" is the average of `current` and `current-again`. The rule looks at the estimates. The report also gives 95%
intervals, which treat each data set as one observation because its ten refits share one tuning.

These measures do not enter the rule: the effective sample size (ESS), the held-out scores, the cost of the fit to all
rows, and the effect of running a failed refit again.

**The pilot.** I chose the settings with other data sets, numbered from 100,000. The spread between the groups of
`centered` was set to 0.8 so that about half of its refits pass today, looking only at `current`. The pilot had 4 to 16
data sets for each model. It suggested that reuse would save only about 20% on `whole-groups`, below the limit, and that
more of those refits would pass. The rule stayed as the issue proposed it.

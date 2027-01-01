# Starting warm-up with a mass from the first gradient

The mass gives the sampler a scale for each parameter. Warm-up starts with the same mass for all of them, and with the
default 500 iterations it first changes that after 100. Until then the narrowest parameter sets the step for all.
[Issue #1821](https://github.com/axiotypic/axiotypic-dotnet/issues/1821) asks whether to start with an inverse mass of
`min(1, 1 / |gradient|)` for each parameter instead, from the gradient at the starting point.

The main run has not finished, so this page gives only the method and the rules.

## Method

Each seed gives one pair of fits. Both start at the same points and use the same random numbers. Only the first mass
differs. Every fit has 4 chains, 500 warm-up iterations and, unless the table says otherwise, 1,000 draws and a target
acceptance of 0.9. These are the defaults of the library.

| Name | Model | Pairs |
| --- | --- | ---: |
| `linear-1000`, `linear-5000` | The `linear` model of [ManyGroups](../ManyGroups/README.md#models-and-data), with 1,006 and 5,006 parameters | 100, 30 |
| `items-1000`, `items-5000` | Its `items` model, with 1,000 and 5,000 parameters. The larger one has 2,000 draws | 50, 10 |
| `growth-1000`, `growth-5000` | Its `growth` model in the standard form, with 970 and 4,990 parameters. The larger one has 100 draws | 12, 2 |
| `scales` | 13 independent normals, with standard deviations from 0.001 to 1,000 | 100 |
| `poisson` | Poisson regression with 300 rows and two predictors of standard deviation 2 | 100 |
| `tail` | The same regression with predictors of standard deviation 20, so that a random start can lie extremely far out | 1,000 |
| `centered`, `noncentered` | The two forms of the funnel in [NutsComparison](../../../docs/bayesian-nuts/Comparison.md#fixed-comparison) | 1,000, 100 |
| `independent`, `rotated`, `radon` | The other three targets of that study | 100, 400, 100 |
| The five targets with `(0.8)` | The same targets with the target acceptance of their own study, for the check of accuracy | 100 each |

- **Cost.** We count the gradients of warm-up, with the searches for a step. The count does not depend on the speed of
  the machine.
- **Passing.** A fit passes if it meets the default limits of `CheckSampling`. In the large models these apply to the
  parameters that all groups share, on the scales that the model declares. The ManyGroups study judged the logarithms of
  the positive ones, which can give another R-hat.
- **Yield.** This is the smallest bulk effective sample size (ESS) for each gradient after warm-up. The ESS is the
  number of independent draws that would be as informative.
- **Ratios.** Each is the geometric mean over the pairs of the new start over the present one, with a 95% interval.

## Rules

A comment on the issue fixed the models, seeds, measures and rules before the main run. The change goes in only if all
of these hold. The limits apply to the estimates, and not to their intervals. An undefined estimate meets no limit.

1. The warm-up gradients of the three models with about 5,000 parameters fall to at most 0.8 times as many, as a
   geometric mean over the three.
2. No model takes more than 1.1 times as many warm-up gradients.
3. The share of fits that pass falls by no more than 3 percentage points, over the models where any fit passes.
4. In the large models, the pairs that lose a pass do not outnumber those that gain one by more than chance explains. If
   losses and gains were equally likely, at least this many losses must have a probability of 0.05 or more.
5. The yield falls by no more than 10% in any model.
6. No more fits stop with an error than with equal masses.
7. For each target with a known answer, the share of fits that miss the answer rises by no more than 1 percentage point.
8. For each of those targets, the mean over all fits with the new start lies within 5 standard errors of the answer.

Three exceptions:

- **`growth-5000` counts only for rules 1, 2 and 6.** One pair takes about two hours of processor time, even with 100
  draws. Two pairs are too few to judge the draws.
- **The targets with `(0.8)` count only for rules 6 to 8, and rules 7 and 8 use no other runs.** The report also gives
  the accuracy of these targets with the default target acceptance of 0.9. No rule uses it.
- **The centered funnel does not count for rules 7 and 8.** Its fits miss the answer with either start.

## Run it

Run these commands in this folder. The first checks the decision on made-up results. The second repeats the whole study,
and continues a file that it has started. The third prints every table.

```bash
dotnet run --file Run.cs -c Release -- check
dotnet run --file Run.cs -c Release -- run again.csv
dotnet run --file Run.cs -c Release -- report again.csv
```

To run a part, name the models, the first seed and the last seed, as in `run again.csv poisson,radon 1 5`. The report then
gives the tables, but no decision. The same holds for a run that stopped. Its tables leave out a fit whose partner is
missing.

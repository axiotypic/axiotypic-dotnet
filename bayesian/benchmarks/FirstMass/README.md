# Starting warm-up with a mass from the first gradient

The mass gives the sampler a scale for each parameter. Warm-up starts with the same mass for all of them, and with the
default 500 iterations it first changes that after 100. Until then the narrowest parameter sets the step for all.
[Issue #1821](https://github.com/axiotypic/axiotypic-dotnet/issues/1821) asks whether to start with an inverse mass of
`min(1, 1 / |gradient|)` for each parameter instead, from the gradient at the starting point.

**The rule for the change is met.** With about 5,000 parameters, warm-up takes 0.57 times as many gradients, and about as
many fits pass. The yield of `linear-5000` rests on one pair, so more seeds are running for that model and three others.
See [what the rule does not show](#what-the-rule-does-not-show).

## Results

[results.csv](results.csv) holds all 7,208 fits. No fit stopped with an error.

| Part of the rule | Result | Limit | Met |
| --- | --- | --- | --- |
| Warm-up gradients with about 5,000 parameters, mean over the three models | 0.572 | At most 0.8 | Yes |
| Warm-up gradients, the model with the highest ratio | 1.027 (`radon`) | At most 1.1 | Yes |
| Change in the share of fits that pass, over the models where any fit passes | -0.1 points | At least -3 points | Yes |
| Large models: pairs that lost a pass and pairs that gained one | 11 and 8 (chance 0.324) | Chance at least 0.05 | Yes |
| ESS per gradient after warm-up, the model with the lowest ratio | 0.967 (`items-5000`) | At least 0.9 | Yes |
| Fits that stopped with an error | 0, against 0 | No more than with equal masses | Yes |
| Rise in the share of inaccurate fits of a target with a known answer, in the `(0.8)` runs | 0.0 points | At most 1 point | Yes |
| Largest distance from a known answer over all fits, in standard errors, in the `(0.8)` runs | 2.4 | At most 5 | Yes |

A ratio below 1 means less with the new start. "Lost" counts the pairs in which only the fit with equal masses passed,
and "gained" those in which only the other one passed.

| Model | Pairs | Share of warm-up gradients in the first 100 iterations, equal masses | Warm-up gradients, ratio | ESS per gradient, ratio | Passed, equal masses | Passed, mass from the gradient | Lost | Gained |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `linear-1000` | 100 | 69% | 0.63 (0.60 to 0.65) | 1.03 (0.99 to 1.06) | 100 | 98 | 2 | 0 |
| `items-1000` | 50 | 54% | 0.64 (0.61 to 0.68) | 1.01 (0.97 to 1.06) | 49 | 48 | 1 | 0 |
| `growth-1000` | 12 | 32% | 0.73 (0.68 to 0.79) | 0.99 (0.81 to 1.22) | 0 | 0 | 0 | 0 |
| `linear-5000` | 30 | 70% | 0.52 (0.42 to 0.64) | 0.98 (0.70 to 1.37) | 23 | 24 | 4 | 5 |
| `items-5000` | 10 | 61% | 0.50 (0.48 to 0.52) | 0.97 (0.72 to 1.29) | 7 | 6 | 4 | 3 |
| `growth-5000` | 2 | 28% | 0.72 (0.59 to 0.89) | 1.07 (0.82 to 1.40) | 0 | 0 | 0 | 0 |
| `scales` | 100 | 55% | 0.47 (0.47 to 0.48) | 0.99 (0.96 to 1.02) | 100 | 100 | 0 | 0 |
| `poisson` | 100 | 22% | 1.01 (1.00 to 1.02) | 1.00 (0.97 to 1.02) | 100 | 100 | 0 | 0 |
| `tail` | 1000 | 7% | 0.95 (0.93 to 0.97) | 0.99 (0.92 to 1.05) | 865 | 858 | 83 | 76 |
| `centered` | 1000 | 21% | 0.92 (0.90 to 0.94) | 0.99 (0.93 to 1.05) | 0 | 0 | 0 | 0 |
| `noncentered` | 100 | 21% | 1.00 (1.00 to 1.01) | 0.99 (0.97 to 1.02) | 100 | 100 | 0 | 0 |
| `independent` | 100 | 50% | 0.73 (0.72 to 0.74) | 1.02 (0.98 to 1.05) | 100 | 100 | 0 | 0 |
| `rotated` | 400 | 20% | 1.00 (0.99 to 1.00) | 1.00 (0.98 to 1.03) | 230 | 238 | 84 | 92 |
| `radon` | 100 | 23% | 1.03 (1.02 to 1.04) | 1.02 (1.00 to 1.04) | 100 | 100 | 0 | 0 |

The next table has the targets with a known answer. The distance is from the mean over all fits to the answer, in
standard errors, for the quantity where it is largest. Rules 7 and 8 use only the rows with `(0.8)`.

| Target with a known answer | Pairs | Inaccurate fits, equal masses | Inaccurate fits, mass from the gradient | Largest distance, equal masses | Largest distance, mass from the gradient |
| --- | ---: | ---: | ---: | ---: | ---: |
| `centered` | 1000 | 994 | 990 | 50.2 | 48.1 |
| `noncentered` | 100 | 0 | 0 | 1.0 | 0.9 |
| `independent` | 100 | 0 | 0 | 1.5 | 1.3 |
| `rotated` | 400 | 0 | 0 | 1.5 | 3.4 |
| `radon` | 100 | 0 | 0 | 1.4 | 1.4 |
| `centered (0.8)` | 100 | 100 | 100 | 22.5 | 21.0 |
| `noncentered (0.8)` | 100 | 0 | 0 | 1.6 | 0.6 |
| `independent (0.8)` | 100 | 0 | 0 | 3.3 | 2.1 |
| `rotated (0.8)` | 100 | 0 | 0 | 2.2 | 2.4 |
| `radon (0.8)` | 100 | 0 | 0 | 1.1 | 1.3 |

The four fits of `growth-5000` come from an earlier version of the program. It counted the first 100 iterations with the
search for a step that follows them, and took R-hat on the scale of the sampler. No rule uses either number for this
model.

## What the rule does not show

- **The yield of `linear-5000` rests on one pair.** With equal masses, one fit broke down and had an ESS of 7. Without
  that pair the ratio is 0.86, below the limit of 0.9. The new start had two poor fits of its own, which took 2.8 and 9
  times as many gradients after warm-up. In all three, one chain of the four had not settled when warm-up measured the
  scales for the last time. The median ratio over the 30 pairs is 0.97.
- **The yield of `items-5000` is uncertain too.** Without its best pair the ratio is 0.88.
- **`growth-1000` had more divergences with the new start,** 266 against 127 in 48,000 draws. One fit had 96 of them.
  They rose in 9 of 12 pairs. No fit of this model passes with either start.
- **Some models gain nothing.** `radon` takes 3% more warm-up gradients, and `poisson`, `noncentered` and `rotated` take
  about the same.
- **The mean of `b` in `rotated` is 3.4 standard errors from the answer** with the default target acceptance. It is
  -0.027, and `b` has a standard deviation of 4. The runs with `(0.8)` do not show this.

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

# How much do age and group contribute to a prediction?

For a 12-year-old in group B, the model predicts a 70% chance of success in one trial. The mean prediction
across the training rows is 46.67%. How much of that difference comes from age and how much from group?

## Run the sample

Run [FormulaShap.cs](FormulaShap.cs) or [FormulaShap.fsx](FormulaShap.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file learning/samples/FormulaShap/FormulaShap.cs -c Release --
dotnet fsi learning/samples/FormulaShap/FormulaShap.fsx
```

Both print the same text.

```text
Age 12, group B
===============

The reference mean is 46.67%.
The prediction is 70.00%.

Input  Contribution (percentage points)
-----  --------------------------------
age                              +18.28
group                             +5.05

Age 8, group A
==============

The reference mean is 46.67%.
The prediction is 20.33%.

Input  Contribution (percentage points)
-----  --------------------------------
age                              -13.22
group                            -13.12

Both predictions
================

Input  Mean absolute SHAP
-----  ------------------
age              0.157511
group           0.0908444

Exact SHAP on the Probability scale for 2 query rows and 9 reference rows.
The base value is 0.466667.
Some numbers are rounded to 6 significant digits or to a whole number.
```

## Fit the model

Each cell gives the number of successes in ten trials. The model fits a separate line for the log odds of
success in each group. It measures age in years above or below the mean age of 10.

| Group | Age 8 | Age 10 | Age 12 |
| --- | ---: | ---: | ---: |
| A | 2 | 3 | 4 |
| B | 3 | 5 | 7 |
| C | 4 | 6 | 8 |

The [C#](../AgeAndGroup.cs) and [F#](../AgeAndGroup.fs) helpers define these nine rows, the formula and
two rows to predict. [ShapPlots](../ShapPlots/README.md) draws the results. [PosteriorShap](../PosteriorShap/README.md)
estimates the uncertainty in the first explanation.

## Check the contributions

Start from the mean prediction for all nine rows. Replace age with 12 in every row and take the mean again.
Then set every group to B. Age gets credit for the first change and group for the second. The order matters
because the slope for age depends on group. A Shapley value averages each input's contribution over both orders.

For age 12 and group B, the [worked calculation](../../../docs/shap-plan.md#a-prediction-we-can-check-by-hand)
gives a mean of 63.2341% with age alone and 50% with group alone. Age adds 16.5674 percentage points when
it comes first and 20 points when it comes second. Its average contribution is 18.28 points.

The last table ranks the inputs by the mean of their absolute contributions across the two queries. It uses the
probability scale, so 0.1 means ten percentage points. The programs print it with one call, `page.Write(result)`.
The contributions explain the model's prediction relative to the chosen rows. They do not establish cause and effect.

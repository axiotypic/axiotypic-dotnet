# Tree reference values

Each script here writes the JSON file with the same name. The .NET build and tests only read the JSON, so they do not
need Python.

## Boosted trees

[`BoostedTreesReferenceTests`](../BoostedTreesReferenceTests.cs) compares our boosted trees with LightGBM 4.7.0 in two
ways.

**One small tree.** LightGBM fits one tree of two leaves to four rows, with each loss and penalty. The predictions agree
to within 10⁻¹².

**Held-out error.** The data are made up. They have 54 groups of four rows and eight features. The rows of a group
share three features and part of the target, so they are more alike than rows of different groups. One target in 20
has noise 12 times as large as usual, and one value in eight of one feature is missing. Both programs train on the
first 40 groups and predict the other 14. The score is the mean absolute error. The data depend only on the seed, and
there are 30 seeds. C# and Python make the same data, because both draw the same uniform numbers from Philox.

Both programs fit 200 trees of at most 8 leaves, with at least 10 rows in each leaf and a learning rate of 0.05. The
four cases use:

- the squared loss with all rows and columns;
- the Huber loss with all rows and columns;
- the Huber loss with a sample of 80% of the rows and of the columns for each tree;
- the absolute loss with the same samples.

**The margin.** Our mean error over the 30 seeds can be at most 2% above that of LightGBM. We set the margin before the
first comparison. Results:

| Case | Our mean error | LightGBM | Difference |
| --- | ---: | ---: | ---: |
| Squared, all rows | 1.0993 | 1.0831 | 1.5% |
| Huber, all rows | 1.0135 | 1.0039 | 1.0% |
| Huber, samples | 0.9880 | 0.9785 | 1.0% |
| Absolute, samples | 0.9142 | 0.9292 | -1.6% |

We looked for the cause of the difference in a separate run of the first case with 150 seeds. That run used the code
before [#1805](https://github.com/axiotypic/axiotypic-dotnet/pull/1805), which stopped rounding from deciding ties
between splits. The predictions for the training rows agreed to within 0.0001 for 149 seeds, so the programs split those
rows in the same way. The predictions for other rows can still differ, because a cut can go anywhere in the gap between
two training values. Our mean held-out error was 0.0047 higher, with a standard error of 0.0047, so that run shows no
clear difference. With samples, the programs also draw different rows.

The test also checks that it can fail: the error of a model without trees is more than 30% above the limit.

## Boosted classification of a rare outcome

[`BoostedTreesClassificationReferenceTests`](../BoostedTreesClassificationReferenceTests.cs) compares our boosted
classifier with LightGBM 4.7.0 in three ways.

**One small tree.** LightGBM fits one tree of two leaves to four rows with the labels 0, 0, 1 and 1. The cases have no
penalty, a penalty of each kind, or a weight of 3 on the positive rows. The log odds and the probabilities must agree to
within 10⁻⁶. LightGBM keeps the slope of the loss in single precision, so it cannot agree more closely in every case.

**Held-out scores.** The data are made up. Exactly one row in 1,000 is positive. Four of the six features differ between
the positive rows and the others, and one of those four does so only together with a fifth. One value in eight of one
feature is missing. Both programs train on 50,000 rows and score 100,000 others. The data depend only on the seed, and
there are 30 seeds.

Both programs fit 60 trees of at most 8 leaves, with at least 100 rows in each leaf, a second penalty of 1 and a
learning rate of 0.1. One case uses all rows and columns. The other uses a sample of 80% of both for each tree.

**The margins.** We set these before the first comparison:

- Our mean average precision over the 30 seeds can be at most 5% below that of LightGBM.
- Our mean log loss over the 30 seeds can be at most 1% above that of LightGBM.

Both are shares of LightGBM's mean. With 100 positive rows in each held-out sample, average precision varies far more
from seed to seed than log loss does, so its margin is wider. Both means are inside the margins:

| Case | Score | Our mean | LightGBM | Difference | Standard error |
| --- | --- | ---: | ---: | ---: | ---: |
| All rows | Average precision | 0.01707 | 0.01741 | -2.0% | 2.6% |
| All rows | Log loss | 0.006506 | 0.006502 | 0.1% | 0.1% |
| Samples | Average precision | 0.01726 | 0.01684 | 2.5% | 2.8% |
| Samples | Log loss | 0.006543 | 0.006559 | -0.3% | 0.2% |

A higher average precision is better, and so is a lower log loss. The last two columns are shares of LightGBM's mean. The
standard error is that of the mean difference between the programs over the 30 seeds. Each difference is less than 1.3
standard errors, so none is clear. For average precision that also limits what the test can show. With 30 seeds
it would often miss a true gap of 2% or 3%.

The task is hard. A model without trees scores 0.001 for average precision, which is the share of positive rows, and
0.007907 for log loss. The test checks that such a model is outside both margins.

**Early stopping.** LightGBM watches log loss and average precision together with a patience of 10. It stops when either
one runs out of patience, and keeps the best number of trees for that one. The test gives the same scores to our plan,
which must stop after the same tree and keep the same number.

A separate test needs no LightGBM. It compares a positive weight of 3 with three copies of each positive row. The log
odds and the probabilities must agree to within 10⁻⁹. We set that tolerance before the first run too. Two splits can have
equal gains, and rounding must not decide between them. Another test therefore repeats the comparison for 200 small samples
with many such ties.

## Splits on categories

[`CategorySplitReferenceTests`](../CategorySplitReferenceTests.cs) compares our splits on categories with those of
LightGBM 4.7.0. We chose the data, the seeds, the settings and the margin before the first run.

**The data.** They are made up, and depend only on the seed. There are 30 seeds, as in the other comparisons. Each row has
one of 40 categories, two numbers from 0 to 1 and a yes-or-no outcome. C# and Python make the same data.

- Each category has its own effect on the probability, drawn at random. Its number says nothing about the effect, so a cut
  on the number is of little use.
- The first number raises the probability in about half of the categories and lowers it in the others. A tree has to split
  on the category and then on the number to learn that. The second number has a small effect.
- Low numbers are more common. The most common category has about 16% of the rows, and the least common about 1.3%.
- One category in 20 is missing.
- The probability is always between 0.1 and 0.9. A rare outcome has its own comparison above.

**The cases.** Both programs train on 2,000 rows or on 20,000, and score 20,000 others. With 2,000 rows the least common
category has about 25, so the limits on rare categories matter in most nodes. With 20,000 they matter less, and the order
of the categories and the cuts that a program tries matter more. Both cases must be inside the margin.

**The settings.** Both programs fit 100 trees with a learning rate of 0.1, which are the defaults of both. A tree has at
most 8 leaves, as in the comparisons above, and each leaf has at least 20 rows, the default of LightGBM. There are no other
penalties or samples. Each program keeps its own defaults for categories, because the question is whether ours are good
enough. LightGBM has more such settings, and the [package guide](../../../src/Axiotypic.MachineLearning.Trees/README.md#limit-rare-categories)
lists the differences.

**The margin.** Our mean held-out log loss can be at most 1% above that of LightGBM. Both cases are inside it:

| Training rows | Our mean | LightGBM | Difference | Standard error | Smallest and largest difference |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 2,000 | 0.68673 | 0.68622 | 0.08% | 0.06% | -0.40% and 1.03% |
| 20,000 | 0.65641 | 0.65643 | -0.002% | 0.015% | -0.18% and 0.15% |

A lower log loss is better. The last three columns are shares of LightGBM's mean. The standard error is that of the mean
difference over the 30 seeds, and the last column is for single seeds. Neither mean difference is clear: they are 1.3 and
0.2 standard errors.

Our results come from the code of [#1389](https://github.com/axiotypic/axiotypic-dotnet/pull/1389), which changed how the
tree handles nearly equal means and a large shrinkage. The code before it, from
[#1365](https://github.com/axiotypic/axiotypic-dotnet/pull/1365), gave the same figures.

**What the test can show.** We planned to check in both cases that two poor models are outside the margin. One always
predicts the share of positive training rows, and the other is ours with the categories taken as numbers. That check
failed with 2,000 rows, so the test makes it only with 20,000:

| Training rows | Limit | Constant | Categories as numbers |
| ---: | ---: | ---: | ---: |
| 2,000 | 0.69308 | 0.69249 | 0.68823 |
| 20,000 | 0.66299 | 0.69203 | 0.66308 |

With 2,000 rows even a constant is inside the margin, so that case passing says very little. The outcome is noisy, and
neither program learns much from so few rows. LightGBM lowers the log loss of the constant by only 0.0063, and our gap of
0.0005 is 8% of that. With 20,000 rows it lowers it by 0.0356, and we match that to within 0.1%. The categories as numbers
are only just outside the margin there. We kept the data as they were, because changing them after seeing the results would
make the comparison worth less.

## Update the values

The scripts train each model on generated data and request ordinary predictions. Do not load untrusted models
with LightGBM 4.7.0. Computing SHAP values for a malicious model file can
[corrupt memory](https://github.com/advisories/GHSA-fhjh-xqqj-cjf5).

Install [uv](https://docs.astral.sh/uv/) and run the scripts from this directory.

```shell
uv run --locked boosting.py
uv run --locked classification.py
uv run --locked categories.py
```

With nothing changed, the scripts should leave the JSON as it was. To move to newer packages, edit `pyproject.toml` and
run `uv lock` first. Commit `uv.lock` and the JSON together.

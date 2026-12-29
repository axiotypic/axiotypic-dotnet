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
| Squared, all rows | 1.0985 | 1.0831 | 1.4% |
| Huber, all rows | 1.0131 | 1.0039 | 0.9% |
| Huber, samples | 0.9880 | 0.9785 | 1.0% |
| Absolute, samples | 0.9160 | 0.9292 | -1.4% |

We looked for the cause of the difference in a separate run of the first case with 150 seeds. The predictions for the
training rows agreed to within 0.0001 for 149 seeds, so the programs split those rows in the same way. The predictions
for other rows can still differ, because a cut can go anywhere in the gap between two training values. Our mean
held-out error was 0.0047 higher, with a standard error of 0.0047, so that run shows no clear difference. With
samples, the programs also draw different rows.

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

[`CategorySplitReferenceTests`](../CategorySplitReferenceTests.cs) holds the limit for a comparison that we have not run
yet. Both programs will fit boosted trees to made-up data with 40 categories and a yes-or-no outcome, and score the same
held-out rows.

**The margin.** Our mean held-out log loss can be at most 1% above that of LightGBM, over at least 20 seeds. We set this
before the first comparison.

## Update the values

The scripts train each model on generated data and request ordinary predictions. Do not load untrusted models
with LightGBM 4.7.0. Computing SHAP values for a malicious model file can
[corrupt memory](https://github.com/advisories/GHSA-fhjh-xqqj-cjf5).

Install [uv](https://docs.astral.sh/uv/) and run the scripts from this directory.

```shell
uv run --locked boosting.py
uv run --locked classification.py
```

With nothing changed, the scripts should leave the JSON as it was. To move to newer packages, edit `pyproject.toml` and
run `uv lock` first. Commit `uv.lock` and the JSON together.

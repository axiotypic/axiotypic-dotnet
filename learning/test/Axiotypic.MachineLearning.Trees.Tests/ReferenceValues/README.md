# Tree reference values

The script here writes the JSON file with the same name. The .NET build and tests only read the JSON, so they do not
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

## Update the values

The script trains each model on generated data and requests ordinary predictions. Do not load untrusted models
with LightGBM 4.7.0. Computing SHAP values for a malicious model file can
[corrupt memory](https://github.com/advisories/GHSA-fhjh-xqqj-cjf5).

Install [uv](https://docs.astral.sh/uv/) and run the script from this directory.

```shell
uv run --locked boosting.py
```

With nothing changed, the script should leave the JSON as it was. To move to newer packages, edit `pyproject.toml` and
run `uv lock` first. Commit `uv.lock` and the JSON together.

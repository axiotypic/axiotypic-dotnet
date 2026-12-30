# Where does a tree send a missing input?

A regression tree predicts a number. This one asks a single question. Is the input at most 2.5?
The answer selects one of two leaves. Each leaf predicts the mean of the targets that reach it.

## Run the sample

Run [RegressionTree.cs](RegressionTree.cs) or [RegressionTree.fsx](RegressionTree.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file learning/samples/RegressionTree/RegressionTree.cs -c Release --
dotnet fsi learning/samples/RegressionTree/RegressionTree.fsx
```

## Check the split

The [C#](../TreeStudy.cs) and [F#](../TreeStudy.fs) helpers supply the first four rows. The sample adds
two rows with a missing input, which the code represents as `NaN`.

| Input | Target |
| ---: | ---: |
| 1 | 0 |
| 2 | 0 |
| 3 | 10 |
| 4 | 10 |
| Missing | 10 |
| Missing | 10 |

The tree tries the missing rows on both sides of the cut. Sending them to the right gives every row in
each leaf the same target. The tree learns that choice and uses it for a new missing input, `NaN` in the last row.

```text
The tree has 2 leaves.

Input  Prediction
-----  ----------
    1           0
  2.5           0
    4          10
  NaN          10
```

[BoostedTrees](../BoostedTrees/README.md) uses the four complete rows to show how a second tree corrects the first.

# How does a second tree change the prediction?

Boosting starts with one prediction for every row. Each tree learns how far the current predictions
fall short of the targets or exceed them. The learning rate sets how much of that correction to apply.

## Run the sample

Run [BoostedTrees.cs](BoostedTrees.cs) or [BoostedTrees.fsx](BoostedTrees.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file learning/samples/BoostedTrees/BoostedTrees.cs -c Release --
dotnet fsi learning/samples/BoostedTrees/BoostedTrees.fsx
```

Both print the same text.

```text
The starting value is 5.

Input  After one tree  After two trees
-----  --------------  ---------------
    1             2.5             1.25
    2             2.5             1.25
    3             7.5             8.75
    4             7.5             8.75
```

## Check the two steps

The [C#](../TreeStudy.cs) and [F#](../TreeStudy.fs) helpers fit trees with at most two leaves and a learning
rate of 0.5. The sample fits one model with one tree and another with two so you can compare their predictions.

| Input | Target | Start | After one tree | After two trees |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 0 | 5 | 2.5 | 1.25 |
| 2 | 0 | 5 | 2.5 | 1.25 |
| 3 | 10 | 5 | 7.5 | 8.75 |
| 4 | 10 | 5 | 7.5 | 8.75 |

The starting value is the mean target, 5. At input 4 the first tree adds half of the gap to 10, or 2.5.
The second adds half of the remaining 2.5, or 1.25. At input 1 the trees subtract the same amounts.

[TreeShap](../TreeShap/README.md) explains the two-tree predictions. [SavedTrees](../SavedTrees/README.md)
saves that model in one language and loads it in the other.

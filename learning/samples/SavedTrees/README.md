# Save boosted trees in one language and predict in the other

The writer fits the [two-tree model](../BoostedTrees/README.md) and saves it to a file. The reader loads
the file and predicts for three new inputs without fitting the trees again.

## Run the sample

Run [SavedTrees.cs](SavedTrees.cs) or [SavedTrees.fsx](SavedTrees.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file learning/samples/SavedTrees/SavedTrees.cs -c Release --
dotnet fsi learning/samples/SavedTrees/SavedTrees.fsx
```

Without arguments, each program saves the model to memory and loads it again.

## Exchange a file

To fit in C# and predict in F#, choose a new path. The writer refuses to overwrite an existing file.

```shell
dotnet run --file learning/samples/SavedTrees/SavedTrees.cs -c Release -- save model.trees
dotnet fsi learning/samples/SavedTrees/SavedTrees.fsx load model.trees
```

To fit in F# and predict in C#, use a second path.

```shell
dotnet fsi learning/samples/SavedTrees/SavedTrees.fsx save another.trees
dotnet run --file learning/samples/SavedTrees/SavedTrees.cs -c Release -- load another.trees
```

## Check the predictions

The writer prints predictions from the original model and the reader prints predictions from the file.
Both print enough digits to recover the exact values. An input equal to the cut at 2.5 goes to the left.

```text
The model has 2 trees.

Input  Prediction
-----  ----------
  1.5        1.25
  2.5        1.25
  3.5        8.75
```

The [file](../../../docs/saved-files.md#the-fields-of-boosted-trees) omits the training rows. Its cuts, leaf
values and starting value can still reveal information about them.

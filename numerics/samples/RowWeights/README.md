# Record frequencies and precisions

[RowWeights.cs](RowWeights.cs) and [RowWeights.fsx](RowWeights.fsx) record how many people each row stands for and how
many measurements its value has. The [guide](../../../site/guides/modeling/model-counts.qmd) includes both programs and
explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/RowWeights/RowWeights.cs -c Release --
dotnet fsi numerics/samples/RowWeights/RowWeights.fsx
```

Both print the text in [RowWeights.txt](RowWeights.txt), which a test compares and the guide includes.

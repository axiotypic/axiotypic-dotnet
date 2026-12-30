# Join class counts to predictors

[ClassCounts.cs](ClassCounts.cs) and [ClassCounts.fsx](ClassCounts.fsx) join the counts of three classes to a predictor,
first from rows and then from a table. The [guide](../../../site/guides/modeling/tabulate-counts.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/ClassCounts/ClassCounts.cs -c Release --
dotnet fsi numerics/samples/ClassCounts/ClassCounts.fsx
```

Both print the text in [ClassCounts.txt](ClassCounts.txt), which a test compares and the guide includes.

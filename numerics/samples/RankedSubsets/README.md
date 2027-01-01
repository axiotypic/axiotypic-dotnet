# Rank smaller logistic models

[RankedSubsets.cs](RankedSubsets.cs) and [RankedSubsets.fsx](RankedSubsets.fsx) rank the models that keep age, by three
methods. The [guide](../../../site/guides/regression/check-a-logistic-regression.qmd) includes both programs and
explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/RankedSubsets/RankedSubsets.cs -c Release --
dotnet fsi numerics/samples/RankedSubsets/RankedSubsets.fsx
```

Both print the text in [RankedSubsets.txt](RankedSubsets.txt), which a test compares and the guide includes.

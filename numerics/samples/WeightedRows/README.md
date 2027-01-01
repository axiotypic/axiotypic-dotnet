# Weigh class means and count people

[WeightedRows.cs](WeightedRows.cs) and [WeightedRows.fsx](WeightedRows.fsx) fit the same rows with precisions and with
frequencies, and fit a table of people. The [guide](../../../site/guides/regression/weight-the-rows.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/WeightedRows/WeightedRows.cs -c Release --
dotnet fsi numerics/samples/WeightedRows/WeightedRows.fsx
```

Both print the text in [WeightedRows.txt](WeightedRows.txt), which a test compares and the guide includes.

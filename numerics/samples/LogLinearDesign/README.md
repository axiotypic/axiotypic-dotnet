# Compile a log-linear model

[LogLinearDesign.cs](LogLinearDesign.cs) and [LogLinearDesign.fsx](LogLinearDesign.fsx) list the terms of a log-linear
model with fixed totals, compile its columns and remove a term. The
[guide](../../../site/guides/modeling/tabulate-counts.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/LogLinearDesign/LogLinearDesign.cs -c Release --
dotnet fsi numerics/samples/LogLinearDesign/LogLinearDesign.fsx
```

Both print the text in [LogLinearDesign.txt](LogLinearDesign.txt), which a test compares and the guide includes.

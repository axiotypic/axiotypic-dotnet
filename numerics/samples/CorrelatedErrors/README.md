# Fit a line to correlated rows

[CorrelatedErrors.cs](CorrelatedErrors.cs) and [CorrelatedErrors.fsx](CorrelatedErrors.fsx) fit a line to three rows of
which two share an error, and find the variance of a mean and of a new observation. The
[guide](../../../site/guides/regression/fit-correlated-observations.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/CorrelatedErrors/CorrelatedErrors.cs -c Release --
dotnet fsi numerics/samples/CorrelatedErrors/CorrelatedErrors.fsx
```

Both print the text in [CorrelatedErrors.txt](CorrelatedErrors.txt), which a test compares and the guide includes.

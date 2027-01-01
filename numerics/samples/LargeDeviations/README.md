# Check if Laplace overestimates a standard deviation

[LargeDeviations.cs](LargeDeviations.cs) and [LargeDeviations.fsx](LargeDeviations.fsx) fit quiz scores of people who
differ a lot, first with the Laplace approximation and then with 50 quadrature nodes. The
[guide](../../../site/guides/regression/mixed-models-of-counts.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/LargeDeviations/LargeDeviations.cs -c Release --
dotnet fsi numerics/samples/LargeDeviations/LargeDeviations.fsx
```

Both print the text in [LargeDeviations.txt](LargeDeviations.txt), which a test compares and the guide includes.

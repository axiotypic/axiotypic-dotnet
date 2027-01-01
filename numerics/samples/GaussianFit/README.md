# Fit a line with a known offset

[GaussianFit.cs](GaussianFit.cs) and [GaussianFit.fsx](GaussianFit.fsx) fit a line to three scores, compare it with a
line through zero and print a fit. The [guide](../../../site/guides/regression/fit-a-gaussian-model.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/GaussianFit/GaussianFit.cs -c Release --
dotnet fsi numerics/samples/GaussianFit/GaussianFit.fsx
```

Both print the text in [GaussianFit.txt](GaussianFit.txt), which a test compares and the guide includes.

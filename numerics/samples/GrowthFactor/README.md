# Estimate a growth factor

[GrowthFactor.cs](GrowthFactor.cs) and [GrowthFactor.fsx](GrowthFactor.fsx) fit a gamma model and a quasi model to five
times. The [guide](../../../site/guides/regression/choose-a-link.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/GrowthFactor/GrowthFactor.cs -c Release --
dotnet fsi numerics/samples/GrowthFactor/GrowthFactor.fsx
```

Both print the text in [GrowthFactor.txt](GrowthFactor.txt), which a test compares and the guide includes.

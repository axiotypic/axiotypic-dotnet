# Allow for neighboring months

[NearbyPeriods.cs](NearbyPeriods.cs) and [NearbyPeriods.fsx](NearbyPeriods.fsx) find the interval of a slope for monthly
rows, with cosine terms and with blocks. The [guide](../../../site/guides/regression/choose-standard-errors.qmd)
includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/NearbyPeriods/NearbyPeriods.cs -c Release --
dotnet fsi numerics/samples/NearbyPeriods/NearbyPeriods.fsx
```

Both print the text in [NearbyPeriods.txt](NearbyPeriods.txt), which a test compares and the guide includes.

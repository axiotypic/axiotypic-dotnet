# Find a median dose

[MedianDose.cs](MedianDose.cs) and [MedianDose.fsx](MedianDose.fsx) find the dose at which half of the subjects respond,
with three intervals. The [guide](../../../site/guides/regression/find-a-dose.qmd) includes both programs and explains
them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/MedianDose/MedianDose.cs -c Release --
dotnet fsi numerics/samples/MedianDose/MedianDose.fsx
```

Both print the text in [MedianDose.txt](MedianDose.txt), which a test compares and the guide includes.

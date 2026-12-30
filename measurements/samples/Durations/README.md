# Compute a mean from recorded durations

[Durations.cs](Durations.cs) and [Durations.fsx](Durations.fsx) leave out a declined response, then compute the mean
duration in minutes and in seconds. The [guide](../../../site/guides/measurements/select-observations.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file measurements/samples/Durations/Durations.cs -c Release --
dotnet fsi measurements/samples/Durations/Durations.fsx
```

Both print the text in [Durations.txt](Durations.txt), which a test compares and the guide includes.

# Count events over different times

[EventCounts.cs](EventCounts.cs) and [EventCounts.fsx](EventCounts.fsx) predict the number of events from a rate per
hour and the hours of each observation. The [guide](../../../site/guides/modeling/model-counts.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/EventCounts/EventCounts.cs -c Release --
dotnet fsi numerics/samples/EventCounts/EventCounts.fsx
```

Both print the text in [EventCounts.txt](EventCounts.txt), which a test compares and the guide includes.

# Compare two rates of events

[EventRates.cs](EventRates.cs) and [EventRates.fsx](EventRates.fsx) fit counts that cover different times, and test in
three ways whether two rates differ. The [guide](../../../site/guides/regression/fit-poisson-regression.qmd) includes
both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/EventRates/EventRates.cs -c Release --
dotnet fsi numerics/samples/EventRates/EventRates.fsx
```

Both print the text in [EventRates.txt](EventRates.txt), which a test compares and the guide includes.

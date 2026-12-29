# Pair two variables by attempt

[CompleteCases.cs](CompleteCases.cs) and [CompleteCases.fsx](CompleteCases.fsx) check that each case and attempt pair
occurs once and in the same order in both batches. They then keep the rows with both values. The
[guide](../../../site/guides/measurements/combine-variables.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file measurements/samples/CompleteCases/CompleteCases.cs -c Release --
dotnet fsi measurements/samples/CompleteCases/CompleteCases.fsx
```

Both print the text in [CompleteCases.txt](CompleteCases.txt), which a test compares and the guide includes.

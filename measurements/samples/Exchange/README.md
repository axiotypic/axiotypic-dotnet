# Exchange definitions and observations as JSON

[Exchange.cs](Exchange.cs) and [Exchange.fsx](Exchange.fsx) write a catalog and a dataset to memory, then read both
back. The [guide](../../../site/guides/measurements/exchange-data.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file measurements/samples/Exchange/Exchange.cs -c Release --
dotnet fsi measurements/samples/Exchange/Exchange.fsx
```

Both print the text in [Exchange.txt](Exchange.txt), which a test compares and the guide includes.

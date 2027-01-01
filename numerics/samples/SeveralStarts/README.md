# Search from several starting points

[SeveralStarts.cs](SeveralStarts.cs) and [SeveralStarts.fsx](SeveralStarts.fsx) fit one mixed model of counts with the
usual search and with several starting points. The
[guide](../../../site/guides/regression/mixed-models-of-counts.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/SeveralStarts/SeveralStarts.cs -c Release --
dotnet fsi numerics/samples/SeveralStarts/SeveralStarts.fsx
```

Both print the text in [SeveralStarts.txt](SeveralStarts.txt), which a test compares and the guide includes.

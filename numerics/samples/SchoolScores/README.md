# Fit a starting level for each school

[SchoolScores.cs](SchoolScores.cs) and [SchoolScores.fsx](SchoolScores.fsx) fit scores from four schools and predict for
pupils in two of them. The [guide](../../../site/guides/regression/fit-a-mixed-model.qmd) includes both programs and
explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/SchoolScores/SchoolScores.cs -c Release --
dotnet fsi numerics/samples/SchoolScores/SchoolScores.fsx
```

Both print the text in [SchoolScores.txt](SchoolScores.txt), which a test compares and the guide includes.

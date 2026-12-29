# Compare scores with standard normal quantiles

The scores in order are −1, 0, 0 and 1. The midpoint probabilities are 1/8, 3/8, 5/8 and 7/8. Each point
pairs a standard normal quantile on the horizontal axis with the score at that rank on the vertical axis.
The two zero scores occupy different ranks. They appear at the same height, on either side of zero.

The prepared table for `scores` gives each probability, theoretical quantile and observed score. Its
`SourceRows` entries hold the original row indices 2, 1, 3 and 0, in that order.

## Run the sample

Run [QqPlot.cs](QqPlot.cs) or [QqPlot.fsx](QqPlot.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/QqPlot/QqPlot.cs -c Release --
dotnet fsi plot/samples/QqPlot/QqPlot.fsx
```

Both commands write `artifacts/plots/QqPlot.svg` and print its description and path. Open the file in a browser. To
choose another directory, pass its path after `--` in C# or after the script name in F#.

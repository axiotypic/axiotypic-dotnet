# Fit a line to three points

The doses are 0, 1 and 10. Their responses are 10, -7 and 22. The least squares line minimizes the sum of the squared
vertical distances from the points to the line. Here it starts at a response of 1 and rises by 2 per unit of dose.

Look at the point for dose 1. It sits one tenth of the way across the plot because the horizontal axis measures dose.
The dashed line runs from (0, 1) to (10, 21).

## Run the sample

Run [FittedLine.cs](FittedLine.cs) or [FittedLine.fsx](FittedLine.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/FittedLine/FittedLine.cs -c Release --
dotnet fsi plot/samples/FittedLine/FittedLine.fsx
```

Both commands write `artifacts/plots/FittedLine.svg` and print its description and path. Open the file in a browser. To
choose another directory, pass its path after `--` in C# or after the script name in F#.

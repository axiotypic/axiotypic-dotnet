# Draw rectangles and reference lines

Each row gives the left, right, lower and upper edges of one rectangle. The first spans 0 to 1 on the x-axis and
-1 to 2 on the y-axis. The second spans 1 to 3 on the x-axis and 0 to 1 on the y-axis.

A rule is a reference line across the plot. The vertical rule at x = 2 cuts through the middle of the second
rectangle. The horizontal rule at y = 0 follows its lower edge. Neither rule has a title, so both are solid lines in the
color of the axes.

## Run the sample

From the repository root, run the [C# app](RulesAndRectangles.cs) or the [F# script](RulesAndRectangles.fsx).
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/RulesAndRectangles/RulesAndRectangles.cs -c Release --
dotnet fsi plot/samples/RulesAndRectangles/RulesAndRectangles.fsx
```

Both commands write `artifacts/plots/RulesAndRectangles.svg` and print its description and path. Open the file in a
browser. To choose another directory, pass its path after `--` in C# or after the script name in F#.

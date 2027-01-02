# Show a matrix of changes as colors

Three schools test reading in three terms. Each cell has the change in the mean score of one school in one term. The
scale runs from -1 to 1 with gray at zero, so losses are blue and gains are brown. Each cell also shows its number, in
black or white, whichever is easier to read on its color.

Bridge had no test in the spring. Its cell has diagonal lines instead of a color, and the key below the color bar
explains them. Bridge had no change in the autumn. That cell is gray and shows 0.00, so the two cannot be confused. The
prepared table for the key `change` has a row for each cell, with the columns `x`, `y` and `value`.

## Run the sample

Run [HeatMap.cs](HeatMap.cs) or [HeatMap.fsx](HeatMap.fsx) from the repository root.

```shell
dotnet run --file plot/samples/HeatMap/HeatMap.cs -c Release --
dotnet fsi plot/samples/HeatMap/HeatMap.fsx
```

Both commands write `artifacts/plots/HeatMap.svg` and print its description and path. To choose another directory, pass
its path after `--` in C# or after the script name in F#.

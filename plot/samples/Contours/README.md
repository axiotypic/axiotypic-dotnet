# See how an error changes over two inputs

Take the line `slope * x + intercept` and the points (−1, −1), (0, 1) and (1, 0). For each slope and intercept, the
error is the square root of the mean squared distance, measured vertically, from the points to the line. Each curve
joins the slopes and intercepts with the same error, which is 1, 1.5, 2 or 2.5.

The curves go around the best line, which has a slope of 0.5 and an intercept of 0. Its error is 0.7071, and the
summary of the figure says so. The curve for 2.5 leaves the grid at each corner, so it has four parts.

The sample calculates the error at 41 slopes and 33 intercepts. Between those positions a curve is approximate. More
positions bring it closer. The curves have no labels yet. They start at 1 in the middle and grow outward, and the
prepared table for `error` gives the level of each point.

## Run the sample

Run [Contours.cs](Contours.cs) or [Contours.fsx](Contours.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/Contours/Contours.cs -c Release --
dotnet fsi plot/samples/Contours/Contours.fsx
```

Both commands write `artifacts/plots/Contours.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.

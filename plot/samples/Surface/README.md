# See the shape of an error over two inputs

Take the line `slope * x + intercept` and the points (−1, −1), (0, 1) and (1, 0). For each slope and intercept, the
error is the square root of the mean squared distance, measured vertically, from the points to the line. The height of
the surface is that error, so the surface is a bowl. Its lowest point is the best line.

The best line has a slope of 0.5 and an intercept of 0. Its error is 0.7071, and the summary of the figure says so. The
errors are highest at the four corners of the grid, where each is 2.630.

The box turns by 30° and the eye is 30° above its floor. From other directions the front of the bowl can hide the lowest
point. The summary still gives its position.

A surface shows a shape, but its values are hard to read from the page. Part of it can also be out of sight. To read
values, draw the same errors as [lines of equal value](../Contours/).

## Run the sample

Run [Surface.cs](Surface.cs) or [Surface.fsx](Surface.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/Surface/Surface.cs -c Release --
dotnet fsi plot/samples/Surface/Surface.fsx
```

Both commands write `artifacts/plots/Surface.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.

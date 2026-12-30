# Read intervals on nonlinear axes

The three doses are 1, 10 and 100 milligrams. Each dose is ten times the previous one, so the base-10 logarithmic
axis places them equal distances apart.

The count ranges are 0 to 1, 1 to 4 and 4 to 9. Their endpoints have square roots of 0, 1, 2 and 3. On a square-root
axis the three intervals have the same height. The labels still show the original counts.

Both axes have grid lines. The horizontal ones are equally spaced, because the ticks are at the squares of 0, 0.5, 1 and
so on up to 3. The top line is at the limit of 9, so only the half inside the plot area shows.

## Run the sample

Run [NonlinearAxes.cs](NonlinearAxes.cs) or [NonlinearAxes.fsx](NonlinearAxes.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/NonlinearAxes/NonlinearAxes.cs -c Release --
dotnet fsi plot/samples/NonlinearAxes/NonlinearAxes.fsx
```

Both commands write `artifacts/plots/NonlinearAxes.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.

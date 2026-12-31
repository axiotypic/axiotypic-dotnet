# Name the points of a figure

A walk has eleven stops, and ten of them have a name. `Mark.Text` writes each name six units above its point. The sixth
stop has a null label, so its point has no name. The table of the text layer keeps the ten names with their positions
and lists row 5 as omitted.

A label can go past the plot area but not past the page. Here a wider vertical margin leaves room for the name of the
highest stop. If two names overlapped, both would be drawn and `Layout` would list a warning with the rows of both.

## Run the sample

Run [NamedPoints.cs](NamedPoints.cs) or [NamedPoints.fsx](NamedPoints.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/NamedPoints/NamedPoints.cs -c Release --
dotnet fsi plot/samples/NamedPoints/NamedPoints.fsx
```

Both commands write `artifacts/plots/NamedPoints.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.

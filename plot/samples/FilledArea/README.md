# Fill an area to a target

The first two readings are 8 and 12. The line between them crosses the target of 10 halfway
through the first interval. The fill narrows to a point there and continues above the target.
It drops below the target again during the last interval.

The prepared table keeps the four original readings and the baseline. The crossings add no rows.

## Run the sample

Run [FilledArea.cs](FilledArea.cs) or [FilledArea.fsx](FilledArea.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/FilledArea/FilledArea.cs -c Release --
dotnet fsi plot/samples/FilledArea/FilledArea.fsx
```

Both commands write `artifacts/plots/FilledArea.svg` and print its description and path. Open the file in a browser. To
choose another directory, pass its path after `--` in C# or after the script name in F#.

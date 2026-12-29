# Plot a data set with no complete rows

The only row has x = 1 and no y value. C# uses `null` for the missing value. F# uses `ValueNone`.

Plot needs both coordinates to draw a point or set the axis limits. The SVG shows two axes without ticks, labels
or points. Open the file as text to see "No usable rows." in the `<desc>` element.

## Run the sample

Run [NoCompleteRows.cs](NoCompleteRows.cs) or [NoCompleteRows.fsx](NoCompleteRows.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/NoCompleteRows/NoCompleteRows.cs -c Release --
dotnet fsi plot/samples/NoCompleteRows/NoCompleteRows.fsx
```

Both commands write `artifacts/plots/NoCompleteRows.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.

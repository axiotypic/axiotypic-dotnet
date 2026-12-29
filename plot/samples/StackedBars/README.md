# Show changes in stock by warehouse

On Monday the two warehouses gained five units between them. On Tuesday they lost six. On Wednesday
the north warehouse gained four while the south warehouse lost one. Both changes are visible because
`BarLayout.Stacked` builds separate totals above and below zero.

The prepared table for the south warehouse gives each change and the exact positions of both ends of its bar.

## Run the sample

Run [StackedBars.cs](StackedBars.cs) or [StackedBars.fsx](StackedBars.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/StackedBars/StackedBars.cs -c Release --
dotnet fsi plot/samples/StackedBars/StackedBars.fsx
```

Both commands write `artifacts/plots/StackedBars.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.

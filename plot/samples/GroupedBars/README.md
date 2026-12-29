# Compare orders by shift

The morning shift took more orders on Monday and Wednesday. The evening shift took more on Tuesday.
Use `BarLayout.Grouped` to put the morning bar on the left of each pair and the evening bar on the right.

Each shift has its own layer and legend entry. Changing the order of the layers swaps the bars in every pair.

## Run the sample

Run [GroupedBars.cs](GroupedBars.cs) or [GroupedBars.fsx](GroupedBars.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/GroupedBars/GroupedBars.cs -c Release --
dotnet fsi plot/samples/GroupedBars/GroupedBars.fsx
```

Both commands write `artifacts/plots/GroupedBars.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.

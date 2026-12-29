# Arrange three plots in a grid

The top row shows height ranges in centimeters and mass ranges in grams. Each panel has its own vertical scale.
Both panels can use the same key, `limits`, for their ranges because the key identifies a layer within a panel.

Plot fills the grid one row at a time. A `null` in C# or `None` in F# leaves the lower left cell empty. The line in
the lower right cell shows time in seconds.

## Run the sample

From the repository root, run the [C# app](IndependentPanels.cs) or the [F# script](IndependentPanels.fsx).
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/IndependentPanels/IndependentPanels.cs -c Release --
dotnet fsi plot/samples/IndependentPanels/IndependentPanels.fsx
```

Both commands write `artifacts/plots/IndependentPanels.svg` and print its description and path. Open the file in a
browser. To choose another directory, pass its path after `--` in C# or after the script name in F#.

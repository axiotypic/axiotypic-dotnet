# Plot only rows with both coordinates

Each row holds an x and a y coordinate. Two functions select the coordinates from the same row. In C# they read
the fields `X` and `Y`. In F# the functions `fst` and `snd` read the first and second values of the pair.

The second row lacks x and the third lacks y. Plot skips both rows, so the only points are (1, 3) and (4, 6).
The unused values 40 and 50 have no effect on the axis limits.

## Run the sample

From the repository root, run the [C# app](RecordSelectorsKeepOnlyCompletePairs.cs)
or the [F# script](RecordSelectorsKeepOnlyCompletePairs.fsx).
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/RecordSelectorsKeepOnlyCompletePairs/RecordSelectorsKeepOnlyCompletePairs.cs -c Release --
dotnet fsi plot/samples/RecordSelectorsKeepOnlyCompletePairs/RecordSelectorsKeepOnlyCompletePairs.fsx
```

Both commands write `artifacts/plots/RecordSelectorsKeepOnlyCompletePairs.svg` and print its description and path. Open
the file in a browser. To choose another directory, pass its path after `--` in C# or after the script name in F#.

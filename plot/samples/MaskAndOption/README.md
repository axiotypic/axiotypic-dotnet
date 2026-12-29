# Leave a gap for a missing reading

The readings are 3, a missing value and 5. C# uses a mask to say which readings to use. The mask is `false` in the
middle, so Plot ignores the stored zero. F# uses `None` for that reading.

The two readings set the axis limits. Neither has a neighbor to join, so the plot shows two dots and no line.
Change the middle mask value to `true` or replace `None` with `Some 0.` to see the line pass through zero.

## Run the sample

Run [MaskAndOption.cs](MaskAndOption.cs) or [MaskAndOption.fsx](MaskAndOption.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/MaskAndOption/MaskAndOption.cs -c Release --
dotnet fsi plot/samples/MaskAndOption/MaskAndOption.fsx
```

Both commands write `artifacts/plots/MaskAndOption.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.

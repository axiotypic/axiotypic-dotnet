# Plot a frame column against a tensor

The data frame has one column, `dose`, with values 2 and 4. Plot uses the column name as the horizontal axis title.

The tensor reads two values from the array 3, 7, 5, 9. Its stride is the gap between successive positions in the
array. A stride of 2 selects positions 0 and 2, so the points are (2, 3) and (4, 5).

## Run the sample

Run [FrameAndTensor.cs](FrameAndTensor.cs) or [FrameAndTensor.fsx](FrameAndTensor.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/FrameAndTensor/FrameAndTensor.cs -c Release --
dotnet fsi plot/samples/FrameAndTensor/FrameAndTensor.fsx
```

Both commands write `artifacts/plots/FrameAndTensor.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.

# Draw a band with a missing bound

The shaded band shows the range between a lower and an upper bound at each time. At time 2 the lower bound is missing.
Plot leaves a gap in the band and ignores the upper bound of 99. The other bounds run from 1 to 6. With a margin of 5%
at each end, the vertical axis runs from 0.75 to 6.25.

The line has a value at all five times. It crosses the gap and peaks at 5.

## Run the sample

From the repository root, run the [C# app](BandWithAMissingBound.cs) or the [F# script](BandWithAMissingBound.fsx).
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/BandWithAMissingBound/BandWithAMissingBound.cs -c Release --
dotnet fsi plot/samples/BandWithAMissingBound/BandWithAMissingBound.fsx
```

Both commands write `artifacts/plots/BandWithAMissingBound.svg` and print its description and path. Open the file in a
browser. To choose another directory, pass its path after `--` in C# or after the script name in F#.

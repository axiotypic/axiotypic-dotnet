# Color points by a measurement

Six soil samples have a position and a moisture reading of 12, 18, 25, 31 or 44 percent. The sample at (3, 3) has no
reading. The colors run from 10 to 40 percent, and the color bar on the right shows which color stands for which number.

The reading of 44 is above the upper limit. Its point has the color of 40, and the bar ends in a point at the top to say
so. The sample without a reading is an empty ring, which the key below the bar names. The prepared table for the key
`samples` has the three columns `x`, `y` and `color`, so 44 is still there to read.

## Run the sample

Run [ColoredPoints.cs](ColoredPoints.cs) or [ColoredPoints.fsx](ColoredPoints.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/ColoredPoints/ColoredPoints.cs -c Release --
dotnet fsi plot/samples/ColoredPoints/ColoredPoints.fsx
```

Both commands write `artifacts/plots/ColoredPoints.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.

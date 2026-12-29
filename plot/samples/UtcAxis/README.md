# Space forecasts by elapsed time

Three forecasts use different offsets. In UTC they fall at midnight on February 1, March 1 and April 1, 2024.
The first two ranges are closer together because February has 29 days and March has 31. The
[range table](../../test/Axiotypic.Plot.Tests/ExpectedText/utc.txt) keeps the original offsets.

## Run the sample

Run [UtcAxis.cs](UtcAxis.cs) or [UtcAxis.fsx](UtcAxis.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/UtcAxis/UtcAxis.cs -c Release --
dotnet fsi plot/samples/UtcAxis/UtcAxis.fsx
```

Both commands write `artifacts/plots/UtcAxis.svg` and print its description and path. Open the file in a browser. To
choose another directory, pass its path after `--` in C# or after the script name in F#.

# Space forecasts by elapsed time

Each tick marks the start of a forecast. The first two ranges are closer together because February 2024 has
29 days and March has 31. The last forecast starts at 8 pm on March 31 at offset −04:00. Its label reads
"1 Apr 2024" because that instant is midnight on April 1 in UTC. The
[range table](../../test/Axiotypic.Plot.Tests/ExpectedText/utc.txt) keeps the original offsets.

To let Plot name the months, use `WithUtcTicks(dates)` in C# or `Axis.withUtcTicks dates` in F#.
The tick positions stay the same.

## Run the sample

Run [UtcAxis.cs](UtcAxis.cs) or [UtcAxis.fsx](UtcAxis.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/UtcAxis/UtcAxis.cs -c Release --
dotnet fsi plot/samples/UtcAxis/UtcAxis.fsx
```

Both commands write `artifacts/plots/UtcAxis.svg` and print its description and path. Open the file in a browser. To
choose another directory, pass its path after `--` in C# or after the script name in F#.

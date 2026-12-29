# Label an uncertainty band

The line joins four estimates of a mean response. At x = 1 the estimate is 4 and the supplied confidence
limits are 3 and 5. The shaded region connects the lower and upper limits. The level of 0.95 applies
separately at each position. It makes no claim about the whole curve at once.

The bounds are illustrative. Plot draws them as supplied. Inspect the level, meaning and coverage on
`figure.Prepare().GetTable("limits").Interval`. The SVG description includes them too.

## Run the sample

Run [UncertaintyBand.cs](UncertaintyBand.cs) or [UncertaintyBand.fsx](UncertaintyBand.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/UncertaintyBand/UncertaintyBand.cs -c Release --
dotnet fsi plot/samples/UncertaintyBand/UncertaintyBand.fsx
```

Both commands write `artifacts/plots/UncertaintyBand.svg` and print its description and path. Open the file in a
browser. To choose another directory, pass its path after `--` in C# or after the script name in F#.

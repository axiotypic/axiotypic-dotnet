# Plot consecutive large integers and decimal seconds

The IDs are 9,007,199,254,740,992 (2⁵³) and 9,007,199,254,740,993. Their times are 1 and 1.0000000000000001 seconds.
In double precision, the two IDs round to the same integer and both times round to 1 second.

The sample keeps the IDs as 64-bit integers and the times as decimals. It reverses the horizontal axis, so the larger
ID appears on the left. The line slopes down from left to right.

## Run the sample

From the repository root, run the [C# app](DecimalSecondsAndLargeIntegers.cs)
or the [F# script](DecimalSecondsAndLargeIntegers.fsx).
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/DecimalSecondsAndLargeIntegers/DecimalSecondsAndLargeIntegers.cs -c Release --
dotnet fsi plot/samples/DecimalSecondsAndLargeIntegers/DecimalSecondsAndLargeIntegers.fsx
```

Both commands write `artifacts/plots/DecimalSecondsAndLargeIntegers.svg` and print its description and path. Open the
file in a browser. To choose another directory, pass its path after `--` in C# or after the script name in F#.

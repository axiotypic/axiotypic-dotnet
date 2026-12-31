# Read an empirical cumulative distribution

Of the six readings, one is 1, two are 2 and three are 4. At 2, three readings are at or below that value.
The curve jumps to one half and stays there until 4, where it reaches one. The horizontal axis extends past
both ends of the sample to show the steps at zero and one.

The vertical axis writes the probabilities as percentages. The table keeps them as fractions, such as 1/2.

## Run the sample

Run [Ecdf.cs](Ecdf.cs) or [Ecdf.fsx](Ecdf.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/Ecdf/Ecdf.cs -c Release --
dotnet fsi plot/samples/Ecdf/Ecdf.fsx
```

Both commands write `artifacts/plots/Ecdf.svg` and print its description and path. Open the file in a browser. To choose
another directory, pass its path after `--` in C# or after the script name in F#.

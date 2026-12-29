# Compare simulated and observed values

The simulation rises from 2 to 4 and then falls to 3. The observations rise from 1 to 3 to 5. The lines cross
between days 2 and 3.

The blue line shows the simulation at half opacity. The orange line shows the observations at full opacity and
three times the width. The legend uses the title and style of each line.

## Run the sample

Run [StyledLines.cs](StyledLines.cs) or [StyledLines.fsx](StyledLines.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/StyledLines/StyledLines.cs -c Release --
dotnet fsi plot/samples/StyledLines/StyledLines.fsx
```

Both commands write `artifacts/plots/StyledLines.svg` and print its description and path. Open the file in a browser. To
choose another directory, pass its path after `--` in C# or after the script name in F#.

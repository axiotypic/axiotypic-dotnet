# Check residuals against fitted values

At x values 0, 1 and 10, the responses are 10, −7 and 22. The fitted line 1 + 2x gives 1, 3 and 21.
Subtracting those values from the responses gives 9, −10 and 1. The residuals sum to zero and their dot
product with x is zero. The second observation is 10 units below its fitted value.

The vertical axis runs from −12 to 12. Its ticks at −10, 0 and 10 use literal labels, so the minus sign stays
the same in every culture. A faint grid line continues each tick across the plot. The lowest one passes through the
second observation.

The panel shows the signed errors against the fitted values as blue discs. The solid line at zero has the color of the
axes at half opacity. It lies above the grid. It has no title, so it is not a series. The table for `residuals` keeps
each pair in input order. When a Numerics least-squares result is available, pass it directly to `Plots.Residuals` or
`Plots.residualsOfFit` to keep the solver's own residuals.

## Run the sample

Run [Residuals.cs](Residuals.cs) or [Residuals.fsx](Residuals.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/Residuals/Residuals.cs -c Release --
dotnet fsi plot/samples/Residuals/Residuals.fsx
```

Both commands write `artifacts/plots/Residuals.svg` and print its description and path. Open the file in a browser. To
choose another directory, pass its path after `--` in C# or after the script name in F#.

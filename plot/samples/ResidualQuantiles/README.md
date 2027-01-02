# Compare the residuals of a table with normal quantiles

The table counts defects on four machines over five days. The model gives each machine and each day its own effect, and
assumes that the effect of the day is the same for every machine. A residual is the difference between a count and its
fitted value. An adjusted residual divides that difference by its standard error, so most of them lie between −2 and 2
if the model holds.

The plot puts the 20 adjusted residuals in order against standard normal quantiles. The dashed line joins equal values.
Most points are close to it. Machine C on Friday is not. It had 43 defects where the model expects 31.7, which gives a
residual of 2.83.

Each rank keeps the index of its cell in `SourceRows`. The program uses that index to find the machine and the day, and
names each cell whose residual is beyond 2. The points are a guide and not a test. The residuals are only
approximately normal, and they depend on each other because the fitted and observed totals agree.

Two cells with equal counts and equal totals have equal residuals, but the rounding in a fit can make them differ by
about 10⁻¹⁴. Their order is then arbitrary. To keep tied cells in the order of the table, round the residuals to nine
decimals before you draw them.

A cell has no adjusted residual if it is impossible or if the model always fits it exactly. The plot then fails and
reports the index of the cell. To leave such cells out, pass a column and `MissingObservationHandling.Omit`. The table
lists them in `OmittedRows`.

## Run the sample

Run [ResidualQuantiles.cs](ResidualQuantiles.cs) or [ResidualQuantiles.fsx](ResidualQuantiles.fsx) from the repository
root. Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/ResidualQuantiles/ResidualQuantiles.cs -c Release --
dotnet fsi plot/samples/ResidualQuantiles/ResidualQuantiles.fsx
```

Both commands write `artifacts/plots/ResidualQuantiles.svg` and print its description and path. Open the file in a
browser. To choose another directory, pass its path after `--` in C# or after the script name in F#.

# Draw estimates with horizontal error bars

Each dot marks an estimate. The short vertical lines at the ends of each error bar mark its lower and upper limits.
The stage numbers are labels. The sample sets their order from bottom to top, even though the input rows arrive in
the order 10, 70, 40.

| Stage | Lower limit | Estimate | Upper limit |
| ---: | ---: | ---: | ---: |
| 40 | 4 | 5 | 7 |
| 10 | 1 | 2 | 3 |
| 70 | 2 | 2 | 2 |

At stage 70 both limits equal the estimate, so the error bar has zero width.

## Run the sample

From the repository root, run the [C# app](EstimatesAndRanges.cs) or the [F# script](EstimatesAndRanges.fsx).
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/EstimatesAndRanges/EstimatesAndRanges.cs -c Release --
dotnet fsi plot/samples/EstimatesAndRanges/EstimatesAndRanges.fsx
```

Both commands write `artifacts/plots/EstimatesAndRanges.svg` and print its description and path. Open the file in a
browser. To choose another directory, pass its path after `--` in C# or after the script name in F#.

# Compare a density histogram with a model

The bars count eight observations in four intervals of width one. Their heights are 1/8, 3/8, 3/8 and 1/8,
so the total area is one. A triangular distribution on the same scale has its peak at 2.

The curve samples the model density at nine positions from 0 to 4, half a unit apart. The grid includes the
peak, so the straight segments follow the two sides of the triangle. The prepared table for `model` contains
those nine positions and their densities.

## Run the sample

Run [FunctionCurve.cs](FunctionCurve.cs) or [FunctionCurve.fsx](FunctionCurve.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/FunctionCurve/FunctionCurve.cs -c Release --
dotnet fsi plot/samples/FunctionCurve/FunctionCurve.fsx
```

Both commands write `artifacts/plots/FunctionCurve.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.

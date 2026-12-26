# Least squares and multiple regression benchmarks

The [benchmarks](Axiotypic.Numerics.Benchmarks/LeastSquaresBenchmarks.cs) use a PCG64-DXSM stream seeded with 1793. Each
design has a constant column and either three or twelve predictors. The response is a linear combination of the columns
plus uniform noise. Regression takes the predictor view and fits its own intercept.

- `QrCoefficientsOnly` solves with a previously computed pivoted QR and a caller-supplied destination.
- `SolveFromFactors` reuses a scaled least-squares design. It refines the solution and returns coefficients,
  fitted values and residuals.
- `FactorAndSolve` includes copying, scaling and factoring the same design.
- `FitRegression` also computes coefficient covariance, standard errors and model statistics.
- `PredictOne` predicts the response for one row of an already fitted model.

## Measurements

With 2,048 observations and 12 predictors, fitting a new response to an existing design took 167 µs and allocated
about 32 KiB. Factoring and solving took 723 µs and allocated about 467 KiB. A full regression took 742 µs. The QR
coefficients-only solve and single-row prediction had no managed allocations after warmup. The `FactorAndSolve` and
`FitRegression` times include a slower copy of the design to columns than the library makes now.

| Method | Observations | Predictors | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: | ---: |
| QrCoefficientsOnly | 128 | 3 | 524.45 ns | 0.986 ns | 0 B |
| SolveFromFactors | 128 | 3 | 6,248.56 ns | 8.270 ns | 2288 B |
| FactorAndSolve | 128 | 3 | 13,132.32 ns | 190.509 ns | 11872 B |
| FitRegression | 128 | 3 | 13,280.50 ns | 226.336 ns | 12608 B |
| PredictOne | 128 | 3 | 23.67 ns | 0.887 ns | 0 B |
| QrCoefficientsOnly | 128 | 12 | 1,618.59 ns | 1.596 ns | 0 B |
| SolveFromFactors | 128 | 12 | 9,937.94 ns | 67.117 ns | 2432 B |
| FactorAndSolve | 128 | 12 | 35,417.39 ns | 374.903 ns | 30672 B |
| FitRegression | 128 | 12 | 42,120.77 ns | 343.157 ns | 34144 B |
| PredictOne | 128 | 12 | 65.55 ns | 0.096 ns | 0 B |
| QrCoefficientsOnly | 2048 | 3 | 7,558.68 ns | 46.626 ns | 0 B |
| SolveFromFactors | 2048 | 3 | 105,873.04 ns | 552.513 ns | 33008 B |
| FactorAndSolve | 2048 | 3 | 189,749.05 ns | 2,699.100 ns | 180832 B |
| FitRegression | 2048 | 3 | 208,447.46 ns | 9,412.840 ns | 181568 B |
| PredictOne | 2048 | 3 | 23.39 ns | 0.061 ns | 0 B |
| QrCoefficientsOnly | 2048 | 12 | 24,402.95 ns | 143.209 ns | 0 B |
| SolveFromFactors | 2048 | 12 | 166,683.33 ns | 477.634 ns | 33152 B |
| FactorAndSolve | 2048 | 12 | 723,382.58 ns | 34,582.941 ns | 477733 B |
| FitRegression | 2048 | 12 | 741,790.94 ns | 5,565.105 ns | 481212 B |
| PredictOne | 2048 | 12 | 68.37 ns | 0.447 ns | 0 B |

## Reproduce

These short local measurements used an Intel Core Ultra 9 285H on Windows 11, .NET 11.0.1 x64, SDK 11.0.101 and
BenchmarkDotNet 0.16.0-preview.2. The run used one process on two performance cores, which `--affinity 12288` selects
on that processor. Leave that option out on another. Means, standard deviations and managed allocations are per call.
Timing varies with processor speed and machine load. Run from the repository root.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*LeastSquaresBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --inProcess --affinity 12288 `
    --artifacts BenchmarkDotNet.Artifacts/LeastSquaresBenchmarks
```

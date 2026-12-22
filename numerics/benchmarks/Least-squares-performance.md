# Least squares and multiple regression benchmarks

The [benchmarks](Axiotypic.Numerics.Benchmarks/LeastSquaresBenchmarks.cs) use a
PCG64-DXSM stream seeded with 1793. Each design has a constant column and either
three or twelve predictors. The response is a linear combination of the columns
plus uniform noise. Regression takes the predictor view and fits its own intercept.

- `QrCoefficientsOnly` solves with a previously computed pivoted QR and a caller-supplied destination.
- `SolveFromFactors` reuses a scaled least-squares design. It refines the solution and returns coefficients,
  fitted values and residuals.
- `FactorAndSolve` includes copying, scaling and factoring the same design.
- `FitRegression` also computes coefficient covariance, standard errors and model statistics.
- `PredictOne` predicts the response for one row of an already fitted model.

## Measurements

With 2,048 observations and 12 predictors, fitting a new response to an existing
design took 453 µs and allocated about 33 KiB. Factoring and solving took 995 µs
and allocated about 467 KiB. A full regression took 1.07 ms. The QR
coefficients-only solve and single-row prediction had no managed allocations after
warmup.

| Method | Observations | Predictors | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: | ---: |
| QrCoefficientsOnly | 128 | 3 | 522.24 ns | 0.396 ns | 0 B |
| SolveFromFactors | 128 | 3 | 9,643.91 ns | 87.691 ns | 2472 B |
| FactorAndSolve | 128 | 3 | 15,857.40 ns | 46.557 ns | 12056 B |
| FitRegression | 128 | 3 | 19,406.00 ns | 112.856 ns | 12792 B |
| PredictOne | 128 | 3 | 19.43 ns | 0.274 ns | 0 B |
| QrCoefficientsOnly | 128 | 12 | 1,442.81 ns | 21.093 ns | 0 B |
| SolveFromFactors | 128 | 12 | 20,637.90 ns | 178.737 ns | 2976 B |
| FactorAndSolve | 128 | 12 | 51,345.23 ns | 1,818.194 ns | 31216 B |
| FitRegression | 128 | 12 | 60,584.57 ns | 2,120.713 ns | 34688 B |
| PredictOne | 128 | 12 | 55.42 ns | 0.565 ns | 0 B |
| QrCoefficientsOnly | 2048 | 3 | 7,406.98 ns | 5.347 ns | 0 B |
| SolveFromFactors | 2048 | 3 | 201,606.38 ns | 1,786.371 ns | 33192 B |
| FactorAndSolve | 2048 | 3 | 315,072.34 ns | 1,766.559 ns | 181016 B |
| FitRegression | 2048 | 3 | 343,941.78 ns | 307.513 ns | 181752 B |
| PredictOne | 2048 | 3 | 20.92 ns | 0.596 ns | 0 B |
| QrCoefficientsOnly | 2048 | 12 | 22,756.66 ns | 67.039 ns | 0 B |
| SolveFromFactors | 2048 | 12 | 453,210.27 ns | 14,184.432 ns | 33696 B |
| FactorAndSolve | 2048 | 12 | 995,381.73 ns | 4,690.751 ns | 478236 B |
| FitRegression | 2048 | 12 | 1,071,881.15 ns | 6,339.529 ns | 481661 B |
| PredictOne | 2048 | 12 | 54.39 ns | 0.256 ns | 0 B |

## Reproduce

These short local measurements used an Intel Core i9-14900K on Windows 11, .NET
11.0.1 x64, SDK 11.0.101 and BenchmarkDotNet 0.16.0-preview.2. The run used one
process on two performance cores, which `--affinity 1280` selects on that
processor. Leave that option out on another. Means, standard deviations and
managed allocations are per call. Timing varies with processor speed and machine
load. Run from the repository root.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*LeastSquaresBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --inProcess --affinity 1280 `
    --artifacts BenchmarkDotNet.Artifacts/LeastSquaresBenchmarks
```

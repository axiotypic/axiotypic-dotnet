# SVD, symmetric eigenproblems and minimum-norm benchmarks

The [benchmarks](Axiotypic.Numerics.Benchmarks/SpectralBenchmarks.cs) use a
PCG64-DXSM stream seeded with 11003. For order n the design has 4n rows and n
columns. The wide input is its strided transpose. A separate symmetric n by n
matrix uses independent draws in the lower triangle mirrored into the upper triangle.

- `SingularValues` and `Eigenvalues` compute only the spectrum. `TallSvd`,
  `WideSvd` and `Eigenpairs` also compute and store the vectors.
- `QrFit` and `SvdFit` include factorization, coefficients, fitted values and
  residuals for the same full-rank design. `DeficientFit` repeats the SVD fit
  with the last column replaced by a copy of the first.
- `ReuseQr` and `ReuseSvd` solve for coefficients with a caller-supplied destination
  and previously computed factors. `PseudoInverse` builds the entire inverse from
  a previously computed SVD.

## Measurements

On the 128 by 32 design, a full QR fit took 174 µs and allocated 71,640 bytes. The
minimum-norm fit took 360 µs and allocated 44,616 bytes. For a new response,
computing just the coefficients from the existing SVD took 7.8 µs and had no
measured managed allocations. Forming the pseudoinverse separately took 404 µs
before applying it to any response.

For a symmetric matrix of order 32, computing eigenvalues took 146 µs and
computing eigenpairs took 163 µs. The values-only path used about half the
managed memory. Treat small timing differences cautiously given the variation
between iterations in these short runs.

| Method | Order | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: |
| SingularValues | 8 | 6,343.7 ns | 6.67 ns | 2312 B |
| TallSvd | 8 | 6,763.5 ns | 50.39 ns | 2904 B |
| WideSvd | 8 | 7,813.9 ns | 217.59 ns | 2904 B |
| Eigenvalues | 8 | 4,234.6 ns | 12.17 ns | 624 B |
| Eigenpairs | 8 | 4,379.1 ns | 5.16 ns | 1192 B |
| QrFit | 8 | 8,340.8 ns | 102.01 ns | 5976 B |
| SvdFit | 8 | 10,161.3 ns | 151.56 ns | 3720 B |
| DeficientFit | 8 | 10,139.5 ns | 43.71 ns | 3720 B |
| ReuseQr | 8 | 329.9 ns | 0.35 ns | 0 B |
| ReuseSvd | 8 | 548.4 ns | 4.45 ns | 0 B |
| PseudoInverse | 8 | 4,866.9 ns | 17.71 ns | 2224 B |
| SingularValues | 32 | 279,066.3 ns | 997.42 ns | 33608 B |
| TallSvd | 32 | 305,938.3 ns | 267.79 ns | 41880 B |
| WideSvd | 32 | 319,933.9 ns | 310.62 ns | 41880 B |
| Eigenvalues | 32 | 145,808.1 ns | 1,057.23 ns | 8496 B |
| Eigenpairs | 32 | 163,079.0 ns | 134.48 ns | 16744 B |
| QrFit | 32 | 173,910.2 ns | 484.33 ns | 71640 B |
| SvdFit | 32 | 359,662.1 ns | 1,288.93 ns | 44616 B |
| DeficientFit | 32 | 359,364.0 ns | 1,115.55 ns | 44616 B |
| ReuseQr | 32 | 4,329.2 ns | 7.67 ns | 0 B |
| ReuseSvd | 32 | 7,840.0 ns | 18.16 ns | 0 B |
| PseudoInverse | 32 | 403,739.0 ns | 1,324.47 ns | 33328 B |

## Reproduce

These short local measurements used an Intel Core i9-14900K on Windows 11, .NET
11.0.1 x64, SDK 11.0.101 and BenchmarkDotNet 0.16.0-preview.2. The run used one
process on two performance cores, which `--affinity 1280` selects on that
processor. Leave that option out on another. Means, standard deviations and
managed allocations are per call after warmup. The seeded inputs exercise ordinary
finite arithmetic. Exceptional projections or sums can allocate additional storage
for exact products.

Run from the repository root.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*SpectralBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --inProcess --affinity 1280 `
    --artifacts BenchmarkDotNet.Artifacts/SpectralBenchmarks
```

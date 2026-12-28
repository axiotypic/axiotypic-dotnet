# SVD, symmetric eigenproblems and minimum-norm benchmarks

The [benchmarks](Axiotypic.Numerics.Benchmarks/SpectralBenchmarks.cs) use a PCG64-DXSM stream seeded with 11003. For
order n the design has 4n rows and n columns. The wide input is its strided transpose. A separate symmetric n by n
matrix uses independent draws in the lower triangle mirrored into the upper triangle.

- `SingularValues` and `Eigenvalues` compute only the spectrum. `TallSvd`,
  `WideSvd` and `Eigenpairs` also compute and store the vectors.
- `QrFit` and `SvdFit` include factorization, coefficients, fitted values and residuals for the same full-rank design.
  `DeficientFit` repeats the SVD fit with the last column replaced by a copy of the first.
- `ReuseQr` and `ReuseSvd` solve for coefficients with a caller-supplied destination and previously computed factors.
  `PseudoInverse` builds the entire inverse from a previously computed SVD.

## Measurements

On the 128 by 32 design, a full QR fit took 115 µs and allocated 70,336 bytes. The minimum-norm fit took 352 µs and
allocated 44,616 bytes. For a new response, computing just the coefficients from the existing SVD took 7.1 µs and had
no measured managed allocations. Forming the pseudoinverse separately took 75 µs before applying it to any response. It
rents its workspace, so the 32 by 128 result was its only allocation. When a row ends with an incomplete vector,
the scalar calculation reuses a buffer with one weight per retained singular value.

For a symmetric matrix of order 32, computing eigenvalues took 144 µs and computing eigenpairs took 159 µs with Jacobi
rotations. The values-only path used about half the managed memory. Treat small timing differences cautiously given the
variation between iterations in these short runs.

The order 32 times that include an SVD come from sweeps alone. The library now
[rotates](../Linear-algebra.md#singular-value-decomposition) a 128 by 32 matrix in blocks first, which takes less time.
The order 32 times of `Eigenvalues` and `Eigenpairs` come from Jacobi rotations. The library now uses a
[faster method](#symmetric-matrices-of-a-higher-order) at that order. The times with an SVD also predate the compensated
sums in each sweep, with which a small matrix can take up to 25% longer.

| Method | Order | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: |
| SingularValues | 8 | 6,796.4 ns | 110.59 ns | 2312 B |
| TallSvd | 8 | 7,103.1 ns | 65.95 ns | 2904 B |
| WideSvd | 8 | 8,011.4 ns | 78.78 ns | 2904 B |
| Eigenvalues | 8 | 4,174.2 ns | 50.63 ns | 624 B |
| Eigenpairs | 8 | 4,411.0 ns | 27.45 ns | 1192 B |
| QrFit | 8 | 5,801.9 ns | 44.38 ns | 5632 B |
| SvdFit | 8 | 10,668.5 ns | 151.22 ns | 3720 B |
| DeficientFit | 8 | 10,739.7 ns | 50.82 ns | 3720 B |
| ReuseQr | 8 | 343.2 ns | 0.74 ns | 0 B |
| ReuseSvd | 8 | 512.6 ns | 1.94 ns | 0 B |
| PseudoInverse | 8 | 2,019.0 ns | 6.09 ns | 2072 B |
| SingularValues | 32 | 280,056.6 ns | 883.66 ns | 33608 B |
| TallSvd | 32 | 293,574.5 ns | 2,212.87 ns | 41880 B |
| WideSvd | 32 | 310,941.6 ns | 1,085.05 ns | 41880 B |
| Eigenvalues | 32 | 143,784.6 ns | 819.16 ns | 8496 B |
| Eigenpairs | 32 | 158,554.9 ns | 655.91 ns | 16744 B |
| QrFit | 32 | 114,884.0 ns | 1,822.78 ns | 70336 B |
| SvdFit | 32 | 352,347.6 ns | 7,143.52 ns | 44616 B |
| DeficientFit | 32 | 359,584.5 ns | 9,714.88 ns | 44616 B |
| ReuseQr | 32 | 3,930.9 ns | 66.08 ns | 0 B |
| ReuseSvd | 32 | 7,120.4 ns | 38.61 ns | 0 B |
| PseudoInverse | 32 | 74,931.3 ns | 116.85 ns | 32792 B |

## Symmetric matrices of a higher order

`SymmetricEigenBenchmarks` decomposes Gram matrices of designs generated with a seeded PCG64-DXSM stream. With one unit,
the columns have similar norms. With two, half the columns are scaled by a million. The library then [uses Jacobi
rotations](../Linear-algebra.md#symmetric-eigenproblems) at every order. The table compares it with Jacobi rotations
alone. Times are means in microseconds.

| Order | Units | Values, Jacobi | Pairs, Jacobi | Values, library | Pairs, library |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 8 | 1 | 8.0 | 8.3 | 8.0 | 8.3 |
| 16 | 1 | 51 | 54 | 14 | 26 |
| 32 | 1 | 305 | 343 | 54 | 107 |
| 64 | 1 | 2,206 | 2,620 | 204 | 375 |
| 128 | 1 | 17,357 | 21,076 | 871 | 1,717 |
| 256 | 1 | 156,499 | 188,030 | 3,639 | 9,367 |
| 8 | 2 | 7.0 | 7.4 | 7.0 | 7.4 |
| 16 | 2 | 43 | 46 | 44 | 48 |
| 32 | 2 | 273 | 348 | 282 | 315 |
| 64 | 2 | 2,026 | 2,400 | 2,070 | 2,443 |
| 128 | 2 | 16,658 | 20,159 | 16,810 | 20,457 |
| 256 | 2 | 147,425 | 177,128 | 146,966 | 178,008 |

At order 256 with one unit, the reduction to tridiagonal form took 1/20 of the time for eigenpairs and 1/43 for
eigenvalues alone. With two units, the attempt at a reduction added at most 5%. The difference for pairs of order 32
with two units is noise. The standard deviation of the 348 µs is 46 µs.

These measurements used one thread of a virtual machine with an Intel Xeon at 2.8 GHz, on Linux x64 with SDK 11.0.101.
Use the command below with `--filter "*SymmetricEigenBenchmarks*"` and without `--affinity`. The run had two warmup and
five measured iterations of 100 ms.

## Reproduce

The other short local measurements used an Intel Core Ultra 9 285H on Windows 11, .NET 11.0.1 x64, SDK 11.0.101 and
BenchmarkDotNet 0.16.0-preview.2. The run used one process on two performance cores, which `--affinity 12288` selects
on that processor. Leave that option out on another. Means, standard deviations and managed allocations are per call
after warmup. The seeded inputs exercise ordinary finite arithmetic. Exceptional projections or sums can allocate
additional storage for exact products.

Run from the repository root.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*SpectralBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --inProcess --affinity 12288 `
    --artifacts BenchmarkDotNet.Artifacts/SpectralBenchmarks
```

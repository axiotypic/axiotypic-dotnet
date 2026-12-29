# Dense matrix operations and batched solves

On one thread of an Intel Xeon at 2.10 GHz with 512-bit vectors, a 256 by 256 matrix product took 0.61 ms in double
precision and 0.30 ms in single precision. On a Windows computer, batching 128 columns for a lower triangular factor of
order 128 took 212 µs, compared with 501 µs for individual columns. For a single column use the vector API. The timings
below are the mean ± standard deviation in microseconds per call. All 50 cases measured zero managed bytes allocated per
call after warm-up. Renting workspace on a cold call or recovering from extreme arithmetic can allocate.

## Matrix products

[DenseProductBenchmarks](Axiotypic.Numerics.Benchmarks/DenseProductBenchmarks.cs) compares `Matrix.Multiply` with a
scalar three-loop implementation using the same arrays, precision and physical layout. Each case checks the output
against the scalar loop before timing. Speedup is the scalar mean divided by the product mean.

| Shape | A | B | Layout |
| --- | ---: | ---: | --- |
| Small | 32 × 32 | 32 × 32 | Contiguous |
| Square | 256 × 256 | 256 × 256 | Contiguous |
| Tall | 4096 × 32 | 32 × 64 | Contiguous |
| Padded | 127 × 65 | 65 × 35 | Five padding elements after each row of B |
| Transposed | 256 × 64 | 64 × 128 | B stored as 128 × 64 and transposed on read |

| Precision | Shape | Scalar (µs) | Product (µs) | Speedup |
| --- | --- | ---: | ---: | ---: |
| double | Padded | 166.611 ± 4.059 | 47.645 ± 5.386 | 3.50× |
| double | Small | 18.725 ± 0.325 | 3.738 ± 0.810 | 5.01× |
| double | Square | 13682.484 ± 262.834 | 1995.767 ± 227.153 | 6.86× |
| double | Tall | 4663.210 ± 48.396 | 1093.753 ± 0.914 | 4.26× |
| double | Transposed | 1182.088 ± 33.405 | 401.913 ± 52.308 | 2.94× |
| float | Padded | 156.166 ± 5.987 | 35.996 ± 1.532 | 4.34× |
| float | Small | 18.892 ± 0.133 | 2.334 ± 0.028 | 8.09× |
| float | Square | 12364.321 ± 141.632 | 1065.273 ± 139.875 | 11.61× |
| float | Tall | 4924.042 ± 105.022 | 572.047 ± 11.059 | 8.61× |
| float | Transposed | 1166.517 ± 15.034 | 342.362 ± 48.462 | 3.41× |

A product with at least 16 rows, 32 terms in each sum and 10,000 scalar products in all works in blocks. The kernel
copies 128 terms of up to 256 columns of the right operand to contiguous storage, so that they stay in cache. It then
adds the products of four rows and three vectors of columns at a time. It uses fused multiply-add where the processor
has it, and 512-bit vectors where .NET reports that they are fast and there are at least two of them to fill. The
rows of a transposed left operand are copied as well, unless there are only one or two vectors of columns. The kernel
applies α and β once, to the whole sum.

Smaller products use a simpler loop over four rows and one vector of columns. A transposed right operand can
instead put both inputs of each dot product in contiguous storage. The product then reads 32 rows of that
operand at a time, which keeps them in cache. Except in the smallest products, other layouts use dot products of
blocks copied to contiguous storage.

The Windows times above come from an earlier kernel, the one at commit `22f4ec0`. The times below compare it with the
current one, on one thread of a shared 4-core Intel Xeon virtual machine at 2.10 GHz, with Linux x64 and .NET 11.0.1.
The runs with 256-bit vectors set `DOTNET_EnableAVX512=0`. The transposed case does not use this kernel.

| Precision | Shape | Earlier (µs) | 256-bit (µs) | Speedup | 512-bit (µs) | Speedup |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| double | Padded | 73.39 ± 0.87 | 21.86 ± 0.07 | 3.36× | 19.95 ± 0.09 | 3.68× |
| double | Small | 9.18 ± 0.29 | 3.45 ± 0.04 | 2.66× | 2.52 ± 0.01 | 3.64× |
| double | Square | 4225.78 ± 23.27 | 1044.65 ± 49.17 | 4.05× | 608.97 ± 2.75 | 6.94× |
| double | Tall | 2228.23 ± 58.18 | 780.19 ± 12.63 | 2.86× | 578.21 ± 2.29 | 3.85× |
| double | Transposed | 829.79 ± 8.49 | 833.31 ± 1.06 | 1.00× | 807.61 ± 0.89 | 1.03× |
| float | Padded | 41.58 ± 2.37 | 15.02 ± 0.10 | 2.77× | 10.28 ± 0.07 | 4.05× |
| float | Small | 4.38 ± 0.03 | 2.13 ± 0.01 | 2.06× | 1.90 ± 0.02 | 2.30× |
| float | Square | 2015.33 ± 13.40 | 554.73 ± 0.58 | 3.63× | 303.92 ± 1.55 | 6.63× |
| float | Tall | 1042.57 ± 8.38 | 403.30 ± 2.54 | 2.59× | 274.69 ± 1.49 | 3.80× |
| float | Transposed | 695.80 ± 1.82 | 700.38 ± 1.55 | 0.99× | 688.22 ± 6.64 | 1.01× |

[LargeProductBenchmarks](Axiotypic.Numerics.Benchmarks/LargeProductBenchmarks.cs)
multiplies two contiguous square matrices, A and B.

| Precision | Order | Earlier (ms) | 256-bit (ms) | Speedup | 512-bit (ms) | Speedup |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| double | 1024 | 175.8 ± 0.9 | 63.7 ± 0.4 | 2.76× | 40.0 ± 0.3 | 4.39× |
| double | 2048 | 1456.2 ± 7.7 | 536.9 ± 2.6 | 2.71× | 339.0 ± 6.0 | 4.29× |
| double | 1024, A transposed | 370.6 ± 9.7 | 74.9 ± 0.2 | 4.94× | 46.8 ± 1.4 | 7.91× |
| double | 2048, A transposed | 4429.5 ± 24.1 | 642.4 ± 2.1 | 6.90× | 436.7 ± 4.9 | 10.14× |
| float | 1024 | 89.9 ± 0.6 | 32.5 ± 0.4 | 2.76× | 18.5 ± 0.1 | 4.85× |
| float | 2048 | 723.1 ± 3.9 | 273.0 ± 2.1 | 2.65× | 161.2 ± 4.0 | 4.49× |
| float | 1024, A transposed | 164.7 ± 3.1 | 36.5 ± 0.1 | 4.51× | 24.3 ± 0.1 | 6.78× |
| float | 2048, A transposed | 1648.3 ± 18.3 | 331.1 ± 6.6 | 4.98× | 229.6 ± 1.5 | 7.18× |

A separate program compared the best times of 160 narrow products, with 4 to 32 columns and 16 to 400 rows. Of those
that use this kernel, two were more than 3% slower than before. Both took about 5% longer: 16 × 300 by 300 × 7 in
double precision, and 16 × 300 by 300 × 12 in single precision. A product with fewer columns than one `Vector<T>`
holds does not use this kernel.

The runs in the last two tables added `--inProcess` to the command below. To time the earlier kernel, copy
`DenseProductBenchmarks.cs`, `LargeProductBenchmarks.cs` and `BenchmarkCheck.cs` into the same project in a checkout
of its commit.

## Solves and symmetric operations

[DenseSolveBenchmarks](Axiotypic.Numerics.Benchmarks/DenseSolveBenchmarks.cs) uses A = I + 11ᵀ of order 128, where 1
is the vector of ones. Setup verifies the log determinant against log(129) and each full solve against the analytical
inverse I − 11ᵀ/129. Factorizations and destination allocation happen in setup. All solves use double precision.
Each column of B is one right-hand side.

| Operation | 1 column (µs) | 16 columns (µs) | 128 columns (µs) |
| --- | ---: | ---: | ---: |
| LowerColumns | 3.544 ± 0.027 | 55.658 ± 0.496 | 501.481 ± 11.091 |
| LowerBatch | 9.678 ± 0.084 | 52.508 ± 0.909 | 211.714 ± 2.974 |
| Cholesky | 19.394 ± 1.621 | 98.785 ± 0.597 | 446.008 ± 1.759 |
| Lu | 22.133 ± 0.296 | 98.711 ± 0.880 | 455.192 ± 29.770 |
| Qr | 56.295 ± 1.495 | 215.470 ± 26.912 | 1589.403 ± 10.730 |
| Gram | 0.093 ± 0.000 | 3.753 ± 0.074 | 170.642 ± 1.086 |
| RankUpdate | 0.091 ± 0.000 | 3.708 ± 0.003 | 190.035 ± 2.427 |
| LogDeterminant | 0.874 ± 0.004 | 0.788 ± 0.152 | 0.863 ± 0.015 |
| MatrixVector | 0.364 ± 0.061 | 0.925 ± 0.105 | 2.293 ± 0.010 |
| TriangularBatch | 9.353 ± 0.017 | 49.285 ± 2.162 | 207.644 ± 1.794 |

- `LowerColumns` gathers each column, calls `SolveLower` in place and scatters the answer. `LowerBatch` solves the same
  problem with `SolveLowerMany`. `TriangularBatch` uses an explicit lower factor produced in setup.
- Cholesky, LU and column-pivoted QR solve AX = B from stored factors. The batch processes up to 32 columns at a time.
  The cost of preparing a panel outweighs the savings for one column on this machine.
- `Gram` computes BᵀB. `RankUpdate` computes BᵀB − C using the lower triangle of C. `MatrixVector` multiplies B by a
  vector of matching length. `LogDeterminant` always reads the same factor, independent of column count.

The times of the batches come from an earlier loop, which read and wrote the sums of an equation once for each row
already solved. The current loop does that only for the first few equations and where the processor has no fused
multiply-add for vectors. For the others it keeps the sums of up to eight vectors of columns in registers while
it goes through all of the solved rows.

## Reproduce

Run from a clean checkout. BenchmarkDotNet searches by project name, so an
extracted copy of the benchmark project under `artifacts` can interfere.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*DenseProductBenchmarks*" "*LargeProductBenchmarks*" "*DenseSolveBenchmarks*" --job Short `
    --warmupCount 3 --iterationCount 5 --iterationTime 150 --unrollFactor 1 `
    --artifacts BenchmarkDotNet.Artifacts/DenseOperations
```

BenchmarkDotNet 0.16.0-preview.2 ran on Windows 11 with an Intel Core Ultra 9 285H, .NET 11.0.1 x64 and SDK 11.0.101.
Each case used one launch and three warm-ups followed by five measured iterations targeting 150 ms. These short runs
characterize this machine. Compare both timing and accuracy on the intended hardware before choosing a layout. See
[dense linear algebra](../Linear-algebra.md) for precision, overlap and shape rules.

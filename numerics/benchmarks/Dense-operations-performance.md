# Dense matrix operations and batched solves

On this Windows x64 machine the 256 by 256 matrix product took 2.00 ms in double
precision and 1.07 ms in single precision, before the change to the product that is
described below. For a lower triangular factor of order
128, batching 128 columns took 212 µs compared with 501 µs for individual columns.
For a single column use the vector API. The timings below are the mean ± standard
deviation in microseconds per call. All 50 cases measured zero managed bytes
allocated per call after warm-up. Renting workspace on a cold call or recovering
from extreme arithmetic can allocate.

## Matrix products

[DenseProductBenchmarks](Axiotypic.Numerics.Benchmarks/DenseProductBenchmarks.cs)
compares `Matrix.Multiply` with a scalar three-loop implementation using the same
arrays, precision and physical layout. Each case checks the output against the
scalar loop before timing. Speedup is the scalar mean divided by the product mean.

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

The product kernel accumulates four rows by one vector of columns when the layout
permits. With at least 16 rows on the left and 32 terms in each sum, it first
copies the columns of the right operand to contiguous storage, at most 32 at a
time. A transposed left operand changes this rule. If the product takes at least
four vectors of columns at a time, it also copies the rows of that operand, four at
a time. It takes fewer when there are few columns or many terms. It then copies only
the right operand, and only if that spans at least a megabyte. It never copies a
right operand that repeats one row. A transposed right operand can instead put both
inputs of each dot product in contiguous storage. The product then reads 32 rows of
that operand at a time, which keeps them in cache. Except in the smallest products,
the columns left over and other layouts use dot products of blocks copied to
contiguous storage.

The Windows times above come from an earlier kernel, which copied columns only when
the right operand held at least a megabyte. These times compare the two kernels on
a shared 4-core Intel Xeon virtual machine at 2.10 GHz, with Linux x64 and 256-bit
vectors. Large is the product of two contiguous 1024 × 1024 matrices. The results
of both kernels are equal bit for bit.

| Precision | Shape | Earlier kernel (µs) | Product (µs) | Speedup |
| --- | --- | ---: | ---: | ---: |
| double | Large | 208959.239 ± 6163.226 | 100442.642 ± 937.721 | 2.08× |
| double | Padded | 76.431 ± 0.403 | 36.259 ± 0.826 | 2.11× |
| double | Small | 8.652 ± 0.144 | 4.636 ± 0.258 | 1.87× |
| double | Square | 3998.857 ± 34.309 | 1519.159 ± 13.356 | 2.63× |
| double | Tall | 2302.797 ± 19.235 | 916.776 ± 10.731 | 2.51× |
| double | Transposed | 857.994 ± 15.940 | 826.406 ± 4.961 | 1.04× |
| float | Large | 97324.663 ± 1080.448 | 48347.388 ± 285.542 | 2.01× |
| float | Padded | 41.251 ± 1.186 | 21.530 ± 0.358 | 1.92× |
| float | Small | 4.368 ± 0.051 | 2.313 ± 0.037 | 1.89× |
| float | Square | 1869.374 ± 29.072 | 712.587 ± 10.842 | 2.62× |
| float | Tall | 1061.374 ± 16.570 | 455.250 ± 6.257 | 2.33× |
| float | Transposed | 738.100 ± 7.634 | 738.892 ± 20.542 | 1.00× |

The transposed case does not use this kernel. These runs added `--inProcess` to the
command below.

## Solves and symmetric operations

[DenseSolveBenchmarks](Axiotypic.Numerics.Benchmarks/DenseSolveBenchmarks.cs)
uses A = I + 11ᵀ of order 128, where 1 is the vector of ones. Setup verifies the
log determinant against log(129) and each full solve against the analytical
inverse I − 11ᵀ/129. Factorizations and destination allocation happen in setup.
All solves use double precision. Each column of B is one right-hand side.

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

- `LowerColumns` gathers each column, calls `SolveLower` in place and scatters
  the answer. `LowerBatch` solves the same problem with `SolveLowerMany`.
  `TriangularBatch` uses an explicit lower factor produced in setup.
- Cholesky, LU and column-pivoted QR solve AX = B from stored factors.
  The batch processes up to 32 columns at a time. The cost of preparing a panel
  outweighs the savings for one column on this machine.
- `Gram` computes BᵀB. `RankUpdate` computes BᵀB − C using the lower triangle
  of C. `MatrixVector` multiplies B by a vector of matching length.
  `LogDeterminant` always reads the same factor, independent of column count.

## Reproduce

Run from a clean checkout. BenchmarkDotNet searches by project name, so an
extracted copy of the benchmark project under `artifacts` can interfere.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*DenseProductBenchmarks*" "*DenseSolveBenchmarks*" --job Short `
    --warmupCount 3 --iterationCount 5 --iterationTime 150 --unrollFactor 1 `
    --artifacts BenchmarkDotNet.Artifacts/DenseOperations
```

BenchmarkDotNet 0.16.0-preview.2 ran on Windows 11 with an Intel Core Ultra 9
285H, .NET 11.0.1 x64 and SDK 11.0.101. Each case used one launch and three
warm-ups followed by five measured iterations targeting 150 ms. These short
runs characterize this machine. Compare both timing and accuracy on the intended
hardware before choosing a layout. See [dense linear algebra](../Linear-algebra.md)
for precision, overlap and shape rules.

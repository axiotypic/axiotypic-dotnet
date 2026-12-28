# Dense linear algebra benchmarks

Order n gives n by n square inputs and 4n by n tall inputs. The dense matrices use PCG64-DXSM with seed 9214. The
symmetric matrices are strictly diagonally dominant with positive diagonals. Factorization cases include copying the
inputs and retaining the factors. Solve and Qᵀ cases reuse factors and caller-supplied destinations. The triangular
solve reads the lower half of the symmetric input.

## Measurements

At 256 by 64, Householder QR took 488 µs. Column pivoting with residual norms recomputed at each step took 523 µs.
Reusing the unpivoted factors for a new right-hand side took 13.6 µs. The solves and Qᵀ applications in this benchmark
allocated no managed memory after warmup. Solves with extreme values can allocate for exact products and separate
binary exponents. At order 64, LU took 16.6 µs and Cholesky 18.3 µs.

| Method | Order | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: |
| QrSquare | 16 | 2,410.5 ns | 34.44 ns | 2360 B |
| QrTall | 16 | 8,451.3 ns | 58.42 ns | 8504 B |
| QrTallPivoted | 16 | 9,716.7 ns | 73.01 ns | 8504 B |
| ApplyQTranspose | 16 | 901.7 ns | 1.87 ns | 0 B |
| SolveQrTall | 16 | 1,144.7 ns | 0.91 ns | 0 B |
| Lu | 16 | 886.2 ns | 11.10 ns | 2208 B |
| SolveLu | 16 | 555.6 ns | 3.30 ns | 0 B |
| Cholesky | 16 | 620.1 ns | 7.81 ns | 2104 B |
| SolveCholesky | 16 | 559.0 ns | 2.40 ns | 0 B |
| SolveLower | 16 | 314.4 ns | 0.73 ns | 0 B |
| QrSquare | 64 | 75,605.4 ns | 1,112.41 ns | 33656 B |
| QrTall | 64 | 487,760.4 ns | 1,648.91 ns | 132198 B |
| QrTallPivoted | 64 | 523,047.2 ns | 970.54 ns | 132208 B |
| ApplyQTranspose | 64 | 12,372.9 ns | 108.59 ns | 0 B |
| SolveQrTall | 64 | 13,618.6 ns | 28.80 ns | 0 B |
| Lu | 64 | 16,623.1 ns | 31.95 ns | 33120 B |
| SolveLu | 64 | 2,657.3 ns | 2.41 ns | 0 B |
| Cholesky | 64 | 18,258.9 ns | 299.65 ns | 32824 B |
| SolveCholesky | 64 | 2,733.9 ns | 11.19 ns | 0 B |
| SolveLower | 64 | 1,404.8 ns | 6.12 ns | 0 B |

## Large LU factorizations

`LuFactorization.Create` chooses its pivots one column at a time. If the smaller dimension is 72 or more, it factors
24 columns, and then subtracts their products from all of the columns after them. It makes the same subtractions as an
update of every row after each column, in the same order and with the same rounding, so the factors and the permutation
do not depend on the blocks. Smaller matrices, and processors that have no fused multiply-add for vectors, update every
row after each column. The times above are of such small matrices.

On an Apple M3 Max with 128-bit vectors, blocks made order 128 about 1.2 times as fast, order
256 1.7 times and order 1,024 2.1 times.

## Large Cholesky factorizations

`CholeskyFactorization.Create` factors a matrix of order 72 or more in blocks of 24 columns. Each block first subtracts
the products of all the columns before it, in one matrix product. The rest of the work then stays in cache. Smaller
matrices, and processors without vectors, use the earlier method, which computes one entry at a time.

[CholeskyBenchmarks](Axiotypic.Numerics.Benchmarks/CholeskyBenchmarks.cs) factors matrices of order n with entries
exp(-|i - j| / n), plus 0.01 on the diagonal. These times compare the method at commit `592725e` with the current one,
on one thread of a shared 4-core Intel Xeon virtual machine at 2.10 GHz, with Linux x64 and .NET 11.0.1. The runs with
256-bit vectors set `DOTNET_EnableAVX512=0`.

| Order | Earlier (µs) | 256-bit (µs) | Speedup | 512-bit (µs) | Speedup |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 16 | 1.616 ± 0.050 | 1.567 ± 0.020 | 1.03× | 1.638 ± 0.138 | 0.99× |
| 64 | 53.0 ± 0.3 | 52.9 ± 1.7 | 1.00× | 55.0 ± 1.3 | 0.96× |
| 256 | 1,170.9 ± 4.3 | 719.1 ± 12.4 | 1.63× | 600.8 ± 17.6 | 1.95× |
| 1,024 | 65,223 ± 573 | 19,023 ± 417 | 3.43× | 15,629 ± 430 | 4.17× |
| 2,048 | 508,318 ± 3,247 | 131,829 ± 2,527 | 3.86× | 89,369 ± 1,521 | 5.69× |

Orders 16 and 64 still use the earlier method, so their differences are noise.

### With pivoting

`CholeskyFactorization.CreatePivoted` chooses its columns one at a time. From order 72 on processors with vectors, it
factors 48 to 71 columns in the first block and up to 48 in each later block. After each block it subtracts the products
of those columns from the remaining matrix. The order and rounding of the subtractions are unchanged, so the factor
and permutation are identical to those from a single block. Smaller matrices use one block, as do all matrices on
processors without vectors.

The same benchmark compares the method at commit `0ac6e8e` with the current one, on the same machine.

| Order | Earlier (µs) | 256-bit (µs) | Speedup | 512-bit (µs) | Speedup |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 16 | 3.022 ± 0.021 | 1.753 ± 0.005 | 1.72× | 1.757 ± 0.022 | 1.72× |
| 64 | 68.7 ± 0.4 | 37.6 ± 1.2 | 1.83× | 35.7 ± 0.3 | 1.93× |
| 256 | 1,976.1 ± 5.6 | 944.7 ± 5.6 | 2.09× | 864.5 ± 4.6 | 2.29× |
| 1,024 | 88,665 ± 343 | 32,341 ± 216 | 2.74× | 23,841 ± 150 | 3.72× |
| 2,048 | 680,434 ± 9,680 | 243,169 ± 4,080 | 2.80× | 150,263 ± 2,328 | 4.53× |

One block holds every column at orders 16 and 64, so their gain comes from how the matrix
is read and stored. In a separate test, orders 1 to 4 took up to 65 ns longer than before.

When these times were taken, a block subtracted its products down the columns of the matrix. It now goes along the rows,
because each row of a large matrix is in another page of memory. On an Apple M3 Max with 128-bit vectors that made order
2,048 1.4 times as fast, and orders up to 1,024 did not change.

A matrix that fails the pivot test early now takes longer to reject. The current method copies and checks the whole
matrix before the first pivot, and each block updates all of the columns that are left. The earlier method read a column
only when it became a pivot. This separate test used 512-bit vectors and covariances of 2,048 points on a line, with a
smooth kernel and no noise. A shorter length scale lets more columns pass. Each time is the median of three runs.

| Columns factored before the failure | Earlier (ms) | Current (ms) |
| ---: | ---: | ---: |
| 18 | 4.7 | 15.1 |
| 54 | 7.2 | 15.9 |
| 125 | 19.1 | 32.8 |
| 245 | 48.2 | 50.6 |
| 492 | 127.8 | 87.2 |

In the same test at order 512, a rejection took at most 0.5 ms longer.

### Tiny entries

If a diagonal entry is below 1e-302, both methods first multiply its row and column by a power of two. This separate
test compares commit `3460621` with the current code on the matrices of the benchmark multiplied by 2⁻¹⁰²⁴, on the same
machine. That makes their entries about 5.6e-309. Each time is the median of three runs.

| Order | `Create` before (µs) | `Create` now (µs) | `CreatePivoted` before (µs) | `CreatePivoted` now (µs) |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 0.120 | 0.127 | 0.201 | 0.170 |
| 2 | 0.262 | 0.274 | 0.431 | 0.333 |
| 16 | 33.1 | 11.5 | 38.5 | 12.2 |
| 64 | 1,159 | 193 | 859 | 195 |
| 256 | 32,785 | 3,511 | 29,589 | 3,608 |
| 512 | 236,885 | 15,112 | 211,273 | 17,112 |

The processor is slow with numbers below 2.2e-308, and the scaling avoids most of the
work on them. `Create` takes up to 12 ns longer at orders 1 and 2.

If no diagonal entry is below 1e-302, both methods only check the diagonal. They also do less other work than at commit
`3460621`, which saves more time than the check takes. The median times changed as follows:

| Order | `Create` | `CreatePivoted` |
| ---: | ---: | ---: |
| 1 | -16% to -14% | -9% to -4% |
| 4 | -8% to -5% | -4% to -2% |
| 8 | -14% to -9% | -3% to -1% |
| 16 | -26% to -22% | -3% to -1% |
| 40 | -43% to -39% | -4% to -1% |

The runtime compiles the code to suit the first matrices that a program factors, so each range covers four starts.
The test program first factored many matrices of order 8, of order 100, of orders 4 and 64, or of orders 2, 8, 40
and 100. It holds three copies of each version, because the place of the code in memory also changes its speed. It
times all the copies in short batches, in a random order, and takes the lower quartile of the batches for each copy.
The median is over six runs and three copies.

## Inverses

[InverseBenchmarks](Axiotypic.Numerics.Benchmarks/InverseBenchmarks.cs) compares `GetInverse` with a call of `SolveMany`
for the columns of the identity matrix. The factorization is not part of the time. The benchmark also has a block
diagonal matrix, because the zeros of a sparse factor need a check that a dense one does not. The times below are for a
dense matrix and one thread of a shared 4-core Intel Xeon virtual machine at 2.80 GHz, with Linux x64, .NET 11.0.1 and
512-bit vectors.

| Order | Cholesky `SolveMany` (µs) | Cholesky `GetInverse` (µs) | LU `SolveMany` (µs) | LU `GetInverse` (µs) |
| ---: | ---: | ---: | ---: | ---: |
| 4 | 0.841 ± 0.011 | 0.622 ± 0.009 | 0.903 ± 0.025 | 0.613 ± 0.007 |
| 16 | 4.56 ± 0.22 | 4.59 ± 0.18 | 4.73 ± 0.04 | 4.53 ± 0.08 |
| 64 | 78.0 ± 0.9 | 57.7 ± 0.7 | 78.1 ± 1.2 | 73.0 ± 4.1 |
| 256 | 2,632 ± 28 | 1,474 ± 16 | 2,902 ± 97 | 2,029 ± 31 |
| 1,024 | 166,359 ± 736 | 59,423 ± 1,004 | 157,511 ± 1,603 | 113,327 ± 1,977 |

Both methods find 32 columns at a time, and use what is known about them:

- **LU** solves with L and then with U. In column j of L⁻¹ every entry above the diagonal is zero, so the first solve
  starts at the diagonal. That leaves two thirds of the operations, and does not change the result.
- **Cholesky** finds only the entries on and below the diagonal, and copies them above it. Both solves can then ignore
  the rows and columns before the first of the 32. That leaves one third of the operations.

A matrix of order 32 or less is a single group of columns, so the two methods do the same triangular solves.
These timings predate the range checks. Underflow now causes a second pass over the affected column with separate
exponents. Overflow interrupts the solve, so the second pass covers that entire group of at most 32 columns.

## Sparse right-hand sides

The [triangular solve benchmark](Axiotypic.Numerics.Benchmarks/TriangularSolveBenchmarks.cs) uses a 512 by 512 upper
triangular matrix with diagonal 0.5 and off-diagonal entries uniformly distributed in [0, 0.01). With the first unit
vector as the right-hand side, back substitution gives 511 zeros before the first nonzero component. Those rows need no
second pass to recover underflow. The dense case uses a vector of ones.

| Right-hand side | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: |
| Dense | 39.48 µs | 0.205 µs | 0 B |
| Sparse | 38.70 µs | 0.356 µs | 0 B |

Neither input exercises the allocating recovery path for rows with overflowing or subnormal numerators.

## Reproduce

The [benchmark source](Axiotypic.Numerics.Benchmarks/LinearAlgebraBenchmarks.cs) runs in Release mode. Mean and standard
deviation are per call. Allocation is managed memory per call after warmup. The other measurements used an Intel Core
Ultra 9 285H on Windows 11 with .NET 11.0.1 x64, SDK 11.0.101 and BenchmarkDotNet 0.16.0-preview.2. The run used one
process on two performance cores, which `--affinity 12288` selects on that processor. Leave that option out on another.
This short run is a local baseline. Machine load and runtime changes can affect the timings.

From the repository root, run the following command. For the sparse comparison, replace `LinearAlgebraBenchmarks` with
`TriangularSolveBenchmarks` in both places. For the large factorizations, replace it with `CholeskyBenchmarks`, and for
the inverses with `InverseBenchmarks`.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*LinearAlgebraBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --inProcess --affinity 12288 `
    --artifacts BenchmarkDotNet.Artifacts/LinearAlgebraBenchmarks
```

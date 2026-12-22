# Dense linear algebra benchmarks

Order n gives n by n square inputs and 4n by n tall inputs. The dense matrices use
PCG64-DXSM with seed 9214. The symmetric matrices are strictly diagonally dominant
with positive diagonals. Factorization cases include copying the inputs and retaining
the factors. Solve and Qᵀ cases reuse factors and caller-supplied destinations. The
triangular solve reads the lower half of the symmetric input.

## Measurements

At 256 by 64, Householder QR took 488 µs. Column pivoting with residual norms recomputed
at each step took 523 µs. Reusing the unpivoted factors for a new right-hand side took
13.6 µs. No solve or Qᵀ application allocated managed memory after warmup. These
operations use the reflectors directly. At order 64, LU took 16.6 µs and Cholesky
18.3 µs.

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

## Sparse right-hand sides

The [triangular solve benchmark](Axiotypic.Numerics.Benchmarks/TriangularSolveBenchmarks.cs)
uses a 512 by 512 upper triangular matrix with diagonal 0.5 and off-diagonal entries
uniformly distributed in [0, 0.01). With the first unit vector as the right-hand side,
back substitution gives 511 zeros before the first nonzero component. Those rows
need no second pass to recover underflow. The dense case uses a vector of ones.

| Right-hand side | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: |
| Dense | 39.48 µs | 0.205 µs | 0 B |
| Sparse | 38.70 µs | 0.356 µs | 0 B |

Before the solver skipped the redundant scans, the sparse case took about 2.5 times as
long as the dense case. Neither input exercises the allocating recovery path for rows
with overflowing or subnormal numerators.

## Reproduce

The [benchmark source](Axiotypic.Numerics.Benchmarks/LinearAlgebraBenchmarks.cs) runs in
Release mode. Mean and standard deviation are per call. Allocation is managed memory per
call after warmup. The measurements used an Intel Core Ultra 9 285H on Windows 11 with .NET
11.0.1 x64, SDK 11.0.101 and BenchmarkDotNet 0.16.0-preview.2. The run used one process
on two performance cores, which `--affinity 12288` selects on that processor. Leave that
option out on another. This short run is a local baseline. Machine load and runtime
changes can affect the timings.

From the repository root, run the following command. For the sparse comparison,
replace `LinearAlgebraBenchmarks` with `TriangularSolveBenchmarks` in both places.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*LinearAlgebraBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --inProcess --affinity 12288 `
    --artifacts BenchmarkDotNet.Artifacts/LinearAlgebraBenchmarks
```

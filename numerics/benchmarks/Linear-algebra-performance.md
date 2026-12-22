# Dense linear algebra benchmarks

Order n gives n by n square inputs and 4n by n tall inputs. The dense matrices use
PCG64-DXSM with seed 9214. The symmetric matrices are strictly diagonally dominant
with positive diagonals. Factorization cases include copying the inputs and retaining
the factors. Solve and Qᵀ cases reuse factors and caller-supplied destinations. The
triangular solve reads the lower half of the symmetric input.

## Measurements

At 256 by 64, Householder QR took 545 µs. Column pivoting with residual norms recomputed
at each step took 575 µs. Reusing the unpivoted factors for a new right-hand side took
16.7 µs. No solve or Qᵀ application allocated managed memory after warmup. These
operations use the reflectors directly.

| Method | Order | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: |
| QrSquare | 16 | 3,328.2 ns | 28.95 ns | 2360 B |
| QrTall | 16 | 9,463.7 ns | 20.14 ns | 8504 B |
| QrTallPivoted | 16 | 11,317.1 ns | 52.98 ns | 8504 B |
| ApplyQTranspose | 16 | 753.4 ns | 0.43 ns | 0 B |
| SolveQrTall | 16 | 1,105.1 ns | 1.29 ns | 0 B |
| Lu | 16 | 1,975.0 ns | 4.90 ns | 2208 B |
| SolveLu | 16 | 402.4 ns | 7.19 ns | 0 B |
| Cholesky | 16 | 1,166.9 ns | 32.61 ns | 2104 B |
| SolveCholesky | 16 | 428.6 ns | 2.68 ns | 0 B |
| SolveLower | 16 | 233.1 ns | 0.84 ns | 0 B |
| QrSquare | 64 | 88,702.7 ns | 426.70 ns | 33656 B |
| QrTall | 64 | 545,417.4 ns | 776.06 ns | 132105 B |
| QrTallPivoted | 64 | 574,624.2 ns | 1,494.08 ns | 132054 B |
| ApplyQTranspose | 64 | 12,078.6 ns | 5.24 ns | 0 B |
| SolveQrTall | 64 | 16,698.8 ns | 84.90 ns | 0 B |
| Lu | 64 | 34,267.6 ns | 37.67 ns | 33120 B |
| SolveLu | 64 | 1,942.7 ns | 4.08 ns | 0 B |
| Cholesky | 64 | 24,840.3 ns | 72.63 ns | 32824 B |
| SolveCholesky | 64 | 2,157.7 ns | 12.86 ns | 0 B |
| SolveLower | 64 | 1,057.7 ns | 4.85 ns | 0 B |

## Sparse right-hand sides

The [triangular solve benchmark](Axiotypic.Numerics.Benchmarks/TriangularSolveBenchmarks.cs)
uses a 512 by 512 upper triangular matrix with diagonal 0.5 and off-diagonal entries
uniformly distributed in [0, 0.01). With the first unit vector as the right-hand side,
back substitution gives 511 zeros before the first nonzero component. Those rows
need no second pass to recover underflow. The dense case uses a vector of ones.

| Right-hand side | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: |
| Dense | 37.27 µs | 0.065 µs | 0 B |
| Sparse | 35.81 µs | 0.127 µs | 0 B |

Before the solver skipped the redundant scans, the sparse case took about 2.5 times as
long as the dense case. Neither input exercises the allocating recovery path for rows
with overflowing or subnormal numerators.

## Reproduce

The [benchmark source](Axiotypic.Numerics.Benchmarks/LinearAlgebraBenchmarks.cs) runs in
Release mode. Mean and standard deviation are per call. Allocation is managed memory per
call after warmup. The measurements used an Intel Core i9-14900K on Windows 11 with .NET
11.0.1 x64, SDK 11.0.101 and BenchmarkDotNet 0.16.0-preview.2. The run used one process
on two performance cores, which `--affinity 1280` selects on that processor. Leave that
option out on another. This short run is a local baseline. Machine load and runtime
changes can affect the timings.

From the repository root, run the following command. For the sparse comparison,
replace `LinearAlgebraBenchmarks` with `TriangularSolveBenchmarks` in both places.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*LinearAlgebraBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --inProcess --affinity 1280 `
    --artifacts BenchmarkDotNet.Artifacts/LinearAlgebraBenchmarks
```

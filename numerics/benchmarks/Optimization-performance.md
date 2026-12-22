# Optimization and root finding benchmarks

Each measurement covers one complete search with the [default tolerances and budgets](../Optimization.md).
Setup verifies that every case converges. The iteration and evaluation counts below come from
separate calls to the same benchmark methods. Managed allocations exclude setup and warmup.

## L-BFGS

[Source](Axiotypic.Numerics.Benchmarks/LbfgsBenchmarks.cs) · Each fit starts at zero. The
diagonal quadratic weights squared deviations from one by 1 through n. The Rosenbrock
function chains adjacent coordinates. An evaluation computes both the value and the gradient.

| Function | Dimensions | Accepted steps | Evaluations | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Diagonal quadratic | 2 | 5 | 6 | 406.6 ns | 11.40 ns | 104 B |
| Diagonal quadratic | 32 | 35 | 38 | 15,071.5 ns | 53.25 ns | 344 B |
| Diagonal quadratic | 128 | 84 | 88 | 89,219.4 ns | 8,208.85 ns | 1,112 B |
| Rosenbrock | 2 | 23 | 31 | 3,918.5 ns | 70.32 ns | 104 B |
| Rosenbrock | 32 | 169 | 212 | 89,280.1 ns | 1,939.23 ns | 344 B |
| Rosenbrock | 128 | 54 | 63 | 53,497.7 ns | 908.33 ns | 1,112 B |

The search rents its history and work vectors. The result owns its parameter array, so
the allocation for a given dimension was the same across both objectives.

The 128-dimensional Rosenbrock case took fewer steps than the 32-dimensional case.
The searches diverge on the first trial. Starting at zero, a unit step moves all but
the last parameter to one, giving a loss of 100. In 32 dimensions this exceeds the
starting loss of 31. In 128 dimensions it improves on the starting loss of 127 but
fails the curvature test. The line search shortens both steps by different amounts.
Timings depend on the starting point as well as on the cost of each iteration.

## L-BFGS-B

[Source](Axiotypic.Numerics.Benchmarks/LbfgsBBenchmarks.cs) · Both objectives start at
zero with each coordinate constrained to [−1.5, 0.75]. The diagonal quadratic has
alternating targets of 1.5 and 0.5, so half the coordinates finish at their upper bounds.
The chained Rosenbrock problem also has an unconstrained minimum outside this box.

| Function | Dimensions | Accepted steps | Evaluations | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Diagonal quadratic | 2 | 3 | 4 | 383.2 ns | 2.81 ns | 104 B |
| Diagonal quadratic | 32 | 23 | 25 | 81,813.4 ns | 867.46 ns | 344 B |
| Diagonal quadratic | 128 | 55 | 58 | 777,664.1 ns | 2,620.45 ns | 1,112 B |
| Rosenbrock | 2 | 13 | 20 | 5,091.6 ns | 36.70 ns | 104 B |
| Rosenbrock | 32 | 24 | 31 | 74,921.8 ns | 312.74 ns | 344 B |
| Rosenbrock | 128 | 21 | 27 | 176,740.6 ns | 557.13 ns | 1,112 B |

At each dimension the two objectives allocated the same amount per fit. The solver
rents the model, breakpoint and search buffers and returns an owned copy of the solution.
The active constraints change the solution and the number of steps, so these times
and the unconstrained L-BFGS results above describe different problems.

## Levenberg–Marquardt

[Source](Axiotypic.Numerics.Benchmarks/LevenbergMarquardtBenchmarks.cs) · The model
`a * exp(-b * t) + c` is fitted to a decay curve with a small deterministic sinusoidal
perturbation. Both fits start from (1.1, 0.3, 0). One callback computes the residuals
and their analytic derivatives together. The other supplies only the residuals.

| Jacobian | Observations | Accepted steps | Evaluations | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Analytic | 32 | 5 | 6 | 6.699 µs | 0.1633 µs | 5.39 KiB |
| Central differences | 32 | 5 | 42 | 12.347 µs | 0.3929 µs | 5.39 KiB |
| Analytic | 512 | 5 | 6 | 85.086 µs | 1.5393 µs | 65.39 KiB |
| Central differences | 512 | 5 | 42 | 169.782 µs | 4.0140 µs | 65.39 KiB |

For three parameters, central differences added six residual calls at each of six
linearizations. Both fits use the same dense QR factorization at each linearization.
At 512 observations, supplying the Jacobian reduced mean time per fit by about 50%.

## Bounded scalar minimization

[Source](Axiotypic.Numerics.Benchmarks/ScalarMinimizationBenchmarks.cs) · Two evaluations
sample the endpoints. Each interior iteration adds one call.

| Function | Interval | Iterations | Evaluations | Mean | StdDev | Allocated |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| (x − 2)² | [−8, 10] | 4 | 6 | 27.64 ns | 0.007 ns | 0 B |
| exp(x) + exp(−2x) | [−12, 5] | 31 | 33 | 438.81 ns | 0.651 ns | 0 B |
| abs(x + √2) | [−7, 40] | 41 | 43 | 436.05 ns | 10.043 ns | 0 B |
| x | [0, 1] | 29 | 31 | 213.99 ns | 0.436 ns | 0 B |

## Bracketed roots

[Source](Axiotypic.Numerics.Benchmarks/RootFindingBenchmarks.cs) · The quadratic uses
[1, 2]. Both other functions use [0, 1].

| Function | Method | Iterations | Evaluations | Mean | StdDev | Allocated |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| x² − 2 | Brent–Dekker | 6 | 8 | 57.56 ns | 0.115 ns | 0 B |
| x² − 2 | Bisection | 39 | 41 | 202.98 ns | 0.227 ns | 0 B |
| cos(x) − x | Brent–Dekker | 6 | 8 | 78.59 ns | 2.451 ns | 0 B |
| cos(x) − x | Bisection | 40 | 42 | 227.14 ns | 0.058 ns | 0 B |
| (x − 1/3)³ | Brent–Dekker | 84 | 86 | 824.24 ns | 0.230 ns | 0 B |
| (x − 1/3)³ | Bisection | 40 | 42 | 220.86 ns | 1.037 ns | 0 B |

Brent–Dekker needed about a fifth as many evaluations for the first two functions.
At the flat cubic root, interpolation made slower progress and bisection won on
both elapsed time and evaluation count.

## Reproduce

Run from the repository root. BenchmarkDotNet 0.16.0-preview.2 measured five iterations after
three warmups on an Intel Core Ultra 9 285H with Windows 11, .NET 11.0.1 x64 and SDK 11.0.101.
The Levenberg–Marquardt table is newer and used `--inProcess --affinity 12288` to run in one
process on two performance cores of that processor. Leave that option out on another. Compare
timings only within a table. These short runs are local baselines. In particular, the
128-dimensional diagonal quadratic timing varied across iterations. Hardware and floating-point
differences can also change the number of steps.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*LbfgsBenchmarks*" "*RootFindingBenchmarks*" "*ScalarMinimizationBenchmarks*" `
        "*LbfgsBBenchmarks*" "*LevenbergMarquardtBenchmarks*" `
    --job Short --warmupCount 3 --iterationCount 5 --iterationTime 150 --unrollFactor 1 `
    --artifacts BenchmarkDotNet.Artifacts/Optimization
```

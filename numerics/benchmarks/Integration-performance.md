# Numerical integration benchmarks

Each benchmark measures one complete call in Release. Setup checks the answers
against known integrals. All timings exclude setup, including creation of the
Gauss–Legendre rules and allocation of the sample and destination arrays.

## Functions

[Function benchmarks](Axiotypic.Numerics.Benchmarks/FunctionIntegrationBenchmarks.cs)
use the default settings. The first five rows integrate sine from zero to π, with
exact integral 2. The composite rules use 64 intervals. Paired Gauss–Legendre uses
orders 16 and 8. The adaptive rule uses absolute and relative tolerances of 1e-10.

| Method and integrand | Calls | Estimated absolute error | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: | ---: |
| Trapezoid, sine | 65 | 4.02e-4 | 7,853.9 ns | 473.25 ns | 0 B |
| Simpson, sine | 65 | 6.46e-8 | 7,988.9 ns | 360.61 ns | 0 B |
| Gauss–Legendre, sine | 16 | — | 149.3 ns | 9.48 ns | 0 B |
| Paired Gauss–Legendre, sine | 24 | 4.89e-15 | 143.9 ns | 6.41 ns | 0 B |
| Gauss–Kronrod, sine | 15 | 2.22e-14 | 2,097.5 ns | 42.49 ns | 0 B |
| Gauss–Kronrod, narrow peak | 405 | 1.24e-11 | 3,804.4 ns | 91.36 ns | 1,688 B |
| Gauss–Kronrod, Gaussian | 390 | 1.03e-12 | 63,155.5 ns | 1,051.67 ns | 1,688 B |

Evaluation counts and estimates come from separate calls to the same benchmark
methods. The actual absolute errors for the composite rules on sine were about
4.02e-4 and 6.45e-8. The Gaussian rules and the adaptive rule returned 2 to
double precision. These are different accuracy targets and work budgets.

Timings varied between development builds. Before the tail and roundoff fixes,
the adaptive sine case averaged 1.715 µs across three launches (standard deviation
0.029 µs). An earlier single launch measured 0.208 µs. The cause of the timing
difference is unresolved.
To repeat this check, use the filter `"*FunctionIntegrationBenchmarks.Smooth"`
and add `--launchCount 3` to the command below.

The narrow peak is `1 / (1 + 10000 * (x - 0.37)²)` on [0, 1]. The Gaussian is
`exp(-x²)` over the whole real line. Both ended with 14 subintervals. The peak
started with one interval and split 13 times. The Gaussian started with two tails
and split 12 times. The priority queue accounts for the extra managed allocation
when one interval is insufficient.

## Samples

[Sample benchmarks](Axiotypic.Numerics.Benchmarks/SampleIntegrationBenchmarks.cs)
use sine samples on [0, π]. The total integrals receive a spacing. The cumulative
methods receive an explicit coordinate array and write all values into a reusable
destination span, including the initial zero.

| Method | Samples | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: |
| Trapezoid | 129 | 262.5 ns | 1.33 ns | 0 B |
| Simpson | 129 | 187.0 ns | 0.34 ns | 0 B |
| Cumulative trapezoid | 129 | 345.2 ns | 4.00 ns | 0 B |
| Cumulative Simpson | 129 | 520.5 ns | 6.05 ns | 0 B |
| Trapezoid | 4,097 | 8,491.3 ns | 31.07 ns | 0 B |
| Simpson | 4,097 | 6,097.4 ns | 89.31 ns | 0 B |
| Cumulative trapezoid | 4,097 | 10,742.9 ns | 125.02 ns | 0 B |
| Cumulative Simpson | 4,097 | 16,277.7 ns | 209.20 ns | 0 B |

## Reproduce

Run from the repository root. BenchmarkDotNet 0.16.0-preview.2 measured five
iterations after three warmups on an Intel Core Ultra 9 285H with Windows 11,
.NET 11.0.1 x64 and SDK 11.0.101. These short runs give a local baseline.
Integrand cost, runtime and hardware affect the measurements.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*FunctionIntegrationBenchmarks*" "*SampleIntegrationBenchmarks*" `
    --job Short --warmupCount 3 --iterationCount 5 --iterationTime 150 --unrollFactor 1 `
    --artifacts BenchmarkDotNet.Artifacts/Integration
```

See [numerical integration](../Integration.md) for the methods and error conventions.

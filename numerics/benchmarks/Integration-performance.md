# Numerical integration benchmarks

Each benchmark measures one complete call in Release. Setup checks the answers against known integrals. All timings
exclude setup, including creation of the Gaussian rules and allocation of the sample and destination arrays.

## Functions

[Function benchmarks](Axiotypic.Numerics.Benchmarks/FunctionIntegrationBenchmarks.cs) use the default settings. The
first five rows integrate sine from zero to π, with exact integral 2. The composite rules use 64 intervals. Paired
Gauss–Legendre uses orders 16 and 8. The adaptive rule uses absolute and relative tolerances of 1e-10.

| Method and integrand | Calls | Estimated absolute error | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: | ---: |
| Trapezoid, sine | 65 | 4.02e-4 | 883.6 ns | 14.19 ns | 0 B |
| Simpson, sine | 65 | 6.46e-8 | 885.3 ns | 15.54 ns | 0 B |
| Gauss–Legendre, sine | 16 | — | 175.2 ns | 5.54 ns | 0 B |
| Paired Gauss–Legendre, sine | 24 | 4.89e-15 | 273.5 ns | 2.30 ns | 0 B |
| Gauss–Kronrod, sine | 15 | 2.22e-14 | 262.2 ns | 2.57 ns | 0 B |
| Gauss–Kronrod, narrow peak | 405 | 1.24e-11 | 6,126.1 ns | 137.88 ns | 3,160 B |
| Gauss–Kronrod, Gaussian | 390 | 1.03e-12 | 8,345.0 ns | 146.43 ns | 3,160 B |
| Gauss–Kronrod, singular limit | 1,365 | 1.68e-13 | 25,212.1 ns | 285.99 ns | 17,760 B |
| Gauss–Hermite, logistic | 16 | — | 140.9 ns | 1.16 ns | 0 B |

Evaluation counts and estimates come from separate calls to the same benchmark methods. The actual absolute errors
for the composite rules on sine were about 4.02e-4 and 6.45e-8. The Gaussian rules and the adaptive rule returned 2 to
double precision. These are different accuracy targets and work budgets.

The narrow peak is `1 / (1 + 10000 * (x - 0.37)²)` on [0, 1]. The Gaussian is `exp(-x²)` over the whole real line. Both
ended with 14 subintervals. The peak started with one interval and split 13 times. The Gaussian started with two tails
and split 12 times. When one interval is insufficient, the solver allocates a priority queue and a record of each split.
The record is there for [extrapolation](../Integration.md#endpoint-singularities), which only the singular limit uses. Its
integrand is `1 / sqrt(x - 1)` on [1, 2]. The solver splits 45 times, and ends with nine subintervals.

The last row averages `1 / (1 + exp(-x))` over a normal distribution with mean 0 and standard deviation 2.

### Integrands that call native code

On Linux, `Math.Exp` runs native code that includes SSE instructions. On the processor used here, a call to it takes
about 160 ns longer if earlier code used 256-bit registers and no `vzeroupper` instruction followed. The JIT in .NET
11.0.1 leaves out that instruction in two cases:

- A method uses 256-bit registers only to clear memory and then calls `Math.Exp`. The adaptive rule did this once
  profile-guided optimization (PGO) had inlined the Gaussian.
- A method calls a delegate made directly from `Math.Exp`.

The adaptive and composite rules now reset the registers before they call the integrand. On the same machine, that took
the Gaussian from 73,466.0 ns to 8,551.0 ns in an earlier run than the one in the table. With PGO off, it took 12,744.9
ns before and 12,385.6 ns after.

On Windows, the rows for sine were affected too. On an Intel Core i9-14900K with Windows 11 and .NET 11.0.1, the job
below with `--affinity 4` gave these means:

| Method and integrand | Before | After |
| --- | ---: | ---: |
| Trapezoid, sine | 5,968 ns | 437 ns |
| Simpson, sine | 5,949 ns | 458 ns |
| Gauss–Legendre, sine | 91 ns | 92 ns |
| Gauss–Kronrod, sine | 1,409 ns | 115 ns |
| Gauss–Kronrod, Gaussian | 39,097 ns | 4,527 ns |

The change does not affect the Gauss–Legendre rule. An earlier version of the table under [Functions](#functions) came
from Windows 11 on an Intel Core Ultra 9 285H and showed a similar extra cost per call. Neither the cause nor the change
has been checked on that processor.

## Samples

[Sample benchmarks](Axiotypic.Numerics.Benchmarks/SampleIntegrationBenchmarks.cs) use sine samples on [0, π]. The total
integrals receive a spacing. The cumulative methods receive an explicit coordinate array and write all values into a
reusable destination span, including the initial zero.

| Method | Samples | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: |
| Trapezoid | 129 | 469.7 ns | 2.34 ns | 0 B |
| Simpson | 129 | 463.2 ns | 1.27 ns | 0 B |
| Cumulative trapezoid | 129 | 733.8 ns | 0.68 ns | 0 B |
| Cumulative Simpson | 129 | 1,182.3 ns | 20.48 ns | 0 B |
| Trapezoid | 4,097 | 14,971.6 ns | 40.50 ns | 0 B |
| Simpson | 4,097 | 16,718.0 ns | 14.70 ns | 0 B |
| Cumulative trapezoid | 4,097 | 26,879.7 ns | 1,919.03 ns | 0 B |
| Cumulative Simpson | 4,097 | 38,861.1 ns | 141.16 ns | 0 B |

## Reproduce

Run from the repository root. BenchmarkDotNet 0.16.0-preview.2 measured five iterations after three warmups on a virtual
machine with four cores of an Intel Xeon at 2.10 GHz with AVX-512, Ubuntu 24.04, .NET 11.0.1 x64 and SDK 11.0.101. PGO
was on, which is the default. These short runs give a local baseline. Integrand cost, runtime and hardware affect the
measurements.

BenchmarkDotNet turns off on-stack replacement, which .NET leaves on by default. This changes how .NET compiles the
adaptive rule, so its rows can differ from the times in an application. In a separate program with default settings,
those four rows took about 0.35 µs, 9.1 µs, 11.9 µs and 35 µs.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*FunctionIntegrationBenchmarks*" "*SampleIntegrationBenchmarks*" `
    --job Short --warmupCount 3 --iterationCount 5 --iterationTime 150 --unrollFactor 1 `
    --artifacts BenchmarkDotNet.Artifacts/Integration
```

See [numerical integration](../Integration.md) for the methods and error conventions.

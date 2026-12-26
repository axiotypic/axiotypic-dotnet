# Native AOT and JIT for sampling and fitting in .NET file-based apps

**Use Release JIT for repeated fits or chains in one process.** For a short job that starts a new process each time, try
publishing with Native AOT. If the deployment CPU is known, benchmark a CPU-targeted build too. It finished both of the
larger single-run sampling jobs fastest on this machine.

[Reproduce the comparison](Reproduce.md) with the [file-based app](Trial.cs) and [measurement driver](Measure.cs).

## What the SDK runs

[File-based apps](https://learn.microsoft.com/en-us/dotnet/core/sdk/file-based-apps) default to Native AOT when
published. In this test, `dotnet run --file` used CoreCLR and the JIT in both Debug and Release. The [probe](Probe.cs)
loaded `coreclr.dll` and `clrjit.dll`, and the JIT printed a Tier 0 assembly listing for the entry point. The SDK also
disabled dynamic code in the runtime configuration, so checking `RuntimeFeature.IsDynamicCodeSupported` alone would have
given the wrong answer.

| Goal | Command |
| --- | --- |
| Run a file with Release optimizations | `dotnet run --file Trial.cs -c Release -- linear` |
| Publish for the installed .NET runtime | `dotnet publish Trial.cs -c Release -p:PublishAot=false` |
| Publish a standalone Native AOT executable | `dotnet publish Trial.cs -c Release` |
| Optimize AOT for the build CPU | `dotnet publish Trial.cs -c Release -p:OptimizationPreference=Speed -p:IlcInstructionSet=native` |

Use `#:property PublishAot=false` in the file to make JIT publishing its default.
A [CPU-targeted AOT executable](https://github.com/dotnet/runtime/blob/main/src/coreclr/nativeaot/docs/optimizing.md)
can require instructions that another machine lacks.

## One chain per process

The same logistic model used 4,096 observations, 11 coefficients, one worker and a fixed seed. Times are median
milliseconds from launching the built executable through exit, including data preparation, model compilation, sampler
adaptation and retained draws. The SDK build and publish steps are separate.

| Adaptation steps + retained draws | Release run binary | Published JIT | Default AOT | CPU-targeted AOT |
| --- | ---: | ---: | ---: | ---: |
| 100 + 100 | 424 | 431 | 332 | **134** |
| 500 + 500 | 888 | 961 | 1,739 | **623** |

Default AOT finished the shorter run sooner than JIT. The order reversed for the longer chain. These two lengths bracket
a change in the result for this model. They do not establish a general break-even point. The longer chains also took
slightly different paths through the posterior, as the [numerical checks](#numerical-checks) show.

## Repeated work in one process

Each operation reuses the input data and the compiled model or regression specification. Each NUTS operation starts a
new chain, including adaptation. The table gives median milliseconds per operation after the process has warmed up.
The last column divides default AOT time by published JIT time.

| Workload | Release run binary | Published JIT | Default AOT | Speed AOT | CPU-targeted AOT | JIT speedup |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Hierarchical NUTS | 13.4547 | 13.2073 | 20.9858 | 19.1222 | 18.2878 | 1.59× |
| Logistic NUTS | 10.1950 | 10.2623 | 25.7294 | 23.8993 | 11.3109 | 2.51× |
| Linear regression | 0.4251 | 0.4498 | 1.6303 | 1.6062 | 0.6059 | 3.62× |
| Logistic regression | 0.7811 | 0.7811 | 1.2545 | 1.2427 | 0.8579 | 1.61× |
| GP conditioning | 0.1578 | 0.1604 | 0.2230 | 0.2223 | 0.1684 | 1.39× |
| Log density and gradient | 0.0713 | 0.0742 | 0.2268 | 0.2157 | 0.0822 | 3.05× |

A repeat in a different order gave the same ranking for published JIT, default AOT and CPU-targeted AOT. The repeated
gradient took 79.5 µs with JIT and 80 µs with CPU-targeted AOT. Treat a gap that small as inconclusive. For these three
modes, the median absolute deviation of the batches was below 3% of the median in the first comparison.

### Startup and build configuration

The same smaller workloads gave a different ranking when each ran once in a fresh process. These are milliseconds per
launch, including the first result and process exit.

| Workload | Release run binary | Published JIT | Default AOT | Speed AOT | CPU-targeted AOT |
| --- | ---: | ---: | ---: | ---: | ---: |
| Hierarchical NUTS | 224.7 | 229.0 | 43.0 | 40.5 | 38.6 |
| Logistic NUTS | 377.1 | 307.3 | 46.1 | 45.2 | 32.2 |
| Linear regression | 88.2 | 96.5 | 21.7 | 21.9 | 20.3 |
| Logistic regression | 94.7 | 101.8 | 21.5 | 20.2 | 21.0 |
| GP conditioning | 53.4 | 60.5 | 19.4 | 19.0 | 19.0 |
| Log density and gradient | 98.6 | 104.8 | 21.9 | 21.5 | 20.1 |

For the linear fit with both project references already built, launching through the SDK took 1,500 ms, or 528 ms with
`--no-build`. Direct launch took 80 ms. These separate measurements include command-line overhead, which depends on the
references, caches and SDK. For many short fits, keeping a process alive avoids that cost.

Plain `dotnet run` built Debug here. The following comparison times repeated work in the two build configurations.
The referenced projects also follow the build configuration.

| Workload | Debug, ms | Release, ms | Release speedup |
| --- | ---: | ---: | ---: |
| Hierarchical NUTS | 119.6247 | 12.7414 | 9.39× |
| Logistic NUTS | 29.1769 | 10.1210 | 2.88× |
| Linear regression | 4.2005 | 0.4351 | 9.65× |
| Logistic regression | 9.8591 | 0.7894 | 12.49× |
| GP conditioning | 0.6967 | 0.1585 | 4.40× |
| Log density and gradient | 0.1831 | 0.0737 | 2.48× |

## Which optimizations mattered

Default AOT and [speed-optimized AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/optimizing)
reported hardware acceleration for 128-bit vectors. Both reported no AVX2 or fused multiply-add support. Adding
`IlcInstructionSet=native` to the speed build enabled 256-bit vectors, AVX2 and fused multiply-add, as did JIT. This
closed much of the throughput gap.

Disabling AVX in the JIT build more than doubled the logistic sampler time and had little effect on the hierarchical
model. Disabling dynamic profile-guided optimization (PGO) increased the hierarchical time by 38% and the linear fit
time by 46%. The size of each effect depended on the workload.

| Repeated workload, ms | Default JIT | JIT without AVX | JIT without dynamic PGO | JIT without tiering |
| --- | ---: | ---: | ---: | ---: |
| Hierarchical NUTS | 13.2073 | 13.1432 | 18.2479 | 39.0663 |
| Logistic NUTS | 10.2623 | 23.5773 | 12.1365 | 191.0850 |
| Linear regression | 0.4498 | 1.2142 | 0.6555 | 0.6592 |
| Logistic regression | 0.7811 | 1.1748 | 0.8989 | 0.9073 |
| GP conditioning | 0.1604 | 0.2028 | 0.1841 | 0.1733 |
| Log density and gradient | 0.0742 | 0.1998 | 0.0780 | 1.3593 |

**Keep the runtime defaults for the baseline.** In a separate comparison, disabling tiered compilation made the gradient
about 19 times slower. Disabling ReadyToRun too removed most of that penalty.
[Tiered compilation](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation) can replace precompiled
methods with optimized code. This test identifies an interaction between those settings. It does not isolate a
particular framework method.

| Runtime setting | Repeated gradient, µs | Fresh process, ms |
| --- | ---: | ---: |
| Default JIT | 72.9 | 120.0 |
| Dynamic PGO off | 76.9 | 120.2 |
| Tiering off | 1380.0 | 168.3 |
| ReadyToRun off | 70.7 | 224.0 |
| Tiering and ReadyToRun off | 80.8 | 380.0 |
| AVX off | 203.8 | 218.0 |

## Numerical checks

The driver saved results outside the timed batches. First and last snapshots agreed within each mode. The Release run,
published JIT and CPU-targeted AOT snapshots matched exactly on all six standard workloads and both larger chains.
Disabling AVX in the JIT build reproduced the default AOT snapshots for the six standard workloads
and the 500 + 500 chain.

- Linear regression slopes, intercept and R² matched exactly. Comparing default AOT with JIT, maximum absolute
  differences were below 1.12 × 10⁻¹⁶ for the logistic fit, 1.78 × 10⁻¹⁴ for the Gaussian process (GP) results and
  4.27 × 10⁻¹⁴ for the fixed log density and gradient.
- The short hierarchical and logistic chains used 5,144 and 488 retained leapfrog steps respectively in every mode.
  The 100 + 100 larger run used 700 in each mode. No retained draw diverged.
- For 500 + 500, default AOT and JIT adapted to step sizes of 0.637 and 0.696. They took 3,396 and 3,388 retained
  leapfrog steps. Each reported six divergences during adaptation and none afterward. The largest difference between
  corresponding coefficient means was 0.00237. Individual coordinates differed by up to 0.211.

A fixed seed cannot guarantee the same trajectory when floating-point instructions change. One chain cannot establish
posterior equivalence or which result is more accurate. Use the fixed gradient to compare identical work without
adaptive sampling decisions.

## Test conditions

The test machine ran Windows x64 on an Intel Core i9-14900K with .NET SDK 11.0.101 and runtime 11.0.1. The Bayesian and
Numerics sources matched revision `cacbdd0c` of this repository. These are single-machine measurements with a warm
filesystem cache and no CPU pinning.

The [driver](Comparison.cs) rotated the modes with one active child at a time. It timed five fresh launches externally.
For repeated work, it kept a process per mode, allowed at least 1.5 seconds of active warm-up and took the median of 13
batches targeting 70 ms each. The child used a monotonic clock. See
[workload definitions and rerun commands](Reproduce.md) for inputs, seeds and output fields.

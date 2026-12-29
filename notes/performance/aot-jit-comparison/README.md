# Native AOT and JIT for sampling and fitting in .NET file-based apps

**Use Release JIT for repeated fits or chains in one process.** For a short job that starts a new process each time, try
publishing with Native AOT. If the deployment CPU is known, benchmark a CPU-targeted build too. It finished both of the
larger single-run sampling jobs fastest on this machine.

A CPU-targeted build can slow a log density or objective that you write by hand. Before you use one, see
[how to set the gradient to zero](../../../numerics/Optimization.md#set-the-gradient-to-zero-with-fill).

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
| 100 + 100 | 796 | 634 | 480 | **241** |
| 500 + 500 | 1,575 | 1,647 | 2,951 | **947** |

Default AOT finished the shorter run sooner than JIT. The order reversed for the longer chain. These two lengths bracket
a change in the result for this model. They do not establish a general break-even point. The longer chains also took
slightly different paths through the posterior, as the [numerical checks](#numerical-checks) show.

## Repeated work in one process

Each operation reuses the input data and the compiled model or regression specification. Each NUTS operation starts a
new chain, including adaptation. The table gives median milliseconds per operation after the process has warmed up.
The last column divides default AOT time by published JIT time.

| Workload | Release run binary | Published JIT | Default AOT | Speed AOT | CPU-targeted AOT | JIT speedup |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Hierarchical NUTS | 12.5349 | 12.5999 | 20.4788 | 18.6997 | 17.5417 | 1.63× |
| Logistic NUTS | 10.1296 | 10.0494 | 25.1385 | 23.5606 | 11.0848 | 2.50× |
| Linear regression | 0.9247 | 0.9561 | 2.5712 | 2.5476 | 1.1299 | 2.69× |
| Logistic regression | 0.7918 | 0.7891 | 1.2689 | 1.2475 | 0.8628 | 1.61× |
| GP conditioning | 0.1593 | 0.1625 | 0.2256 | 0.2253 | 0.1682 | 1.39× |
| Log density and gradient | 0.0747 | 0.0725 | 0.2385 | 0.2231 | 0.0792 | 3.29× |

Repeating the workloads in a different order preserved the ranking of published JIT, CPU-targeted AOT and default AOT.
Absolute times varied. For example, the JIT linear fit fell from 0.9561 to 0.4521 ms, and its speedup over default AOT
rose from 2.69× to 3.66×. In the repeat, the gradient took 111.5 µs with JIT and 112.9 µs with CPU-targeted AOT.
Treat that small gap as inconclusive.

### Startup and build configuration

The same smaller workloads gave a different ranking when each ran once in a fresh process. These are milliseconds per
launch, including the first result and process exit.

| Workload | Release run binary | Published JIT | Default AOT | Speed AOT | CPU-targeted AOT |
| --- | ---: | ---: | ---: | ---: | ---: |
| Hierarchical NUTS | 221.7 | 231.6 | 42.4 | 40.4 | 39.5 |
| Logistic NUTS | 381.8 | 386.6 | 46.2 | 47.2 | 32.2 |
| Linear regression | 89.7 | 101.6 | 22.9 | 23.4 | 21.5 |
| Logistic regression | 92.5 | 104.1 | 21.8 | 20.8 | 21.5 |
| GP conditioning | 53.8 | 61.4 | 19.7 | 19.8 | 19.8 |
| Log density and gradient | 113.1 | 114.0 | 23.2 | 24.1 | 23.1 |

For the linear fit with both project references already built, launching through the SDK took 1,500 ms, or 528 ms with
`--no-build`. Direct launch took 80 ms. These separate measurements include command-line overhead, which depends on the
references, caches and SDK. For many short fits, keeping a process alive avoids that cost.

Plain `dotnet run` built Debug here. The following comparison times repeated work in the two build configurations.
The referenced projects also follow the build configuration.

| Workload | Debug, ms | Release, ms | Release speedup |
| --- | ---: | ---: | ---: |
| Hierarchical NUTS | 125.7106 | 13.6748 | 9.19× |
| Logistic NUTS | 29.6305 | 10.8464 | 2.73× |
| Linear regression | 4.3795 | 0.4582 | 9.56× |
| Logistic regression | 9.5662 | 0.8075 | 11.85× |
| GP conditioning | 0.7354 | 0.1700 | 4.33× |
| Log density and gradient | 0.1861 | 0.0748 | 2.49× |

## Which optimizations mattered

Default AOT and [speed-optimized AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/optimizing)
reported hardware acceleration for 128-bit vectors. Both reported no AVX2 or fused multiply-add support. Adding
`IlcInstructionSet=native` to the speed build enabled 256-bit vectors, AVX2 and fused multiply-add, as did JIT. This
closed much of the throughput gap.

Disabling AVX in the JIT build more than doubled the logistic sampler time and had little effect on the hierarchical
model. Disabling dynamic profile-guided optimization (PGO) increased the hierarchical time by 43% and the linear fit
time by 23%. The size of each effect depended on the workload.

| Repeated workload, ms | Default JIT | JIT without AVX | JIT without dynamic PGO | JIT without tiering |
| --- | ---: | ---: | ---: | ---: |
| Hierarchical NUTS | 12.5999 | 12.7097 | 17.9550 | 37.3190 |
| Logistic NUTS | 10.0494 | 22.3677 | 10.8720 | 174.3979 |
| Linear regression | 0.9561 | 2.2098 | 1.1752 | 1.2497 |
| Logistic regression | 0.7891 | 1.1927 | 0.9106 | 0.9048 |
| GP conditioning | 0.1625 | 0.2097 | 0.1908 | 0.1908 |
| Log density and gradient | 0.0725 | 0.2079 | 0.0771 | 1.3770 |

**Keep the runtime defaults for the baseline.** In a separate comparison, disabling tiered compilation made the gradient
about 19 times slower. Disabling ReadyToRun too removed most of that penalty.
[Tiered compilation](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation) can replace precompiled
methods with optimized code. This test identifies an interaction between those settings. It does not isolate a
particular framework method.

| Runtime setting | Repeated gradient, µs | Fresh process, ms |
| --- | ---: | ---: |
| Default JIT | 72.2 | 110.4 |
| Dynamic PGO off | 77.5 | 110.7 |
| Tiering off | 1362.8 | 154.5 |
| ReadyToRun off | 71.4 | 222.5 |
| Tiering and ReadyToRun off | 77.1 | 370.3 |
| AVX off | 199.8 | 219.3 |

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

The [driver](Comparison.cs) ran one active child at a time. Each round moved the first mode to the end. Every mode
used each position once per complete rotation. An incomplete rotation left at most one extra turn in any position.
The driver timed five fresh launches per mode externally.

For repeated work, the driver kept a process per mode, allowed at least 1.5 seconds of active warm-up and took the
median of 13 batches targeting 70 ms each. The child used a monotonic clock. See
[workload definitions and rerun commands](Reproduce.md) for inputs, seeds and output fields.

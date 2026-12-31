# Reproduce the AOT and JIT comparison

Run the commands from `notes/performance/aot-jit-comparison` in a checkout of this repository. Use the SDK selected by
[global.json](../../../global.json). The [reported results](README.md) used Windows x64. Install the
[Native AOT prerequisites](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/). On Windows, use an x64
Visual Studio Developer PowerShell with the C++ build tools and Windows SDK available.

The commands put executables and measurements under the local, Git-ignored `artifacts/` directory. The measurement
driver expects the directory names below. Use a clean shell with the default .NET runtime settings. Avoid other
CPU-intensive work while measuring.

## Quick comparison

Build and publish the same [C# file](Trial.cs) twice, then run the linear fit and the smaller logistic chain.

```shell
dotnet publish Trial.cs -c Release -p:PublishAot=false -o artifacts/jit
dotnet publish Trial.cs -c Release -o artifacts/aot
dotnet run --file Measure.cs -c Release -- quick
```

Read `artifacts/results/quick/summary.csv`. Compare `fresh_ms` for jobs that run once and `warm_ms` for work repeated in
one process. Both are medians in milliseconds. Each profile replaces its own output on the next run.

## Full experiment

Build all six variants. Speed AOT favors throughput. The last command additionally targets the build CPU. Only run its
output on a compatible machine.

```shell
dotnet build Trial.cs -c Debug -o artifacts/default-run
dotnet build Trial.cs -c Release -o artifacts/run
dotnet publish Trial.cs -c Release -p:PublishAot=false -o artifacts/jit
dotnet publish Trial.cs -c Release -o artifacts/aot
dotnet publish Trial.cs -c Release -p:OptimizationPreference=Speed -o artifacts/speed
dotnet publish Trial.cs -c Release -p:OptimizationPreference=Speed -p:IlcInstructionSet=native -o artifacts/native
```

Run a built app without arguments to inspect the vector features it can use. For example, on Windows run
`./artifacts/aot/Trial.exe` and `./artifacts/native/Trial.exe`. The app also reports its base directory. The original
`run` and `default-run` binaries came from the output directories printed by `dotnet run --file Trial.cs -c Release --`
and `dotnet run --file Trial.cs --`. The build commands above give those outputs predictable locations.

Run all five profiles, or name a subset after `--`. With no profile, the driver runs `observations`.

```shell
dotnet run --file Measure.cs -c Release -- observations scale runtime repeat configuration
```

| Profile | Comparison |
| --- | --- |
| `observations` | Six standard workloads with Release run, published JIT, three AOT variants and three JIT controls |
| `scale` | Two longer logistic chains, fresh processes only, with Release run, JIT, default AOT and CPU-targeted AOT |
| `runtime` | Fixed gradient with JIT, tiering, ReadyToRun, PGO and AVX controls |
| `repeat` | Six workloads in a different order with CPU-targeted AOT, published JIT and default AOT |
| `configuration` | Six workloads with Debug and Release run binaries |

The [driver](Comparison.cs) starts the published JIT executable for each control. It sets the following variables only
in the child process. AVX controls apply to x86 and x64.

| Mode | Child settings |
| --- | --- |
| `nopgo` | `DOTNET_TieredPGO=0` |
| `untiered` | `DOTNET_TieredCompilation=0` |
| `norr` | `DOTNET_ReadyToRun=0` |
| `fulljit` | `DOTNET_ReadyToRun=0` and `DOTNET_TieredCompilation=0` |
| `narrow` | `DOTNET_EnableAVX=0` |

## Workloads

[Workload.cs](Workload.cs) generates all inputs. Each NUTS call runs one chain with one worker and a fixed seed. Counts
below give adaptation steps followed by retained draws.

| Case | Work per operation |
| --- | --- |
| `hierarchy` | Eight-group binomial model, 200 + 200, target acceptance 0.95, seed 1 |
| `nuts` | Logistic NUTS, 512 rows, six coefficients, 100 + 100, seed 3 |
| `large` | Logistic NUTS, 4,096 rows, 11 coefficients, 100 + 100, seed 3 |
| `long` | Same model and data as `large`, 500 + 500 |
| `gradient` | Log density and gradient at one fixed point of the larger model, with preallocated workspace |
| `linear` | Multiple linear regression, 2,048 rows, 12 predictors plus intercept, seed 1793 |
| `logit` | Bernoulli regression with a logit link, 1,024 rows, five predictors plus intercept, seed 2719 |
| `gp` | Condition a Gaussian process at 160 inputs with fixed hyperparameters |

## Read the outputs

Each profile writes to `artifacts/results/<profile>/`. [Results.cs](Results.cs) generates `summary.csv` from the
recorded times and snapshots. The reference is the published JIT build, or Release run for `configuration`.

- `samples.csv` records whole-process wall time for `fresh` launches and elapsed time per operation for `warm` batches
  in the `ms` column. Exclude `warmup` batches from both medians. `setup_ms` and `first_ms` measure preparation and the
  first operation inside the process. `thread_bytes` counts managed allocations on the calling thread per operation.
- `summary.csv` reports both timing medians and the median absolute deviation of the warm batches as a percentage.
  The fresh-only profile leaves the warm columns empty.
- `*-first.csv` and `*-last.csv` hold round-trip numerical results from the same persistent process before and after the
  timed batches. The driver rejects nonfinite results or changed snapshots within a mode. For `scale`, it collects only
  the first snapshot in a separate process.
- For fits and gradients, `max_abs_delta` is the largest absolute difference from the reference. For chains it includes
  diagnostics, so use `max_mean_delta` and `max_position_delta` for differences in coordinate means and individual
  draws. Check `retained_steps` and divergence counts before comparing times.
- Each chain snapshot starts with the step size and warm-up divergence count. Each retained draw contributes the
  leapfrog count, termination code, log density and unconstrained coordinates. The
  [termination codes](../../../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/NutsTermination.cs) are 0 for
  turning, 1 for divergence and 2 for maximum depth.
- Linear regression writes the intercept, slopes and R². The logistic fit writes the log likelihood and coefficients.
  The GP writes the log marginal likelihood and 160 predicted means. Prediction is outside the timed region.
  The gradient case writes the log density and all derivatives.

In `samples.csv`, check the order for one case at a time. Each round moves the first mode to the end. In `quick`,
the `fresh` and `warm` stages both alternate between JIT first and AOT first, starting with JIT. During `warmup`,
modes drop out as they reach 1.5 seconds of active work.

## Compare ways to reset a gradient

[ClearGradient.cs](ClearGradient.cs) times NUTS on a Poisson regression written by hand. It gives the figures in the
[optimization guide](../../../numerics/Optimization.md#set-the-gradient-to-zero-with-fill), which come from Linux x64.

```shell
dotnet publish ClearGradient.cs -c Release -p:PublishAot=false -o artifacts/gradient-jit
dotnet publish ClearGradient.cs -c Release -p:OptimizationPreference=Speed -p:IlcInstructionSet=native -o artifacts/gradient-native
./artifacts/gradient-jit/ClearGradient fill
./artifacts/gradient-native/ClearGradient fill
```

Run both programs with each case below. For the JIT without profile-guided optimization, set `DOTNET_TieredPGO=0` and
run the first program again.

| Case | How the density sets the gradient to zero and calls `Math.Exp` |
| --- | --- |
| `fill` | `Fill(0)`, then direct calls |
| `clear` | `Clear`, then direct calls |
| `fill-delegate` | `Fill(0)`, then calls through a delegate made from `Math.Exp` |
| `clear-delegate` | `Clear`, then calls through a delegate made from `Math.Exp` |

For each build and case, start five processes, one at a time. Take the median of the five times they print.
Each process discards its first two timings and prints the median of the next three. Check that the number of
evaluations and the last coordinate of the last draw are the same for every case.

## Check the runtime and command-line overhead

On Windows, [Probe.cs](Probe.cs) lists the CoreCLR and JIT modules if present. The release run also prints the JIT
listing for the entry point when you enable the two diagnostic variables below. Use a separate PowerShell session for
these diagnostics.

```powershell
dotnet run --file Probe.cs --
dotnet publish Probe.cs -c Release -o artifacts/probe
./artifacts/probe/Probe.exe
$env:DOTNET_JitDisasmAssemblies = 'Probe'
$env:DOTNET_JitDisasm = 'Program:<Main>$'
dotnet run --file Probe.cs -c Release --
```

For SDK overhead, run `dotnet run --file Trial.cs -c Release -- linear` once after publishing. This refreshes the cached
executable that `--no-build` expects. Then time each command below five times in the same order and use the median wall
time. On Windows use PowerShell `Measure-Command`.

```powershell
dotnet run --file Trial.cs -c Release -- linear
dotnet run --file Trial.cs -c Release --no-build -- linear
./artifacts/run/Trial.exe linear
```

For an independent check of the long chain, run the following in a fresh x64 PowerShell session after `scale`.
It compares the JIT snapshot with AVX disabled to the default AOT snapshot. A match on another CPU is not guaranteed.

```powershell
$env:DOTNET_EnableAVX = '0'
$snapshot = 'check' | ./artifacts/jit/Trial.exe long server
$snapshot[1] -ceq (Get-Content -Raw artifacts/results/scale/long-aot-first.csv)
```

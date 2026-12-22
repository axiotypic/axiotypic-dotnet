# Statistical resampling benchmarks

## Randomized calls

Each call uses 999 bootstrap replicates or randomized assignments. Observations
is the size of each sample. PCG64-DXSM seeded with 438 generates the same input
for both engines. A separate generator seeded with 729 supplies the resampling
stream, continuing across invocations. The timings exclude generator setup.

- `BootstrapMeans` uses the specialized mean implementation. `BootstrapReplicates`
  passes the mean as a callback. Both return an array of 999 doubles.
- The three interval methods estimate a two-sided 95% interval for the mean.
  BCa also computes a delete-one jackknife. The interval methods sort the
  pooled replicate buffer in place.
- `Independent` and `Paired` compare means. `Pairings` measures Pearson
  correlation with the first sample fixed. Its timing includes the extra
  work of computing the correlation for each assignment.

For 256 observations, the PCG64-DXSM percentile and BCa intervals took 490 and
476 µs per call. With Philox they took 741 and 720 µs. Returning an array of
replicates used 8,016 bytes. The interval methods reported at most one managed
byte per call on average, and all permutation tests reported zero after warmup.

| Method | Observations | Generator | Mean | StdDev | Allocated |
| --- | ---: | --- | ---: | ---: | ---: |
| BootstrapMeans | 32 | Pcg64Dxsm | 40.02 µs | 0.155 µs | 8016 B |
| BootstrapReplicates | 32 | Pcg64Dxsm | 52.94 µs | 1.216 µs | 8016 B |
| Percentile | 32 | Pcg64Dxsm | 84.21 µs | 1.400 µs | 0 B |
| Basic | 32 | Pcg64Dxsm | 87.52 µs | 1.679 µs | 0 B |
| BiasCorrectedAndAccelerated | 32 | Pcg64Dxsm | 86.73 µs | 1.839 µs | 0 B |
| Independent | 32 | Pcg64Dxsm | 307.58 µs | 5.592 µs | 0 B |
| Paired | 32 | Pcg64Dxsm | 189.47 µs | 3.981 µs | 0 B |
| Pairings | 32 | Pcg64Dxsm | 526.10 µs | 8.769 µs | 0 B |
| BootstrapMeans | 32 | Philox | 72.44 µs | 2.455 µs | 8016 B |
| BootstrapReplicates | 32 | Philox | 89.47 µs | 1.399 µs | 8016 B |
| Percentile | 32 | Philox | 115.71 µs | 1.107 µs | 0 B |
| Basic | 32 | Philox | 119.14 µs | 4.493 µs | 0 B |
| BiasCorrectedAndAccelerated | 32 | Philox | 123.62 µs | 2.934 µs | 0 B |
| Independent | 32 | Philox | 565.33 µs | 5.975 µs | 0 B |
| Paired | 32 | Philox | 317.06 µs | 38.996 µs | 0 B |
| Pairings | 32 | Philox | 697.43 µs | 7.369 µs | 0 B |
| BootstrapMeans | 256 | Pcg64Dxsm | 293.92 µs | 5.819 µs | 8016 B |
| BootstrapReplicates | 256 | Pcg64Dxsm | 449.28 µs | 9.140 µs | 8016 B |
| Percentile | 256 | Pcg64Dxsm | 490.04 µs | 17.329 µs | 1 B |
| Basic | 256 | Pcg64Dxsm | 474.58 µs | 8.432 µs | 1 B |
| BiasCorrectedAndAccelerated | 256 | Pcg64Dxsm | 476.47 µs | 4.119 µs | 1 B |
| Independent | 256 | Pcg64Dxsm | 2,551.14 µs | 30.942 µs | 0 B |
| Paired | 256 | Pcg64Dxsm | 1,497.43 µs | 20.664 µs | 0 B |
| Pairings | 256 | Pcg64Dxsm | 3,856.06 µs | 14.391 µs | 0 B |
| BootstrapMeans | 256 | Philox | 557.53 µs | 5.384 µs | 8016 B |
| BootstrapReplicates | 256 | Philox | 719.05 µs | 8.799 µs | 8016 B |
| Percentile | 256 | Philox | 741.09 µs | 17.976 µs | 1 B |
| Basic | 256 | Philox | 745.45 µs | 15.846 µs | 1 B |
| BiasCorrectedAndAccelerated | 256 | Philox | 719.56 µs | 12.166 µs | 1 B |
| Independent | 256 | Philox | 3,809.87 µs | 57.238 µs | 0 B |
| Paired | 256 | Philox | 1,674.98 µs | 14.822 µs | 0 B |
| Pairings | 256 | Philox | 4,561.81 µs | 57.379 µs | 0 B |

## Exhaustive permutations and jackknife

These cases use no random draws during measurement. Each permutation test
enumerates every assignment of the observations. The jackknife computes
the bias and standard error of the mean. The counts below exclude the
initial evaluation on the original data.

| Method | Observations per sample | Assignments or omissions | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: | ---: |
| Independent | 6 | 924 | 24,572.1 ns | 1,205.99 ns | 0 B |
| Paired | 10 | 1024 | 35,784.8 ns | 2,323.96 ns | 0 B |
| Pairings | 6 | 720 | 55,255.5 ns | 338.10 ns | 0 B |
| JackknifeMean | 32 | 32 | 846.2 ns | 6.89 ns | 0 B |
| JackknifeMean | 256 | 256 | 29,149.9 ns | 322.70 ns | 0 B |

## Reproduce

The [benchmark source](Axiotypic.Numerics.Benchmarks/StatisticalResamplingBenchmarks.cs)
runs in Release mode. Mean and standard deviation are per call. Allocation
is managed memory per call after warmup. The measurements used an Intel
Core Ultra 9 285H on Windows 11 with .NET 11.0.1 x64, SDK 11.0.101 and
BenchmarkDotNet 0.16.0-preview.2. This short run is a local baseline.
Machine load and runtime changes can affect the timings.

From the repository root, run the following command.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*StatisticalResampling*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --artifacts BenchmarkDotNet.Artifacts/StatisticalResampling
```

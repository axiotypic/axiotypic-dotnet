# Statistical resampling benchmarks

## Randomized calls

Each call uses 999 bootstrap replicates or randomized assignments. Observations is the size of each sample. PCG64-DXSM
seeded with 438 generates the same input for both engines. A separate generator seeded with 729 supplies the resampling
stream, continuing across invocations. The timings exclude generator setup.

- `BootstrapMeans` uses the specialized mean implementation. `BootstrapReplicates`
  passes the mean as a callback. Both return an array of 999 doubles.
- The three interval methods estimate a two-sided 95% interval for the mean. BCa also computes a delete-one jackknife.
  These measurements used a full sort of the pooled replicate buffer. For 64 or more replicates, the interval methods
  now select the neighbors of each limit.
- `Independent` and `Paired` compare means. `Pairings` measures Pearson correlation with the first sample fixed. Its
  timing includes the extra work of computing the correlation for each assignment.

For 256 observations, the PCG64-DXSM percentile and BCa intervals took 375 and 372 µs per call. With Philox they took
631 and 616 µs. Returning an array of replicates used 8,016 bytes. The interval methods reported at most one managed
byte per call on average, and all permutation tests reported zero after warmup.

| Method | Observations | Generator | Mean | StdDev | Allocated |
| --- | ---: | --- | ---: | ---: | ---: |
| BootstrapMeans | 32 | Pcg64Dxsm | 41.10 µs | 1.388 µs | 8016 B |
| BootstrapReplicates | 32 | Pcg64Dxsm | 52.92 µs | 0.324 µs | 8016 B |
| Percentile | 32 | Pcg64Dxsm | 81.71 µs | 0.377 µs | 0 B |
| Basic | 32 | Pcg64Dxsm | 82.46 µs | 0.791 µs | 0 B |
| BiasCorrectedAndAccelerated | 32 | Pcg64Dxsm | 83.63 µs | 0.660 µs | 0 B |
| Independent | 32 | Pcg64Dxsm | 305.63 µs | 3.570 µs | 0 B |
| Paired | 32 | Pcg64Dxsm | 171.69 µs | 2.730 µs | 0 B |
| Pairings | 32 | Pcg64Dxsm | 497.09 µs | 2.182 µs | 0 B |
| BootstrapMeans | 32 | Philox | 68.32 µs | 0.094 µs | 8016 B |
| BootstrapReplicates | 32 | Philox | 85.32 µs | 0.174 µs | 8016 B |
| Percentile | 32 | Philox | 111.87 µs | 1.097 µs | 0 B |
| Basic | 32 | Philox | 110.12 µs | 0.609 µs | 0 B |
| BiasCorrectedAndAccelerated | 32 | Philox | 110.68 µs | 0.389 µs | 0 B |
| Independent | 32 | Philox | 432.45 µs | 0.980 µs | 0 B |
| Paired | 32 | Philox | 200.91 µs | 0.821 µs | 0 B |
| Pairings | 32 | Philox | 564.17 µs | 2.514 µs | 0 B |
| BootstrapMeans | 256 | Pcg64Dxsm | 282.90 µs | 0.706 µs | 8016 B |
| BootstrapReplicates | 256 | Pcg64Dxsm | 357.20 µs | 0.880 µs | 8016 B |
| Percentile | 256 | Pcg64Dxsm | 374.57 µs | 5.532 µs | 1 B |
| Basic | 256 | Pcg64Dxsm | 366.21 µs | 1.896 µs | 1 B |
| BiasCorrectedAndAccelerated | 256 | Pcg64Dxsm | 371.71 µs | 2.678 µs | 1 B |
| Independent | 256 | Pcg64Dxsm | 2,338.09 µs | 6.897 µs | 0 B |
| Paired | 256 | Pcg64Dxsm | 1,212.18 µs | 2.119 µs | 0 B |
| Pairings | 256 | Pcg64Dxsm | 3,807.82 µs | 117.077 µs | 0 B |
| BootstrapMeans | 256 | Philox | 538.49 µs | 2.743 µs | 8016 B |
| BootstrapReplicates | 256 | Philox | 630.05 µs | 1.980 µs | 8016 B |
| Percentile | 256 | Philox | 631.33 µs | 4.281 µs | 1 B |
| Basic | 256 | Philox | 635.84 µs | 4.904 µs | 1 B |
| BiasCorrectedAndAccelerated | 256 | Philox | 615.87 µs | 5.212 µs | 1 B |
| Independent | 256 | Philox | 3,410.33 µs | 15.740 µs | 0 B |
| Paired | 256 | Philox | 1,478.16 µs | 12.050 µs | 0 B |
| Pairings | 256 | Philox | 4,249.60 µs | 4.197 µs | 0 B |

## Exhaustive permutations and jackknife

These cases use no random draws during measurement. Each permutation test enumerates every assignment of the
observations. The jackknife computes the bias and standard error of the mean. The counts below exclude the initial
evaluation on the original data.

| Method | Observations per sample | Assignments or omissions | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: | ---: |
| Independent | 6 | 924 | 21,353.1 ns | 785.39 ns | 0 B |
| Paired | 10 | 1024 | 22,101.5 ns | 637.48 ns | 0 B |
| Pairings | 6 | 720 | 54,233.5 ns | 60.47 ns | 0 B |
| JackknifeMean | 32 | 32 | 766.2 ns | 1.62 ns | 0 B |
| JackknifeMean | 256 | 256 | 8,117.2 ns | 11.83 ns | 0 B |

## Several workers

The times in microseconds cover 1,999 replicates or randomized assignments. The generator uses one continuous Philox
stream. The [workers](../Statistical-resampling.md#use-several-processor-cores) use a separate stream per replicate.
This changes the draws, but the number of workers has no effect on them.

| Method | Observations | Generator | 1 worker | 4 workers | No limit |
| --- | ---: | ---: | ---: | ---: | ---: |
| Means | 32 | 117 | 196 | 66 | 54 |
| MedianInterval | 32 | 1,097 | 1,005 | 251 | 154 |
| Independent | 32 | 1,018 | 1,152 | 252 | 116 |
| Pairings | 32 | 805 | 916 | 228 | 108 |
| Means | 256 | 928 | 1,023 | 283 | 143 |
| MedianInterval | 256 | 5,602 | 5,455 | 1,504 | 569 |
| Independent | 256 | 8,247 | 8,799 | 1,891 | 656 |
| Pairings | 256 | 6,168 | 6,999 | 1,597 | 578 |

With no limit, the 16 cores took between a twelfth and a half of the generator's time. The gain is smallest for `Means`
of 32 observations, where one worker takes 1.7 times as long as the generator, because each replicate sets up its
own stream. The stream also costs about 140 bytes a replicate, or 270 to 350 KB a call here. The generator allocates
only the array that `Means` returns.

These measurements used an Apple M3 Max with 16 cores on macOS 27.3 with .NET 11.0.1 Arm64, SDK 11.0.101 and
BenchmarkDotNet 0.16.0-preview.2. They have not been repeated on x64.

```shell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*SeededResampling*" --job Short --warmupCount 3 --iterationCount 5 --iterationTime 100 --unrollFactor 1
```

## Reproduce

The [benchmark source](Axiotypic.Numerics.Benchmarks/StatisticalResamplingBenchmarks.cs) runs in Release mode.
Mean and standard deviation are per call. Allocation is managed memory per call after warmup. Except for several
workers, the measurements used an Intel Core Ultra 9 285H on Windows 11 with .NET 11.0.1 x64, SDK 11.0.101 and
BenchmarkDotNet 0.16.0-preview.2. Each case ran in its own process on two performance cores, which `--affinity 12288`
selects on that processor. Leave that option out on another. This short run is a local baseline. Machine load and
runtime changes can affect the timings.

From the repository root, run the following command.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*StatisticalResampling*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --affinity 12288 `
    --artifacts BenchmarkDotNet.Artifacts/StatisticalResampling
```

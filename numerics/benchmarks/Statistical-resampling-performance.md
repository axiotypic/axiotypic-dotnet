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

## Exact Pearson permutation tests

[`PearsonPairings`](../Statistical-resampling.md#test-pearson-correlation) tries a 128-bit sum for exhaustive
tests and for tests with at least 64 random draws. It first checks whether every possible sum fits. If the check
fails, the test uses the original exact calculation for every order. The generic callback test stays the same.

For 999 draws of 128 pairs, the change cut the time from 1.86 to 1.03 ms for uniform doubles, from 14.71 to
0.98 ms for integers near 2⁵³ and from 13.99 to 1.06 ms for decimal scores. The decimal test allocated
197,242 bytes per call, down from 12,468,336. The 720 orders of six distinct scores with a large last score
took about 30 µs instead of 204 to 209 µs. The exact upper count stayed at one.

### Why the comparison is exact

Reordering the second sample leaves both means and both sums of squared deviations fixed. For nonconstant
finite samples the larger sum of paired products therefore gives the larger Pearson correlation.
The [calculation](../src/Axiotypic.Statistics/PermutationTest.Pearson.cs) expresses each sample in whole units
that preserve every digit or bit. It subtracts that sample's minimum, then divides by the greatest common
divisor of the differences. Both operations preserve all ties.

To see why, write the original values as `x = a + s*u` and `y = b + t*v`. The steps `s` and `t` are positive.
In the sum of products, `n*a*b + a*t*sum(v) + b*s*sum(u)` is the same for every order. Only
`s*t*sum(u*v)` changes. Comparing the sums of the integer products gives the same order as comparing the
original sums. The test reports the coefficient on the original inputs.

Let `U` and `V` be the largest reduced counts. The test checks with `BigInteger` that each fits in `ulong` and
that `n*U*V` fits in `UInt128`. All terms are nonnegative, so this bounds every partial sum in every order.
The test multiplies into 128 bits and compares the sums directly. A tie needs no further calculation.
The bound can reject inputs whose actual sums would fit. The original code handles them exactly with
`ExactDotProduct` for doubles and `BigInteger` for the other types.

### How to read the tables

Each timing cell gives median microseconds and managed bytes per upper-tail call. **Callback** passes
`Stats.PearsonCorrelation<T, T, double>` to `Pairings`. **Original** uses the exact calculation before the change.
**Trial** includes the cost of reducing the samples and checking the bound. The last column shows what the
public method used.

- `128` uses the trial with 128-bit sums.
- `wide` uses the trial with a failed range check and the original calculation.
- `short` uses the original calculation. The trial column shows what trying the conversion would have cost.

L and U count orders in the inclusive lower and upper tails. T counts ties, so `T = L + U - orders`.
The two exact methods agreed on all three counts, the observed coefficient and all three p-values for every
row with one and three workers. At zero correlation the callback counted one tie and 355 orders in the
upper tail. The exact calculation counted 12 ties and 366 orders in that tail.

### Exhaustive tests

The budget equals the number of orders. The first six rows use 720, the limits row uses 120 and the remaining
rows use six. No test here draws random numbers.

- The first four rows pair `[0, 1, 2, 3, 4, M]` with itself. The row gives `M`. The repeated row changes 2 to 1
  at `M = 1,000,000,000`. The zero row pairs `[0, 1, 2, 3, 4, 10]` with `[4, 1, 0, 3, 5, 2]`.
- The limits row pairs `[-h, h, 0, e, -e]` with `[h, h, e, -e, 0]`, where `h = double.MaxValue` and
  `e = double.Epsilon`.
- The tenths rows pair `[0, 1, 2]` with `[1, 3, 2]`. The fractions rows use `[0.1, 0.30, 0.2]` for the second sample.
  The adjacent integers start at 2⁵³. Both samples contain the same three consecutive integers.
  Converting them to `double` in the rounded row merges the first two.

| Inputs | Exact L/T/U | Callback L/U | Callback µs / B | Original µs / B | Trial µs / B | Used |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| double 100,000 | 720/1/1 | 720/1 | 61.61 / 832 | 207.22 / 110,456 | 30.66 / 1,608 | 128 |
| double 1,000,000 | 720/1/1 | 720/120 | 60.09 / 4,032 | 208.79 / 110,456 | 30.40 / 1,608 | 128 |
| double 10,000,000 | 720/1/1 | 720/120 | 60.37 / 4,000 | 204.25 / 114,680 | 30.05 / 1,608 | 128 |
| double 1,000,000,000 | 720/1/1 | 720/120 | 59.87 / 832 | 203.53 / 115,064 | 30.39 / 1,608 | 128 |
| double repeated | 720/2/2 | 720/120 | 59.39 / 832 | 204.30 / 115,016 | 30.01 / 1,608 | 128 |
| double zero | 366/12/366 | 366/355 | 60.15 / 832 | 196.33 / 98,568 | 30.66 / 1,544 | 128 |
| double limits | 60/8/68 | 84/84 | 8.60 / 808 | 88.35 / 163,584 | 90.64 / 168,864 | wide |
| int tenths | 5/2/3 | 5/3 | 0.54 / 736 | 0.89 / 1,120 | 0.55 / 1,328 | 128 |
| long tenths | 5/2/3 | 5/3 | 0.53 / 760 | 1.68 / 1,120 | 0.57 / 1,328 | 128 |
| decimal tenths | 5/2/3 | 5/3 | 0.88 / 832 | 4.12 / 3,136 | 2.34 / 2,288 | 128 |
| decimal fractions | 5/2/3 | 5/3 | 0.93 / 832 | 4.17 / 3,136 | 2.47 / 2,288 | 128 |
| double fractions | 5/1/2 | 5/3 | 0.44 / 760 | 1.89 / 1,912 | 1.05 / 1,840 | 128 |
| long adjacent | 6/1/1 | 6/1 | 0.64 / 760 | 3.51 / 3,232 | 1.13 / 1,520 | 128 |
| double rounded | 6/2/2 | 6/2 | 0.52 / 760 | 1.91 / 1,808 | 1.13 / 1,520 | 128 |

### Sampled tests

Each sample has 128 observations. The first nine rows use 999 draws. The last four repeat the uniform case
with the stated budget. Counts exclude the extra observation that adds one to each numerator and denominator
when the test calculates a sampled p-value.

- PCG64-DXSM with seed 438 fills both uniform samples in turn. The offset adds 10¹². The near-zero case
  pairs the numbers from −63.5 to 63.5 in steps of one with their squares and adds 1/1024 to the first square.
- For a uniform value `z`, binary uses `floor(2*z)` and scores use `floor(2000*z) - 1000`.
  The long offset adds 2⁵³ to each score. Decimal scores divide each score by 1,000.
- The long limits row replaces the first two scores of the first sample with the smallest and largest `long`
  and pairs this sample with itself. The mixed decimal row replaces the first decimal score with `1e-28m`.

| Inputs | Exact L/T/U | Callback L/U | Callback µs / B | Original µs / B | Trial µs / B | Used |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| double uniform | 769/0/230 | 769/230 | 1,481.19 / 139,624 | 1,855.08 / 283,898 | 1,030.80 / 189,674 | 128 |
| double offset | 769/0/230 | 769/230 | 1,484.97 / 139,624 | 1,835.60 / 267,898 | 1,006.80 / 154,458 | 128 |
| double near zero | 533/0/466 | 533/466 | 1,477.72 / 139,634 | 1,861.71 / 313,826 | 1,029.36 / 188,818 | 128 |
| int binary | 495/129/633 | 495/633 | 2,887.47 / 138,088 | 1,614.53 / 146,994 | 968.58 / 146,192 | 128 |
| int scores | 769/0/230 | 769/230 | 2,905.94 / 138,088 | 1,616.19 / 146,984 | 972.14 / 146,202 | 128 |
| long offset | 769/0/230 | 769/230 | 3,406.06 / 139,624 | 14,712.88 / 10,405,836 | 981.24 / 154,394 | 128 |
| decimal scores | 769/0/230 | 769/230 | 6,358.57 / 142,696 | 13,991.00 / 12,468,336 | 1,062.13 / 197,242 | 128 |
| long limits | 999/0/0 | 999/0 | 2,947.99 / 139,624 | 8,956.02 / 5,428,692 | 9,016.55 / 5,429,188 | wide |
| decimal mixed | 761/0/238 | 761/238 | 6,398.89 / 142,696 | 13,898.60 / 12,452,240 | 13,901.38 / 12,462,672 | wide |
| double 4 draws | 3/0/1 | 3/1 | 5.58 / 4,304 | 9.01 / 5,288 | 46.22 / 54,346 | short |
| double 16 draws | 13/0/3 | 13/3 | 19.71 / 5,936 | 27.69 / 8,648 | 54.39 / 55,978 | short |
| double 32 draws | 24/0/8 | 24/8 | 38.83 / 8,112 | 52.72 / 13,128 | 65.90 / 58,154 | short |
| double 64 draws | 51/0/13 | 51/13 | 76.90 / 12,464 | 102.41 / 22,089 | 87.51 / 62,506 | 128 |

At 32 draws the trial took 65.90 µs against 52.72 µs for the original. At 64 draws it took 87.51 µs against
102.41 µs, though it still allocated more. This is why the test skips conversion below 64 random draws.
That cutoff is a timing choice. It cannot change the result. The six-order exhaustive tests benefited from
conversion because each sample had only three values.

Across the tables, 21 inputs used 128-bit sums. Three of the 24 inputs checked needed wider arithmetic,
covering 2,118 of the 13,537 orders checked. For these rows, checking the range added up to 2.6% to elapsed
time in this run. The three short tests skipped the check. These frequencies describe the chosen examples.

### Repeat the Pearson measurements

Run the [comparison](Axiotypic.Numerics.Benchmarks/PearsonPairingsComparison.cs) from the repository root.

```shell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --pearson-pairings
```

The tables show a single Release JIT process on a 16-core Apple M3 Max with 48 GiB of memory, macOS 27.3.1,
.NET 11.0.1 Arm64 and SDK 11.0.101. Tiered compilation, dynamic PGO and ReadyToRun used their defaults.
The timed calls use one worker on the calling thread. Every call starts with seed 729. Each sampled order
has its own Philox stream, so all methods get the same assignments. The check outside the timer also runs
both exact methods with three workers. A mismatch stops the run.

The comparison excludes process startup, input generation, correctness checks and warmup. It includes the
coefficient, arithmetic setup, shuffles or enumeration and counting. Each method warms up for at least 150 ms.
During warmup the batch size doubles when a batch takes less than 30 ms. Nine measured rounds rotate which
method goes first. The comparison divides the median batch time and median bytes allocated on that thread
by the calls per batch. Machine load can affect the times. A separate run gave the same counts and also found
the trial slower at 32 draws and faster at 64. These measurements cover one processor and runtime.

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

[`PearsonPairings`](../Statistical-resampling.md#test-pearson-correlation) compares sums of products exactly.
It tries to use 128-bit sums for all exhaustive tests. For sampled tests, the cost of preparing the inputs
depends on their type and size. The [short runs](#short-runs) and [larger samples](#larger-double-samples)
below show how we chose when to try the conversion.

For 999 draws of 128 pairs, 128-bit sums cut the time from 2.61 to 1.29 ms for uniform doubles, from 32.02 to
1.58 ms for integers near 2⁵³ and from 38.04 to 2.09 ms for decimal scores. The decimal test allocated
197,344 bytes per call, down from 12,468,336. Both exact methods counted one order in the upper tail for the
six distinct scores with a large last score.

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
`ExactDotProduct` for doubles and `BigInteger` for the other types. If the first sample alone exceeds the 64-bit
limit, the test can go straight to `ExactDotProduct` without converting the second sample. For the other types,
the original calculation reuses any whole numbers the check already computed.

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
| double 100,000 | 720/1/1 | 720/1 | 65.69 / 832 | 338.29 / 110,456 | 31.82 / 1,720 | 128 |
| double 1,000,000 | 720/1/1 | 720/120 | 63.85 / 4,032 | 215.28 / 110,456 | 31.35 / 1,720 | 128 |
| double 10,000,000 | 720/1/1 | 720/120 | 63.01 / 4,000 | 216.26 / 114,680 | 32.03 / 1,720 | 128 |
| double 1,000,000,000 | 720/1/1 | 720/120 | 63.56 / 832 | 216.29 / 115,064 | 31.87 / 1,720 | 128 |
| double repeated | 720/2/2 | 720/120 | 151.79 / 832 | 459.16 / 115,016 | 67.38 / 1,720 | 128 |
| double zero | 366/12/366 | 366/355 | 149.21 / 832 | 495.94 / 98,568 | 86.68 / 1,656 | 128 |
| double limits | 60/8/68 | 84/84 | 23.47 / 808 | 310.79 / 163,584 | 186.88 / 166,568 | wide |
| int tenths | 5/2/3 | 5/3 | 0.56 / 736 | 0.99 / 1,120 | 0.67 / 1,440 | 128 |
| long tenths | 5/2/3 | 5/3 | 0.55 / 760 | 3.92 / 1,120 | 0.91 / 1,440 | 128 |
| decimal tenths | 5/2/3 | 5/3 | 1.59 / 832 | 6.23 / 3,136 | 4.26 / 2,400 | 128 |
| decimal fractions | 5/2/3 | 5/3 | 1.55 / 832 | 5.09 / 3,136 | 3.82 / 2,400 | 128 |
| double fractions | 5/1/2 | 5/3 | 0.69 / 760 | 3.23 / 1,912 | 1.67 / 1,952 | 128 |
| long adjacent | 6/1/1 | 6/1 | 0.85 / 760 | 4.07 / 3,232 | 1.71 / 1,632 | 128 |
| double rounded | 6/2/2 | 6/2 | 1.68 / 760 | 3.65 / 1,808 | 2.27 / 1,632 | 128 |

### Sampled tests

Each row uses 999 draws of 128 pairs. Counts exclude the extra observation that adds one to each numerator
and denominator when the test calculates a sampled p-value.

- PCG64-DXSM with seed 438 fills both uniform samples in turn. The offset adds 10¹². The near-zero case
  pairs the numbers from −63.5 to 63.5 in steps of one with their squares and adds 1/1024 to the first square.
- For a uniform value `z`, binary uses `floor(2*z)` and scores use `floor(2000*z) - 1000`.
  The long offset adds 2⁵³ to each score. Decimal scores divide each score by 1,000.
- The long limits row replaces the first two scores of the first sample with the smallest and largest `long`
  and pairs this sample with itself. The mixed decimal row replaces the first decimal score with `1e-28m`.

| Inputs | Exact L/T/U | Callback L/U | Callback µs / B | Original µs / B | Trial µs / B | Used |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| double uniform | 769/0/230 | 769/230 | 1,543.55 / 139,624 | 2,613.64 / 283,909 | 1,294.97 / 189,786 | 128 |
| double offset | 769/0/230 | 769/230 | 2,780.86 / 139,624 | 3,096.77 / 267,909 | 2,333.15 / 154,560 | 128 |
| double near zero | 533/0/466 | 533/466 | 2,342.29 / 139,624 | 5,416.29 / 313,837 | 1,938.32 / 188,930 | 128 |
| int binary | 495/129/633 | 495/633 | 5,060.31 / 138,088 | 3,287.03 / 146,984 | 2,625.99 / 146,314 | 128 |
| int scores | 769/0/230 | 769/230 | 4,971.45 / 138,088 | 2,573.73 / 146,984 | 1,495.80 / 146,314 | 128 |
| long offset | 769/0/230 | 769/230 | 8,347.04 / 139,624 | 32,016.65 / 10,405,836 | 1,576.46 / 154,496 | 128 |
| decimal scores | 769/0/230 | 769/230 | 12,162.30 / 142,696 | 38,041.45 / 12,468,336 | 2,090.43 / 197,344 | 128 |
| long limits | 999/0/0 | 999/0 | 9,046.66 / 139,624 | 28,025.75 / 5,428,692 | 27,777.10 / 5,429,188 | wide |
| decimal mixed | 761/0/238 | 761/238 | 11,177.96 / 142,696 | 19,401.50 / 12,452,240 | 20,322.10 / 12,452,512 | wide |

### Short runs

These rows repeat four of the 128-pair tests with fewer draws. The original calculation for `int`, `long` and
`decimal` already converts both samples to whole numbers. Reducing those numbers can save work on every draw,
especially when the original products exceed 64 bits. Doubles can skip that conversion entirely.

| Inputs | Exact L/T/U | Callback L/U | Callback µs / B | Original µs / B | Trial µs / B | Used |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| double uniform, 4 draws | 3/0/1 | 3/1 | 7.58 / 4,304 | 12.28 / 5,288 | 54.63 / 54,458 | short |
| double uniform, 16 draws | 13/0/3 | 13/3 | 35.01 / 5,936 | 47.55 / 8,648 | 54.92 / 56,090 | short |
| double uniform, 32 draws | 24/0/8 | 24/8 | 59.23 / 8,112 | 139.38 / 13,128 | 65.40 / 58,266 | short |
| double uniform, 64 draws | 51/0/13 | 51/13 | 135.70 / 12,464 | 154.55 / 22,089 | 140.40 / 62,618 | 128 |
| int scores, 1 draw | 0/0/1 | 0/1 | 12.48 / 2,360 | 6.64 / 11,256 | 16.47 / 10,576 | short |
| int scores, 4 draws | 3/0/1 | 3/1 | 39.14 / 2,768 | 17.58 / 11,664 | 30.93 / 10,984 | short |
| int scores, 8 draws | 7/0/1 | 7/1 | 79.95 / 3,312 | 31.48 / 12,208 | 45.64 / 11,528 | short |
| int scores, 16 draws | 13/0/3 | 13/3 | 120.40 / 4,400 | 59.53 / 13,296 | 47.91 / 12,616 | 128 |
| int scores, 32 draws | 24/0/8 | 24/8 | 223.43 / 6,576 | 158.66 / 15,473 | 79.95 / 14,792 | 128 |
| long offset, 1 draw | 0/0/1 | 0/1 | 18.02 / 3,896 | 122.80 / 50,169 | 54.56 / 18,768 | short |
| long offset, 4 draws | 3/0/1 | 3/1 | 54.78 / 4,304 | 190.24 / 81,299 | 81.93 / 19,176 | short |
| long offset, 8 draws | 7/0/1 | 7/1 | 57.15 / 4,848 | 257.24 / 122,805 | 74.36 / 19,720 | 128 |
| long offset, 16 draws | 13/0/3 | 13/3 | 80.62 / 5,936 | 345.08 / 205,815 | 49.49 / 20,808 | 128 |
| long offset, 32 draws | 24/0/8 | 24/8 | 120.24 / 8,112 | 633.70 / 371,839 | 45.64 / 22,985 | 128 |
| decimal scores, 1 draw | 0/0/1 | 0/1 | 10.39 / 6,968 | 90.57 / 68,682 | 145.36 / 61,618 | short |
| decimal scores, 4 draws | 3/0/1 | 3/1 | 53.76 / 7,376 | 251.48 / 105,955 | 220.79 / 62,026 | short |
| decimal scores, 8 draws | 7/0/1 | 7/1 | 85.51 / 7,920 | 415.40 / 155,654 | 106.11 / 62,570 | 128 |
| decimal scores, 16 draws | 13/0/3 | 13/3 | 274.26 / 9,008 | 934.59 / 255,050 | 452.91 / 63,658 | 128 |
| decimal scores, 32 draws | 24/0/8 | 24/8 | 499.14 / 11,184 | 1,853.80 / 453,845 | 228.26 / 65,834 | 128 |

For 128 pairs, the test tries 128-bit sums at 16 draws for `int` and eight for `long` and `decimal`. The trial
took longer for the `int` scores at eight draws and less time at 16. With the large offset, the `long` products
already need more than 64 bits. Even a few draws can repay the cost of reducing them. The eight-draw cutoff
leaves some of that gain unused for small budgets because `long` can also hold small scores.

At 32 draws, reducing the `long` scores cut allocations from about 372 KB to 23 KB per call. For the decimals,
allocations fell from about 454 KB to 66 KB. Doubles keep the 64-draw cutoff on small samples. At 32 draws
the trial used more than four times as much memory, and the timing advantage varied between runs.

### Larger double samples

For each length, the generator starts again at seed 438 and fills the two samples in turn. The wide case
changes only the first value of the first sample to `double.Epsilon`. That one value makes the first reduced
range too large for 64 bits.

| Inputs | Exact L/T/U | Callback L/U | Callback µs / B | Original µs / B | Trial µs / B | Used |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| uniform, 1,024 pairs, 64 draws | 58/0/6 | 58/6 | 2,446.50 / 33,968 | 2,926.53 / 43,968 | 1,192.99 / 431,637 | 128 |
| uniform, 1,024 pairs, 128 draws | 112/0/16 | 112/16 | 5,380.84 / 42,672 | 8,241.62 / 62,216 | 4,273.55 / 440,341 | 128 |
| uniform, 4,096 pairs, 64 draws | 4/0/60 | 4/60 | 3,000.55 / 107,696 | 23,962.60 / 117,848 | 18,104.40 / 1,705,524 | short |
| uniform, 4,096 pairs, 128 draws | 8/0/120 | 8/120 | 9,431.34 / 116,400 | 15,440.02 / 136,280 | 12,603.46 / 1,714,228 | 128 |
| uniform, 65,536 pairs, 64 draws | 3/0/61 | 3/61 | 124,803.60 / 1,582,256 | 154,912.60 / 1,592,408 | 154,490.20 / 28,583,528 | short |
| uniform, 65,536 pairs, 128 draws | 5/0/123 | 5/123 | 186,146.30 / 1,590,960 | 185,319.40 / 1,610,840 | 139,166.10 / 28,592,240 | 128 |
| wide, 65,536 pairs, 64 draws | 3/0/61 | 3/61 | 62,492.40 / 1,582,256 | 93,602.30 / 1,616,968 | 95,996.50 / 15,249,536 | short |
| wide, 65,536 pairs, 128 draws | 5/0/123 | 5/123 | 126,155.80 / 1,590,960 | 158,880.80 / 1,659,464 | 210,988.50 / 15,292,032 | wide |

For samples of 4,096 pairs or more, the test tries conversion only for budgets of at least 128 draws.
At 4,096 pairs and 64 draws, the trial allocated 1.71 MB against 0.12 MB for the original. At 65,536 pairs
it allocated 28.6 MB against 1.59 MB. At 128 draws the trial saved time on both uniform samples despite that cost.
These cutoffs are a tradeoff between time and memory. They cannot identify the fastest method for every sample.

For the wide input at 64 draws, skipping conversion kept allocations near 1.62 MB. Forcing the check used
15.25 MB. Before the check stopped at the first sample it used 23.54 MB on the same input. At 128 draws the
test still pays to convert the first sample before it finds that the counts are too large.

Across these 50 inputs, the public method skipped conversion on 13 short runs. Of the 37 inputs it checked, 33
used 128-bit sums and four needed the original exact calculation. Those four accounted for 2,246 of the
14,273 orders in the checked inputs. These frequencies describe the chosen examples.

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

The timer covers the coefficient, setup, shuffles or enumeration and counting. It excludes startup, input generation,
correctness checks and warmup. Each method warms up for at least 150 ms, doubling the batch size when a batch takes
less than 30 ms. Nine rounds rotate which method goes first. The comparison divides the median time and median bytes
allocated on the calling thread by the calls per batch.

Other jobs were using the machine. At 4,096 pairs, both exact methods took longer at 64 draws than at 128
in this run. In a separate run the order reversed. Treat the times as estimates on this processor and runtime.
The cutoffs affect the cost of the test. Both methods compare every order exactly.

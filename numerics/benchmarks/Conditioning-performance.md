# Gaussian conditioning and weighted level fits

A weighted fit of a changing level runs the [local level filter](../src/Axiotypic.Statistics.Forecasting/LocalLevelForecaster.cs)
once for each setting that it tries. Each reading after the first then calls the shared
[Gaussian conditioning](../src/Axiotypic.Numerics/Conditioning/GaussianConditioning.cs) once. These measurements show
what one call costs, how much of a fit it accounts for, and what a run with many settings needs. They are a baseline
for commit `bd21ecf`. Conditioning has changed since then, and the section on
[the public types](#after-the-types-became-public) says which figures moved.

- A call with one state took 4.2 µs and allocated 3,628 bytes. No stage accounts for most of it. The covariance and the
  residual with the mean took a little over a quarter each, and the log density 16%.
- Conditioning took 55% of a weighted fit of 60 months and the code around it 45%. If conditioning took no time at all,
  this fit would be at most 2.2 times as fast.
- 10,000 settings over 60 months made 605,163 calls. They took 4.7 s and allocated 3.70 GB in total. The process
  held at most about 180 MiB, and that depends on the garbage collector's settings.
- The digits of exact sums, held in `BigInteger`, made up 88% of the allocated bytes.

## Read the tables

Each time is a median with the range in parentheses. The machine is a shared virtual machine, and the ranges are often
15% to 25% of the median. Do not read a smaller difference between two rows as real. Allocations repeat almost exactly.
KB is 1,024 bytes, MB and GB are powers of ten, and MiB is 1,048,576 bytes.

A **full update** returns the residual, the mean, the covariance and the log density. A **covariance-only update** needs
no reading and stops after the covariance.

## Sequences of updates

Each call runs one update per observed month, starting from the covariance that the last one returned. The variance of
every state grows by 0.3 a month. With gaps, every fifth month has no reading, starting with the first. The scalar case
has the inputs of [#958](https://github.com/axiotypic/axiotypic-dotnet/pull/958). Month `i` counts from zero and has the
reading `100 + cos(0.45 i) + 0.16 i`, with measurement variance 1. The first state has mean 100. With one state its
variance is 1. With more, the prior covariance is the identity plus 0.5 in every entry, and each reading measures the
first state plus the last. All readings are scalars, so these cases do not cover blocks of several readings.

The ranges here cover up to 15 iterations from three processes. BenchmarkDotNet leaves out outliers.

| States | Months | Full, µs | Covariance only, µs | Full, KB | Covariance only, KB |
| ---: | --- | ---: | ---: | ---: | ---: |
| 1 | 24 | 98 (89 to 109) | 52 (44 to 54) | 84.8 | 45.8 |
| 1 | 24, with gaps | 84 (69 to 85) | 41 (35 to 43) | 68.1 | 36.8 |
| 1 | 60 | 256 (214 to 267) | 131 (109 to 134) | 212.7 | 114.9 |
| 1 | 60, with gaps | 187 (168 to 211) | 104 (84 to 108) | 170.0 | 91.5 |
| 1 | 120 | 504 (421 to 526) | 260 (218 to 268) | 424.2 | 229.2 |
| 1 | 120, with gaps | 372 (329 to 417) | 204 (172 to 216) | 337.6 | 181.4 |
| 1 | 240 | 1,035 (839 to 1,049) | 499 (423 to 530) | 846.6 | 458.0 |
| 1 | 240, with gaps | 668 (655 to 836) | 402 (379 to 421) | 672.8 | 361.2 |
| 2 | 24 | 187 (182 to 200) | 155 (127 to 160) | 191.6 | 136.1 |
| 2 | 24, with gaps | 177 (148 to 187) | 111 (102 to 120) | 153.2 | 108.8 |
| 2 | 60 | 572 (479 to 578) | 321 (315 to 357) | 476.2 | 337.9 |
| 2 | 60, with gaps | 395 (369 to 479) | 311 (278 to 316) | 382.9 | 271.5 |
| 2 | 120 | 940 (913 to 1,280) | 661 (615 to 786) | 949.8 | 673.5 |
| 2 | 120, with gaps | 755 (737 to 955) | 554 (499 to 647) | 761.9 | 539.6 |
| 2 | 240 | 2,244 (1,846 to 2,335) | 1,414 (1,292 to 1,723) | 1,897.5 | 1,342.2 |
| 2 | 240, with gaps | 1,779 (1,484 to 1,988) | 1,169 (1,037 to 1,346) | 1,520.1 | 1,074.9 |
| 4 | 24 | 644 (541 to 664) | 529 (435 to 568) | 510.3 | 431.8 |
| 4 | 24, with gaps | 431 (415 to 512) | 373 (345 to 438) | 405.8 | 342.9 |
| 4 | 60 | 1,570 (1,280 to 1,745) | 1,326 (1,072 to 1,351) | 1,285.3 | 1,086.8 |
| 4 | 60, with gaps | 1,057 (1,039 to 1,425) | 1,077 (1,062 to 1,097) | 1,029.0 | 869.1 |
| 4 | 120 | 3,106 (2,562 to 3,212) | 2,607 (2,110 to 2,651) | 2,608.9 | 2,206.6 |
| 4 | 120, with gaps | 2,533 (2,028 to 2,772) | 1,721 (1,646 to 2,120) | 2,081.8 | 1,759.3 |
| 4 | 240 | 5,053 (4,930 to 5,883) | 5,110 (4,265 to 5,899) | 5,379.8 | 4,554.0 |
| 4 | 240, with gaps | 4,175 (4,017 to 4,887) | 3,855 (3,391 to 4,252) | 4,276.0 | 3,617.8 |
| 12 | 24 | 4,808 (3,989 to 5,099) | 4,709 (3,820 to 4,787) | 3,639.9 | 3,469.4 |
| 12 | 24, with gaps | 3,713 (3,352 to 3,930) | 3,693 (3,474 to 3,868) | 2,882.1 | 2,745.6 |
| 12 | 60 | 10,987 (9,991 to 12,243) | 11,652 (9,551 to 14,856) | 9,347.6 | 8,908.5 |
| 12 | 60, with gaps | 10,019 (8,449 to 10,675) | 7,874 (7,523 to 10,406) | 7,449.7 | 7,096.3 |
| 12 | 120 | 19,764 (19,171 to 23,991) | 22,825 (19,291 to 25,510) | 19,484.5 | 18,577.6 |
| 12 | 120, with gaps | 18,402 (15,544 to 19,360) | 17,790 (14,544 to 18,269) | 15,444.5 | 14,721.2 |
| 12 | 240 | 42,618 (39,258 to 48,417) | 40,817 (37,312 to 44,162) | 42,094.5 | 40,186.9 |
| 12 | 240, with gaps | 32,972 (31,097 to 40,766) | 31,407 (29,558 to 36,346) | 33,093.2 | 31,582.5 |

With 12 states the full update and the covariance alone cost about the same, and the difference is within the noise.

## Stages of one update

These cases use the 60 predictions of the sequence without gaps. Each stage overwrites the numbers of the one before
it, so the study runs the library's methods up to each stage and subtracts. The log density is timed on its own with
prepared factors. "Residual and mean" is what remains of a full update after the covariance and the log density. It
includes checking the mean and the reading, and creating the result. The ranges cover the medians of five processes.
A negative time means that the stage is too short to resolve.

| Stage, µs per update | 1 state | 2 states | 4 states | 12 states |
| --- | ---: | ---: | ---: | ---: |
| Full update | 4.19 (3.56 to 4.25) | 8.78 (8.08 to 9.53) | 23.41 (23.16 to 27.82) | 195.9 (179.2 to 223.9) |
| Covariance-only update | 2.28 (1.90 to 2.35) | 6.22 (5.53 to 6.67) | 19.82 (19.43 to 23.21) | 206.6 (169.3 to 213.0) |
| Validate the inputs | 0.17 (0.14 to 0.17) | 0.40 (0.37 to 0.42) | 1.31 (1.28 to 1.59) | 11.4 (9.2 to 11.5) |
| Form the innovation | 0.42 (0.37 to 0.45) | 0.97 (0.87 to 1.00) | 1.41 (1.38 to 1.67) | 4.9 (4.2 to 5.0) |
| Factor the innovation | 0.50 (0.47 to 0.54) | 0.49 (0.42 to 0.54) | 0.51 (0.43 to 0.56) | 0.4 (-1.4 to 0.6) |
| Solve for the gain | 0.00 (-0.02 to 0.03) | 0.02 (-0.06 to 0.05) | 0.01 (-0.05 to 0.04) | 0.0 (-0.0 to 1.1) |
| Covariance | 1.06 (1.01 to 1.17) | 4.17 (4.03 to 4.38) | 15.12 (15.01 to 18.14) | 157.9 (148.9 to 184.4) |
| Check the covariance | 0.09 (-0.02 to 0.18) | 0.27 (-0.15 to 0.34) | 1.39 (1.19 to 1.52) | 9.3 (8.8 to 13.0) |
| Residual and mean | 1.21 (1.05 to 1.24) | 2.00 (1.90 to 2.19) | 3.20 (2.94 to 3.99) | 9.5 (-13.7 to 19.5) |
| Log density | 0.68 (0.60 to 0.69) | 0.66 (0.63 to 0.72) | 0.61 (0.59 to 0.73) | 0.7 (0.6 to 0.7) |

With 12 states only the covariance, the validation and the check of the covariance are clear of the noise. The
covariance took 82% of that update.

| Stage, bytes per update | 1 state | 2 states | 4 states | 12 states |
| --- | ---: | ---: | ---: | ---: |
| Full update | 3,628 | 8,125 | 21,932 | 159,510 |
| Covariance-only update | 1,959 | 5,765 | 18,545 | 152,016 |
| Validate the inputs | 0 | 152 | 360 | 2,472 |
| Form the innovation | 535 | 1,073 | 1,681 | 4,113 |
| Factor the innovation | 355 | 343 | 343 | 343 |
| Solve for the gain | 0 | 0 | 0 | 0 |
| Covariance | 1,068 | 4,044 | 15,800 | 142,615 |
| Check the covariance | 0 | 152 | 360 | 2,472 |
| Residual and mean | 1,071 | 1,749 | 2,776 | 6,883 |
| Log density | 598 | 611 | 611 | 611 |

A solve for the gain costs nothing here because a single reading gives a factor of one number.

## Conditioning and its caller

The fixed-variance fit uses the scalar inputs above. "Conditioning" repeats the same calls with recorded inputs. "Caller"
is the rest of the fit. That is mainly the exact mean, the changes of units and the likelihood sum.

| Months | Complete, µs | Conditioning, µs | Caller, µs | Caller share | Allocated, bytes | Caller, bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 24 | 152 (128 to 163) | 91 (78 to 98) | 62 (51 to 66) | 40% | 130,216 | 51,904 |
| 24, with gaps | 128 (125 to 130) | 76 (61 to 77) | 52 (51 to 64) | 40% | 105,096 | 42,168 |
| 60 | 392 (320 to 399) | 236 (195 to 243) | 154 (125 to 158) | 39% | 327,936 | 131,288 |
| 60, with gaps | 318 (282 to 322) | 188 (163 to 190) | 130 (119 to 141) | 41% | 262,904 | 106,336 |
| 120 | 778 (638 to 792) | 469 (379 to 477) | 316 (259 to 324) | 41% | 656,160 | 263,672 |
| 120, with gaps | 609 (533 to 633) | 359 (320 to 376) | 254 (213 to 259) | 41% | 523,784 | 212,496 |
| 240 | 1570 (1326 to 1616) | 944 (792 to 953) | 628 (534 to 664) | 40% | 1,312,752 | 528,744 |
| 240, with gaps | 1256 (1109 to 1298) | 752 (721 to 789) | 504 (364 to 515) | 40% | 1,044,944 | 424,408 |

The 60-month fit allocates 327,936 bytes and the 60 updates of the first table 217,688 bytes, plus 96 bytes to copy
their inputs. #958 reported the same two counts on another machine. The calls inside the fit allocate less, 196,648
bytes, because the filter passes a mean of zero and a rounded residual.

## A complete weighted fit

`LocalLevelWeighting.Fit` runs 257 passes to choose its settings, then rounds of 128, 256 and 512 until two in a row
agree. Every case here stopped after 512, so it made 1,153 passes. These histories are those of
[LocalLevelWeightingTests](../test/Axiotypic.Statistics.Forecasting.Tests/LocalLevelWeightingTests.cs), which have
independent references. The caller's share now includes the scale statistics, the weights and the intervals of the
mixture. It leaves out the best single setting, which the library computes only on request.

| Months | Complete, ms | Conditioning, ms | Caller, ms | Caller share | Allocated, MB | Caller, MB |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 24 | 191 (175 to 200) | 91 (86 to 108) | 92 (83 to 103) | 48% | 166 | 73 |
| 24, with gaps | 160 (130 to 171) | 83 (69 to 86) | 82 (61 to 85) | 50% | 131 | 58 |
| 60 | 446 (406 to 483) | 251 (223 to 276) | 197 (183 to 224) | 45% | 415 | 179 |
| 60, with gaps | 381 (330 to 397) | 198 (184 to 220) | 164 (146 to 206) | 44% | 335 | 146 |
| 120 | 854 (819 to 959) | 497 (459 to 540) | 360 (297 to 462) | 44% | 822 | 349 |
| 120, with gaps | 698 (645 to 787) | 401 (359 to 445) | 300 (286 to 346) | 43% | 673 | 291 |
| 240 | 1711 (1595 to 1750) | 968 (939 to 1052) | 729 (656 to 770) | 43% | 1,643 | 689 |
| 240, with gaps | 1396 (1346 to 1525) | 794 (749 to 850) | 648 (573 to 681) | 44% | 1,352 | 579 |

| Months | Calls per series | Calls with the variances of an earlier call in the same pass |
| --- | ---: | ---: |
| 24 | 26,519 | 9.4% |
| 24, with gaps | 20,754 | 4.8% |
| 60 | 68,027 | 28.4% |
| 60, with gaps | 54,191 | 19.1% |
| 120 | 137,207 | 58.5% |
| 120, with gaps | 109,535 | 51.8% |
| 240 | 275,567 | 72.3% |
| 240, with gaps | 220,223 | 66.4% |

The variances repeat when a pass has settled to a steady state. The comparison needs every bit to match.

## 60 months with 10,000 settings

The library stops at 4,096 settings, so the study calls its private method for one round with 10,000. The work includes
the 257 passes that choose the settings and the summary of the mixture. Each of five processes ran it twice. The first
run includes compiling the code. Both use one thread.

| Case | Calls | First run, s | Second run, s | Allocated, GB | Collections of generation 0 | Pauses, ms | Peak memory, MiB |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 60 months | 605,163 | 4.66 (4.50 to 4.94) | 4.52 (4.19 to 4.59) | 3.70 | 27 | 9.9 (9.8 to 10.0) | 178.5 (178.4 to 178.5) |
| 60, with gaps | 482,079 | 4.14 (4.07 to 4.49) | 3.38 (3.20 to 3.79) | 2.98 | 21 | 7.1 (7.0 to 7.4) | 178.4 (178.4 to 178.7) |

Collections, pauses and peak memory are for the first run. The second run also had one collection of generation 1. The
process held 27 MiB before the work. Peak memory is the largest working set.

The collector sets its budget for new objects from the processor's cache, which is large here. With
`DOTNET_GCgen0size=400000`, a budget of 4 MiB, one process gave a peak of 53 MiB with 884 collections and 93 ms of
pauses, and took 4.5 s. A smaller cache should therefore give a lower peak and more collections. The results that the
mixture keeps are a small part of either peak.

| Allocated type | Share of sampled bytes |
| --- | ---: |
| Digits of `BigInteger` (`UIntPtr[]`) | 87.7% |
| `ExactProductSum[]` and arrays of them | 6.1% |
| `Double[]`, including matrices | 2.1% |
| Results and factors | 2.8% |
| Other | 1.3% |

The runtime samples about one object in every 100 KB, which gave 34,921 samples. The digits include those of the caller.

## After the types became public

[#1258](https://github.com/axiotypic/axiotypic-dotnet/pull/1258) made conditioning public after these measurements. It
changed the result types and the checks of the inputs, and left the arithmetic alone. The benchmarks now call the public
methods. They pass the same checks with the same limits.

To see whether the figures still hold, the study ran in turn with the library of `bd21ecf` and that of `108ade2`, which
is #1258, on the same machine. This was a short comparison and did not repeat every table.

- **Allocations.** A full update allocates 8 bytes more with 1, 2, 4 or 12 states. A covariance-only update allocates 56
  bytes more, because it now returns an object. For one state the totals are 3,636 and 2,015 bytes, up 0.2% and 2.9%.
  The weighted fit of 60 months allocates 416 MB in total, up 0.13%. The total for 10,000 settings still rounds to
  3.70 GB. In the table of bytes by stage, "Residual and mean" falls by 48 because a covariance-only update now
  creates a result too.
- **Times.** No change stood out from the noise. Each kind of case has one ratio of new to old time for each pair of
  processes, averaged over its cases. The means of those ratios ran from 0.99 to 1.09, and single pairs from 0.96 to
  1.18. The log density, whose code did not change, ran from 0.95 to 1.07. There were two or four pairs of each kind, so
  this cannot rule out a slowdown of a few percent.
- **Calls, collections and peak memory.** These did not change, apart from less than 1 MiB of peak memory.

Use the code from after the change as the baseline for the next one, and measure it again on the same machine.

## Limits on what a change can save

These limits come from the tables above for the weighted fit of 60 months without gaps. They are arithmetic, not
measurements of a change.

- **Reuse storage.** Arrays, matrices and results are about 12% of the bytes. Reusing all of them would leave the
  digits, which `BigInteger` allocates for each result.
- **Reuse factors when the variances match.** This saves at most the covariance-only cost, 54% of a call, for 28.4% of
  the calls. That is about 15% of the conditioning and 8% of the fit. For 240 months it is about 22% of the fit.
- **A shorter path for one state and one reading.** This applies to every call of this model, and it can avoid the
  digits as well as the arrays. It can save at most the 55% of the fit that conditioning takes. It does not help a
  model with several states, where the covariance takes most of the time.

## Startup

Fifteen fresh processes ran each case in turn. The whole process includes starting and stopping the runtime. The first
call includes compiling the methods that it needs.

| Case | Whole process, ms | First call, ms |
| --- | ---: | ---: |
| No fit | 27 (22 to 31) | |
| One fixed-variance fit, 60 months | 48 (39 to 59) | 21.4 (17.0 to 22.9) |
| One weighted fit, 60 months | 911 (848 to 1,010) | 882 (820 to 978) |

A first weighted fit takes about twice as long as a repeated one.

## Accuracy

Every benchmark and every part of the study except `reuse` checks its results before it reports a time. A wrong result
stops the run. These limits were set before the first run.

| Check | Limit |
| --- | --- |
| Two hand calculations from the conditioning tests, one with two correlated readings | 1e-12 absolute |
| The worked example, with total 36 and variance 14.5 | Exact |
| All 32 sequences against a textbook filter | 1e-9 absolute |
| The covariance alone against the full update, and the timed stages against both | Every bit |
| The terminal level at 60 months that #958 reported, `109.68170130441456` | 1e-12 absolute |
| Recorded calls against the likelihood and the variance of the fit | 1e-10 and 1e-12 absolute |
| Weighted fits of 24, 120 and 240 months against independent integration | [The agreed limits](../../docs/forecasting-plan.md#average-over-settings) |
| 10,000 settings against the library's own fit | The limits for one doubling |
| 20 of the 10,000 settings against a Cholesky solution on differences | 1e-10 |

The Nile limits have [their own command](../test/Axiotypic.Statistics.Forecasting.Tests/ReferenceValues/README.md#check-the-nile-likelihood),
which needs uv. This study adds no test, so it adds no limit on time to one.

## Reproduce

Run from the repository root with nothing else running. The first command only checks the results.

```shell
dotnet run --file numerics/benchmarks/Conditioning/Run.cs -c Release -- check
dotnet run --file numerics/benchmarks/Conditioning/Run.cs -c Release -- startup
dotnet run --file numerics/benchmarks/Conditioning/Run.cs -c Release -- repeated
dotnet run --file numerics/benchmarks/Conditioning/Run.cs -c Release -- weighted
dotnet run --file numerics/benchmarks/Conditioning/Run.cs -c Release -- settings
dotnet run --file numerics/benchmarks/Conditioning/Run.cs -c Release -- reuse
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*GaussianConditioning*" --launchCount 3 --warmupCount 5 --iterationCount 5 --iterationTime 100
```

- **Sequences.** [GaussianConditioningBenchmarks](Axiotypic.Numerics.Benchmarks/GaussianConditioningBenchmarks.cs) uses
  BenchmarkDotNet with three processes per case, five warm-up iterations and five timed iterations of 100 ms.
- **`repeated` and `weighted`.** Five processes run one at a time. Each warms up a group of related cases for at least
  1.5 s, then times them in turn and moves the first to the end after each round. `repeated` times nine batches of at
  least 30 ms, and `weighted` times five single fits. Each process gives a median, and the tables show the median and
  the range of those.
- **Source.** The study compiles the library's own files. This gives it the private stages without a change to the
  library. The [steps between the stages](Conditioning/Stages.cs) repeat those of the library, so update them if the
  library's change.

The measurements ran at commit `bd21ecf` on 29 December 2026 with the Release JIT and the default tiering, dynamic PGO
and ReadyToRun settings. The garbage collector was the workstation one. The machine was a shared 4-core Intel Xeon
virtual machine at 2.10 GHz with 16 GB of memory, 512-bit vectors and a reported L3 cache of 260 MiB. It ran Ubuntu
24.04 x64, SDK 11.0.101, .NET 11.0.1 and BenchmarkDotNet 0.16.0-preview.2.

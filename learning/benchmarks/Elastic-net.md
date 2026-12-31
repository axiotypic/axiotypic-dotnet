# Lasso and elastic net

In a simulation with many overlapping features, the lasso predicted new rows better than ridge in all 20 data sets. The
median error fell from 1.617 to 1.295, and the best possible error was 1.002. In 24 timed cases, a fit took from 2 to
176 ms and allocated at most 1.25 times the size of the features.

[ElasticNetStudy.cs](ElasticNetStudy.cs) makes both comparisons.

## Held-out error

Each data set has 100 training rows, 5,000 test rows and 200 features in blocks of five. Features in one block have a
correlation of 0.9. One feature in each of the first ten blocks has a slope of 1 or −1, and the other 190 have none. The
errors have a standard deviation of 1.

Five folds of the training rows choose the penalty from the same 12 values for every plan, from 0.01 to 3,000. Each fold
learns its own scales. The last plan also chooses the ratio. The table gives medians over the 20 data sets.

| Plan | Test RMSE | Slopes that are not zero | Better than ridge |
| --- | ---: | ---: | ---: |
| Training mean | 3.335 | 0 | 0 of 20 |
| Ridge | 1.617 | 200 | |
| Elastic net with a ratio of 0.5 | 1.383 | 65 | 20 of 20 |
| Lasso | 1.295 | 36 | 20 of 20 |
| Elastic net with a ratio of 0.5 or 1 | 1.295 | 36 | 20 of 20 |
| True slopes | 1.002 | 10 | 20 of 20 |

We agreed the limits before the model existed: a median of at most 1.31, a lower error than ridge in at least 18 of the
data sets, and fewer slopes. The search over both ratios was the plan to judge, and it meets them. It chose the lasso in
19 of the 20 data sets. A fixed ratio of 0.5 would have missed the first limit.

This example suits the lasso, because few features matter and each matters a lot. It does not show that the lasso is
better in general. The slopes that are not zero do not identify the ten features either. The lasso kept 31 to 62
features, and in two data sets it left out one of the ten.

## Time and memory

The features have the same blocks, and four of them have a slope. The penalty is a share of the smallest one at which the
lasso sets every slope to zero. The elastic net has a ratio of 0.5. Every fit uses one worker and the default tolerance
of 10⁻⁶. Ridge has no tolerance and also keeps what it needs for exact predictions, so it does more work. We left it out
of the two wide cases.

| Rows × features | Model | Share | Iterations | Not zero | Median (ms) | Allocated (MiB) | Peak (MiB) | Features (MiB) |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 100 × 200 | Lasso | 0.1 | 78 | 12 | 2 | 0.17 | 0.9 | 0.15 |
| 100 × 200 | Lasso | 0.01 | 431 | 67 | 5 | 0.17 | 3.6 | 0.15 |
| 100 × 200 | Elastic net | 0.1 | 67 | 47 | 4 | 0.17 | 0.9 | 0.15 |
| 100 × 200 | Elastic net | 0.01 | 322 | 106 | 7 | 0.17 | 3.7 | 0.15 |
| 100 × 200 | Ridge | | | 200 | 33 | 3.11 | 3.8 | 0.15 |
| 1,000 × 50 | Lasso | 0.1 | 47 | 8 | 5 | 0.28 | 1.0 | 0.38 |
| 1,000 × 50 | Lasso | 0.01 | 92 | 25 | 6 | 0.28 | 1.0 | 0.38 |
| 1,000 × 50 | Elastic net | 0.1 | 35 | 18 | 6 | 0.28 | 1.0 | 0.38 |
| 1,000 × 50 | Elastic net | 0.01 | 74 | 36 | 6 | 0.28 | 1.0 | 0.38 |
| 1,000 × 50 | Ridge | | | 50 | 13 | 1.63 | 1.9 | 0.38 |
| 2,000 × 500 | Lasso | 0.1 | 52 | 7 | 80 | 2.23 | 9.2 | 7.63 |
| 2,000 × 500 | Lasso | 0.01 | 114 | 131 | 83 | 2.23 | 9.3 | 7.63 |
| 2,000 × 500 | Elastic net | 0.1 | 49 | 31 | 72 | 2.23 | 9.4 | 7.63 |
| 2,000 × 500 | Elastic net | 0.01 | 101 | 269 | 105 | 2.23 | 9.3 | 7.63 |
| 2,000 × 500 | Ridge | | | 500 | 1,454 | 41.43 | 34.1 | 7.63 |
| 100,000 × 20 | Lasso | 0.1 | 4 | 4 | 39 | 1.02 | 2.0 | 15.26 |
| 100,000 × 20 | Lasso | 0.01 | 34 | 6 | 48 | 1.02 | 2.0 | 15.26 |
| 100,000 × 20 | Elastic net | 0.1 | 25 | 20 | 41 | 1.02 | 1.9 | 15.26 |
| 100,000 × 20 | Elastic net | 0.01 | 37 | 17 | 47 | 1.02 | 2.0 | 15.26 |
| 100,000 × 20 | Ridge | | | 20 | 327 | 74.85 | 52.8 | 15.26 |
| 500 × 4,000 | Lasso | 0.1 | 83 | 20 | 63 | 15.61 | 17.2 | 15.26 |
| 500 × 4,000 | Lasso | 0.01 | 727 | 407 | 123 | 15.61 | 19.7 | 15.26 |
| 500 × 4,000 | Elastic net | 0.1 | 64 | 161 | 93 | 15.61 | 17.6 | 15.26 |
| 500 × 4,000 | Elastic net | 0.01 | 558 | 516 | 176 | 15.61 | 20.3 | 15.26 |
| 50 × 20,000 | Lasso | 0.1 | 402 | 42 | 23 | 9.31 | 12.8 | 7.63 |
| 50 × 20,000 | Lasso | 0.01 | 2,410 | 49 | 38 | 9.31 | 13.4 | 7.63 |
| 50 × 20,000 | Elastic net | 0.1 | 271 | 102 | 35 | 9.31 | 12.8 | 7.63 |
| 50 × 20,000 | Elastic net | 0.01 | 1,039 | 108 | 46 | 9.31 | 13.9 | 7.63 |

- **Allocated** counts every byte that the fit allocates. We agreed a limit of 1.25 times the size of the features plus
  1 MiB. With few rows, the vectors with one number per feature matter more. They add about 90 bytes per feature, so a
  fit with fewer than 44 rows and tens of thousands of features can exceed that limit.
- **Peak** is how much the memory of the process grew during its first fit. It includes the runtime and code that the
  runtime compiled during the fit, so it is larger than the allocated bytes in the small cases.
- **Iterations** rise as the penalty falls or the features overlap more. Compare times across shapes with care, because
  one iteration updates only the slopes that are not zero.

The times come from one run on 30 December 2026, on a shared virtual machine (four cores of an Intel Xeon at 2.1 GHz,
Linux, .NET SDK 11.0.101). Each is the median of at least five fits in one process. Between two earlier runs of the same
code, some medians differed by more than a factor of two. The iterations did not change, and the allocated bytes changed
by at most 0.01 MiB.

## Repeat the study

Run these from the root of the repository. Each takes about a minute. The second one needs Linux, because it resets the
peak memory of the process before the fit.

```shell
dotnet run --file learning/benchmarks/ElasticNetStudy.cs -c Release --
dotnet run --file learning/benchmarks/ElasticNetStudy.cs -c Release -- cost
```

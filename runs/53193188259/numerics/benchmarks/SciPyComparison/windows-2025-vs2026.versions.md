### 44f0b1ee458c and 18b8861149b5

AMD EPYC 7763 64-Core Processor, 4 processors, Microsoft Windows 10.0.26100, X64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Case | Time on one thread | Time on all threads |
| --- | --- | --- |
| bootstrap, 100 observations | 0.80 (0.73 to 1.01) | 1.00 (0.98 to 1.59) *unclear* |
| bootstrap, 1,000 observations | 1.00 (0.99 to 1.01) | 1.67 (1.01 to 1.72) *unclear* |
| fourier, 1,024 values | 1.00 (1.00 to 1.01) |  |
| fourier, 100,000 values | 1.01 (1.01 to 1.03) |  |
| l-bfgs-b, 10 coordinates | 1.00 (0.99 to 1.07) |  |
| l-bfgs-b, 1,000 coordinates | 1.00 (1.00 to 1.00) |  |
| least-squares, 5 columns | 0.99 (0.99 to 1.00) |  |
| least-squares, 100 columns | 1.00 (0.97 to 1.04) |  |
| rk45, 2 equations | 0.99 (0.96 to 1.08) |  |
| rk45, 200 equations | 1.00 (0.97 to 1.03) |  |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

No slowdown beyond the limit in any case.

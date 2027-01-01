### 44f0b1ee458c and 18b8861149b5

AMD EPYC 7763 64-Core Processor, 4 processors, Ubuntu 26.04.1 LTS, X64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 1.18 (1.15 to 1.20), then 1.17 (1.16 to 1.19) **slower** | 1.10 (1.07 to 1.12) *unclear* | 1.00 (1.00 to 1.00) |
| radon | 0.87 (0.86 to 0.90) faster | 0.87 (0.86 to 0.90) faster | 0.94 (0.88 to 1.15) *unclear* |
| logistic | 1.00 (1.00 to 1.00) | 1.00 (1.00 to 1.07) | 1.00 (1.00 to 1.00) |
| items | 0.90 (0.89 to 0.91) faster | 0.90 (0.88 to 0.91) | 0.98 (0.72 to 1.72) *unclear* |
| visits | 0.95 (0.94 to 0.97) | 0.95 (0.92 to 0.97) | 1.08 (0.82 to 2.52) *unclear* |
| growth | 0.37 (0.37 to 0.39) faster | 0.38 (0.37 to 0.41) faster | 0.89 (0.72 to 1.10) *unclear* |
| curve | 1.15 (1.15 to 1.16), then 1.15 (1.15 to 1.16) **slower** | 1.12 (1.10 to 1.14) *unclear* | 1.00 (1.00 to 1.00) |
| volatility | 0.98 (0.97 to 0.98) | 0.96 (0.92 to 1.01) | 1.00 (0.84 to 1.32) *unclear* |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

Slower both times: schools (time per gradient), curve (time per gradient).


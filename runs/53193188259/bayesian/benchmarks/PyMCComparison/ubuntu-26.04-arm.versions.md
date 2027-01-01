### 44f0b1ee458c and 18b8861149b5

Neoverse-V3, 4 processors, Ubuntu 26.04.1 LTS, Arm64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 1.20 (1.20 to 1.20), then 1.20 (1.20 to 1.20) **slower** | 1.16 (1.11 to 1.20), then 1.16 (1.16 to 1.17) **slower** | 1.00 (1.00 to 1.00) |
| radon | 0.81 (0.81 to 0.81) faster | 0.84 (0.82 to 0.85) faster | 0.99 (0.86 to 1.18) *unclear* |
| logistic | 1.00 (0.99 to 1.00) | 1.00 (1.00 to 1.01) | 1.00 (1.00 to 1.00) |
| items | 0.90 (0.90 to 0.90) faster | 0.90 (0.86 to 0.92) | 0.98 (0.72 to 1.72) *unclear* |
| visits | 0.98 (0.98 to 0.98) | 0.99 (0.93 to 1.06) | 0.87 (0.63 to 1.26) *unclear* |
| growth | 0.68 (0.68 to 0.68) faster | 0.66 (0.60 to 0.68) faster | 1.00 (0.85 to 1.17) *unclear* |
| curve | 1.05 (1.05 to 1.05) | 1.07 (1.07 to 1.08) | 1.00 (1.00 to 1.00) |
| volatility | 0.99 (0.99 to 1.01) | 0.94 (0.91 to 1.09) | 1.00 (0.84 to 1.32) *unclear* |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

Slower both times: schools (time per gradient), schools (time per step).


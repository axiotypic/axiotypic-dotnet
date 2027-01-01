### 44f0b1ee458c and 18b8861149b5

Cobalt 100, 4 processors, Microsoft Windows 10.0.26200, Arm64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 1.17 (1.17 to 1.17), then 1.17 (1.16 to 1.17) **slower** | 1.13 (1.07 to 1.23) *unclear* | 1.00 (1.00 to 1.00) |
| radon | 0.86 (0.86 to 0.86) faster | 0.87 (0.86 to 0.90) faster | 1.05 (0.91 to 1.13) *unclear* |
| logistic | 1.00 (0.99 to 1.01) | 1.01 (0.99 to 1.02) | 1.00 (1.00 to 1.00) |
| items | 0.91 (0.91 to 0.91) | 0.90 (0.90 to 0.94) | 1.06 (0.89 to 1.22) *unclear* |
| visits | 0.99 (0.98 to 0.99) | 0.99 (0.94 to 1.02) | 0.89 (0.58 to 2.00) *unclear* |
| growth | 0.70 (0.70 to 0.70) faster | 0.65 (0.62 to 0.72) faster | 1.02 (0.82 to 1.20) *unclear* |
| curve | 1.08 (1.07 to 1.08) | 1.12 (1.09 to 1.13) *unclear* | 1.00 (1.00 to 1.00) |
| volatility | 0.99 (0.99 to 1.00) | 0.94 (0.91 to 1.00) | 0.99 (0.60 to 1.50) *unclear* |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

Slower both times: schools (time per gradient).


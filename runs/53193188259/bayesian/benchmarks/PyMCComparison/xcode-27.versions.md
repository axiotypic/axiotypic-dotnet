### 44f0b1ee458c and 18b8861149b5

Apple M1 (Virtual), 3 processors, macOS 27.0.1, Arm64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 1.16 (1.16 to 1.17), then 1.17 (1.13 to 1.18) **slower** | 1.09 (0.51 to 1.31) *unclear* | 1.00 (1.00 to 1.00) |
| radon | 0.88 (0.86 to 0.89) faster | 0.94 (0.79 to 1.01) | 1.03 (0.87 to 1.12) *unclear* |
| logistic | 1.00 (0.97 to 1.01) | 1.05 (0.89 to 1.12) *unclear* | 1.00 (1.00 to 1.00) |
| items | 0.87 (0.86 to 0.87) faster | 0.91 (0.85 to 0.95) | 1.00 (0.86 to 1.19) *unclear* |
| visits | 0.98 (0.97 to 0.99) | 0.99 (0.88 to 1.18) *unclear* | 1.00 (0.80 to 1.63) *unclear* |
| growth | 0.47 (0.46 to 0.48) faster | 0.44 (0.39 to 0.51) faster | 0.88 (0.51 to 0.99) |
| curve | 1.04 (1.03 to 1.05) | 1.08 (0.93 to 1.14) *unclear* | 1.00 (1.00 to 1.00) |
| volatility | 0.96 (0.95 to 1.00) | 1.01 (0.90 to 1.09) | 0.80 (0.73 to 1.13) *unclear* |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

Slower both times: schools (time per gradient).


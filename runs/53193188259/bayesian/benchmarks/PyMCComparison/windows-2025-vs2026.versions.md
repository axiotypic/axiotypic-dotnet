### 44f0b1ee458c and 18b8861149b5

INTEL(R) XEON(R) PLATINUM 8573C, 4 processors, Microsoft Windows 10.0.26100, X64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 1.20 (1.19 to 1.27), then 1.21 (1.19 to 1.26) **slower** | 1.16 (1.09 to 1.20) *unclear* | 1.00 (1.00 to 1.00) |
| radon | 0.88 (0.86 to 0.91) | 0.89 (0.88 to 0.92) | 0.90 (0.78 to 1.01) |
| logistic | 0.99 (0.99 to 1.01) | 1.00 (0.99 to 1.00) | 1.00 (1.00 to 1.00) |
| items | 0.89 (0.88 to 0.89) faster | 0.90 (0.90 to 0.93) | 1.01 (0.85 to 2.04) *unclear* |
| visits | 0.99 (0.96 to 1.00) | 0.98 (0.94 to 1.00) | 1.04 (0.95 to 1.60) *unclear* |
| growth | 0.38 (0.38 to 0.39) faster | 0.38 (0.35 to 0.41) faster | 1.11 (0.71 to 1.26) *unclear* |
| curve | 1.06 (1.06 to 1.07) | 1.16 (1.14 to 1.17), then 1.19 (1.15 to 1.21) **slower** | 1.00 (1.00 to 1.00) |
| volatility | 0.98 (0.97 to 0.99) | 1.02 (0.97 to 1.08) | 1.14 (0.77 to 1.26) *unclear* |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

Slower both times: schools (time per gradient), curve (time per step).


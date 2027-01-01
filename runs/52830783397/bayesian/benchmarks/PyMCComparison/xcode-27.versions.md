### 758068389917 and 49954241cdfc

Apple M1 (Virtual), 3 processors, macOS 27.0.1, Arm64, .NET 11.0.1. 9 pairs of processes for each model.

Each cell is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 0.70 (0.69 to 0.73) faster | 0.85 (0.55 to 0.93) | 1.03 (0.98 to 1.06) |
| radon | 0.41 (0.40 to 0.43) faster | 0.42 (0.40 to 0.57) faster | 1.06 (0.88 to 1.16) *unclear* |
| logistic | 0.97 (0.95 to 1.00) | 1.12 (0.84 to 1.15) *unclear* | 1.00 (0.90 to 1.02) |
| items | 0.80 (0.78 to 0.81) faster | 0.83 (0.79 to 0.92) | 0.93 (0.62 to 1.41) *unclear* |
| visits | 0.17 (0.17 to 0.17) faster | 0.15 (0.14 to 0.16) faster | 1.23 (0.80 to 2.15) *unclear* |
| growth | 0.99 (0.98 to 1.00) | 0.96 (0.93 to 1.04) | 1.17 (0.99 to 1.92) *unclear* |
| curve | 1.00 (0.99 to 1.00) | 1.04 (1.00 to 1.08) | 1.00 (1.00 to 1.00) |
| volatility | 0.91 (0.89 to 0.91) | 0.95 (0.76 to 1.00) | 1.16 (0.87 to 1.35) *unclear* |

**Slower** means that the whole interval is above the limit of 1.1, and *unclear* that the interval contains it.

No model is slower beyond the limit.

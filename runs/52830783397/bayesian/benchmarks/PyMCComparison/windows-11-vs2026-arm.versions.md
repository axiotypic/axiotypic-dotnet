### 758068389917 and 49954241cdfc

Cobalt 100, 4 processors, Microsoft Windows 10.0.26200, Arm64, .NET 11.0.1. 9 pairs of processes for each model.

Each cell is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 0.68 (0.68 to 0.68) faster | 0.81 (0.77 to 0.86) faster | 1.01 (0.96 to 1.04) |
| radon | 0.50 (0.50 to 0.50) faster | 0.54 (0.51 to 0.55) faster | 0.96 (0.73 to 1.05) |
| logistic | 0.99 (0.98 to 1.00) | 1.00 (0.98 to 1.01) | 0.99 (0.94 to 1.01) |
| items | 0.95 (0.94 to 0.95) | 0.94 (0.93 to 0.95) | 1.20 (0.79 to 1.43) *unclear* |
| visits | 0.25 (0.24 to 0.25) faster | 0.22 (0.21 to 0.23) faster | 0.92 (0.77 to 1.45) *unclear* |
| growth | 0.99 (0.99 to 0.99) | 0.94 (0.88 to 1.02) | 0.91 (0.88 to 1.22) *unclear* |
| curve | 1.00 (1.00 to 1.00) | 1.02 (1.02 to 1.02) | 1.00 (1.00 to 1.00) |
| volatility | 0.92 (0.92 to 0.92) | 0.93 (0.88 to 1.08) | 0.98 (0.86 to 1.35) *unclear* |

**Slower** means that the whole interval is above the limit of 1.1, and *unclear* that the interval contains it.

No model is slower beyond the limit.

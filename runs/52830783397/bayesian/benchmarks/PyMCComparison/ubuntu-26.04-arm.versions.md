### 758068389917 and 49954241cdfc

Neoverse-N2, 4 processors, Ubuntu 26.04.1 LTS, Arm64, .NET 11.0.1. 9 pairs of processes for each model.

Each cell is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 0.69 (0.69 to 0.69) faster | 0.84 (0.76 to 0.87) faster | 1.02 (1.00 to 1.11) *unclear* |
| radon | 0.50 (0.50 to 0.50) faster | 0.56 (0.55 to 0.58) faster | 1.02 (0.87 to 1.08) |
| logistic | 0.99 (0.98 to 0.99) | 0.99 (0.96 to 1.00) | 0.96 (0.94 to 1.01) |
| items | 0.94 (0.94 to 0.95) | 0.93 (0.92 to 0.98) | 1.25 (0.98 to 1.59) *unclear* |
| visits | 0.24 (0.24 to 0.24) faster | 0.23 (0.21 to 0.24) faster | 1.07 (0.94 to 1.38) *unclear* |
| growth | 0.99 (0.99 to 0.99) | 0.96 (0.94 to 1.11) *unclear* | 1.17 (0.87 to 1.45) *unclear* |
| curve | 1.00 (1.00 to 1.00) | 1.03 (1.01 to 1.03) | 1.00 (1.00 to 1.00) |
| volatility | 0.92 (0.92 to 0.92) | 0.96 (0.80 to 1.12) *unclear* | 1.10 (0.73 to 1.19) *unclear* |

**Slower** means that the whole interval is above the limit of 1.1, and *unclear* that the interval contains it.

No model is slower beyond the limit.

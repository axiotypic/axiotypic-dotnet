### 758068389917 and 49954241cdfc

AMD EPYC 9V74 80-Core Processor, 4 processors, Ubuntu 26.04.1 LTS, X64, .NET 11.0.1. 9 pairs of processes for each model.

Each cell is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 0.69 (0.67 to 0.70) faster | 0.78 (0.77 to 0.80) faster | 1.02 (1.00 to 1.11) *unclear* |
| radon | 0.41 (0.40 to 0.42) faster | 0.52 (0.51 to 0.53) faster | 1.06 (0.79 to 1.39) *unclear* |
| logistic | 1.03 (0.84 to 1.11) *unclear* | 0.99 (0.97 to 1.00) | 1.00 (0.99 to 1.10) |
| items | 1.06 (0.89 to 1.24) *unclear* | 0.92 (0.90 to 0.93) | 1.25 (0.98 to 1.59) *unclear* |
| visits | 0.14 (0.11 to 0.18) faster | 0.15 (0.14 to 0.15) faster | 1.15 (0.96 to 1.45) *unclear* |
| growth | 1.00 (0.98 to 1.01) | 0.99 (0.94 to 1.01) | 0.90 (0.84 to 1.31) *unclear* |
| curve | 0.99 (0.98 to 0.99) | 1.02 (1.00 to 1.03) | 1.00 (1.00 to 1.00) |
| volatility | 0.93 (0.90 to 0.94) | 0.96 (0.86 to 1.06) | 1.10 (0.73 to 1.19) *unclear* |

**Slower** means that the whole interval is above the limit of 1.1, and *unclear* that the interval contains it.

No model is slower beyond the limit.

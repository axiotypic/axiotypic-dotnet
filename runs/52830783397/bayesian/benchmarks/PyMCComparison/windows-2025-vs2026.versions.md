### 758068389917 and 49954241cdfc

AMD EPYC 9V45 96-Core Processor, 4 processors, Microsoft Windows 10.0.26100, X64, .NET 11.0.1. 9 pairs of processes for each model.

Each cell is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 0.65 (0.63 to 0.66) faster | 0.71 (0.67 to 0.73) faster | 0.98 (0.95 to 1.06) |
| radon | 0.44 (0.43 to 0.44) faster | 0.53 (0.53 to 0.55) faster | 0.94 (0.88 to 1.06) |
| logistic | 0.97 (0.96 to 0.97) | 0.97 (0.95 to 0.99) | 1.01 (0.99 to 1.09) |
| items | 0.87 (0.85 to 0.88) faster | 0.89 (0.88 to 0.91) | 1.01 (0.61 to 1.39) *unclear* |
| visits | 0.09 (0.09 to 0.09) faster | 0.10 (0.10 to 0.10) faster | 0.94 (0.58 to 1.05) |
| growth | 0.99 (0.99 to 1.00) | 1.04 (0.96 to 1.06) | 0.94 (0.78 to 1.17) *unclear* |
| curve | 1.00 (0.99 to 1.00) | 1.02 (1.01 to 1.03) | 1.00 (1.00 to 1.00) |
| volatility | 0.93 (0.92 to 0.94) | 0.94 (0.89 to 1.03) | 0.97 (0.86 to 1.22) *unclear* |

**Slower** means that the whole interval is above the limit of 1.1, and *unclear* that the interval contains it.

No model is slower beyond the limit.

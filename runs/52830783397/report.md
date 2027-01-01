## This commit on each runner

### Machines

|  | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | --- | --- | --- | --- |
| processor | Neoverse-N2 | AMD EPYC 9V74 80-Core Processor | Cobalt 100 | AMD EPYC 9V45 96-Core Processor | Apple M1 (Virtual) |
| logicalProcessors | 4 | 4 | 4 | 4 | 3 |
| vectorBits | 128 | 512 | 128 | 512 | 128 |
| os | Ubuntu 26.04.1 LTS | Ubuntu 26.04.1 LTS | Microsoft Windows 10.0.26200 | Microsoft Windows 10.0.26100 | macOS 27.0.1 |
| architecture | Arm64 | X64 | Arm64 | X64 | Arm64 |
| dotNet | .NET 11.0.1 | .NET 11.0.1 | .NET 11.0.1 | .NET 11.0.1 | .NET 11.0.1 |
| python |  |  |  |  |  |
| packages |  |  |  |  |  |
| blas |  |  |  |  |  |
| library | 49954241cdfc | 49954241cdfc | 49954241cdfc | 49954241cdfc | 49954241cdfc |
| inputs | de2c6bf18b0d | de2c6bf18b0d | de2c6bf18b0d | de2c6bf18b0d | de2c6bf18b0d |
| settings | matched 1000/1000/0.9; defaults axiotypic 500/1000/0.9, nutpie 400/1000/0.8, pymc 1000/1000/0.8; launch 1000/1000/0.9 | matched 1000/1000/0.9; defaults axiotypic 500/1000/0.9, nutpie 400/1000/0.8, pymc 1000/1000/0.8; launch 1000/1000/0.9 | matched 1000/1000/0.9; defaults axiotypic 500/1000/0.9, nutpie 400/1000/0.8, pymc 1000/1000/0.8; launch 1000/1000/0.9 | matched 1000/1000/0.9; defaults axiotypic 500/1000/0.9, nutpie 400/1000/0.8, pymc 1000/1000/0.8; launch 1000/1000/0.9 | matched 1000/1000/0.9; defaults axiotypic 500/1000/0.9, nutpie 400/1000/0.8, pymc 1000/1000/0.8; launch 1000/1000/0.9 |
| harness | 2815dcd2c694 | 2815dcd2c694 | 2815dcd2c694 | 2815dcd2c694 | 2815dcd2c694 |
| repeats | 5 | 5 | 5 | 5 | 5 |

### Sampler warnings

| Machine | Settings | Model | Engine | Divergences | Draws at the depth limit | Largest R-hat | Smallest bulk ESS |
| --- | --- | --- | --- | ---: | ---: | ---: | ---: |
| ubuntu-26.04-arm | matched | items | axiotypic | 0 | 0 | 1.011 | 378 |
| ubuntu-26.04-arm | matched | visits | axiotypic | 0 | 0 | 1.032 | 158 |
| ubuntu-26.04-arm | matched | growth | axiotypic | 2 | 0 | 1.004 | 2,000 |
| ubuntu-26.04-arm | defaults | radon | axiotypic | 1 | 0 | 1.009 | 645 |
| ubuntu-26.04-arm | defaults | items | axiotypic | 0 | 0 | 1.030 | 301 |
| ubuntu-26.04-arm | defaults | visits | axiotypic | 0 | 0 | 1.020 | 186 |
| ubuntu-26.04-arm | defaults | volatility | axiotypic | 1 | 0 | 1.009 | 1,558 |
| ubuntu-26.04 | matched | items | axiotypic | 0 | 0 | 1.011 | 378 |
| ubuntu-26.04 | matched | visits | axiotypic | 0 | 0 | 1.027 | 219 |
| ubuntu-26.04 | defaults | items | axiotypic | 0 | 0 | 1.030 | 301 |
| ubuntu-26.04 | defaults | visits | axiotypic | 0 | 0 | 1.019 | 186 |
| ubuntu-26.04 | defaults | volatility | axiotypic | 1 | 0 | 1.009 | 1,558 |
| windows-11-vs2026-arm | matched | schools | axiotypic | 2 | 0 | 1.003 | 2,148 |
| windows-11-vs2026-arm | matched | items | axiotypic | 0 | 0 | 1.016 | 333 |
| windows-11-vs2026-arm | matched | visits | axiotypic | 0 | 0 | 1.023 | 180 |
| windows-11-vs2026-arm | matched | growth | axiotypic | 1 | 0 | 1.006 | 2,253 |
| windows-11-vs2026-arm | matched | volatility | axiotypic | 2 | 0 | 1.010 | 1,203 |
| windows-11-vs2026-arm | defaults | items | axiotypic | 0 | 0 | 1.014 | 315 |
| windows-11-vs2026-arm | defaults | visits | axiotypic | 0 | 0 | 1.019 | 200 |
| windows-2025-vs2026 | matched | items | axiotypic | 0 | 0 | 1.031 | 284 |
| windows-2025-vs2026 | matched | visits | axiotypic | 0 | 0 | 1.017 | 238 |
| windows-2025-vs2026 | matched | growth | axiotypic | 1 | 0 | 1.006 | 1,763 |
| windows-2025-vs2026 | matched | volatility | axiotypic | 0 | 0 | 1.011 | 1,516 |
| windows-2025-vs2026 | defaults | items | axiotypic | 0 | 0 | 1.026 | 300 |
| windows-2025-vs2026 | defaults | visits | axiotypic | 0 | 0 | 1.038 | 147 |
| xcode-27 | matched | items | axiotypic | 0 | 0 | 1.022 | 235 |
| xcode-27 | matched | visits | axiotypic | 0 | 0 | 1.028 | 205 |
| xcode-27 | defaults | items | axiotypic | 0 | 0 | 1.009 | 302 |
| xcode-27 | defaults | visits | axiotypic | 0 | 0 | 1.038 | 204 |

Counts are sums over all repeats, and the last two columns give the worst repeat. A row is here for a divergence,
a draw at the depth limit, an R-hat above 1.01 or a bulk ESS below 400.

In the next tables, a number in brackets is the value divided by the one for the first machine.

### Seconds to sample with matched settings

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 0.0462 | 0.0630 (1.36) | 0.0449 (0.97) | 0.0589 (1.28) | 0.0681 (1.47) |
| radon | axiotypic | 1.04 | 1.09 (1.04) | 1.07 (1.02) | 0.818 (0.78) | 1.67 (1.60) |
| logistic | axiotypic | 11.0 | 8.84 (0.80) | 11.3 (1.03) | 5.39 (0.49) | 18.2 (1.65) |
| items | axiotypic | 21.8 | 21.8 (1.00) | 21.5 (0.99) | 13.0 (0.60) | 30.7 (1.41) |
| visits | axiotypic | 3.86 | 3.22 (0.84) | 3.91 (1.01) | 1.68 (0.43) | 5.20 (1.35) |
| growth | axiotypic | 23.5 | 21.1 (0.90) | 19.9 (0.85) | 18.4 (0.78) | 28.1 (1.19) |
| curve | axiotypic | 28.8 | 24.4 (0.85) | 27.2 (0.94) | 16.8 (0.58) | 39.9 (1.39) |
| volatility | axiotypic | 82.5 | 96.4 (1.17) | 82.9 (1.00) | 64.5 (0.78) | 135 (1.63) |

### Microseconds per step with matched settings

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 0.467 | 0.638 (1.36) | 0.462 (0.99) | 0.584 (1.25) | 0.705 (1.51) |
| radon | axiotypic | 3.69 | 3.91 (1.06) | 3.67 (1.00) | 2.82 (0.76) | 5.97 (1.62) |
| logistic | axiotypic | 105 | 84.1 (0.80) | 109 (1.04) | 50.8 (0.48) | 172 (1.64) |
| items | axiotypic | 74.4 | 74.8 (1.01) | 73.3 (0.98) | 43.5 (0.58) | 103 (1.38) |
| visits | axiotypic | 21.0 | 16.1 (0.76) | 20.5 (0.97) | 8.58 (0.41) | 28.7 (1.37) |
| growth | axiotypic | 34.0 | 33.0 (0.97) | 31.9 (0.94) | 27.2 (0.80) | 41.7 (1.23) |
| curve | axiotypic | 463 | 402 (0.87) | 458 (0.99) | 266 (0.57) | 662 (1.43) |
| volatility | axiotypic | 28.1 | 33.0 (1.18) | 28.2 (1.00) | 22.3 (0.80) | 47.1 (1.68) |

### Seconds to sample with default settings

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 0.0355 | 0.0478 (1.35) | 0.0340 (0.96) | 0.0471 (1.33) | 0.0617 (1.74) |
| radon | axiotypic | 0.891 | 0.855 (0.96) | 0.892 (1.00) | 0.659 (0.74) | 1.65 (1.85) |
| logistic | axiotypic | 8.37 | 6.85 (0.82) | 8.54 (1.02) | 3.92 (0.47) | 10.4 (1.24) |
| items | axiotypic | 17.0 | 18.3 (1.08) | 16.8 (0.99) | 10.5 (0.62) | 23.1 (1.36) |
| visits | axiotypic | 3.41 | 2.40 (0.70) | 2.83 (0.83) | 1.30 (0.38) | 3.56 (1.04) |
| growth | axiotypic | 17.8 | 17.9 (1.01) | 18.5 (1.04) | 14.7 (0.82) | 18.5 (1.04) |
| curve | axiotypic | 22.8 | 19.7 (0.87) | 21.8 (0.96) | 13.2 (0.58) | 25.6 (1.12) |
| volatility | axiotypic | 68.1 | 77.4 (1.14) | 66.3 (0.97) | 52.7 (0.77) | 90.0 (1.32) |

### Microseconds per step with default settings

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 0.470 | 0.633 (1.35) | 0.469 (1.00) | 0.601 (1.28) | 0.807 (1.72) |
| radon | axiotypic | 3.90 | 3.98 (1.02) | 3.90 (1.00) | 2.75 (0.70) | 7.00 (1.80) |
| logistic | axiotypic | 106 | 86.2 (0.82) | 108 (1.02) | 49.8 (0.47) | 129 (1.22) |
| items | axiotypic | 74.2 | 79.8 (1.07) | 73.6 (0.99) | 43.8 (0.59) | 99.4 (1.34) |
| visits | axiotypic | 22.8 | 16.4 (0.72) | 20.5 (0.90) | 8.90 (0.39) | 23.4 (1.02) |
| growth | axiotypic | 32.7 | 34.7 (1.06) | 34.1 (1.04) | 28.6 (0.88) | 31.1 (0.95) |
| curve | axiotypic | 483 | 414 (0.86) | 461 (0.95) | 266 (0.55) | 509 (1.05) |
| volatility | axiotypic | 29.2 | 33.1 (1.13) | 28.4 (0.97) | 23.1 (0.79) | 38.1 (1.30) |

### Microseconds per gradient on one thread

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 1.31 | 1.17 (0.89) | 1.31 (1.00) | 1.13 (0.86) | 1.32 (1.01) |
| radon | axiotypic | 12.1 | 7.46 (0.62) | 12.3 (1.01) | 5.24 (0.43) | 14.9 (1.23) |
| logistic | axiotypic | 365 | 238 (0.65) | 378 (1.04) | 104 (0.29) | 303 (0.83) |
| items | axiotypic | 282 | 228 (0.81) | 283 (1.00) | 93.9 (0.33) | 191 (0.68) |
| visits | axiotypic | 74.6 | 39.0 (0.52) | 74.7 (1.00) | 18.4 (0.25) | 46.8 (0.63) |
| growth | axiotypic | 112 | 71.8 (0.64) | 112 (1.00) | 58.8 (0.52) | 77.7 (0.69) |
| curve | axiotypic | 1,693 | 908 (0.54) | 1,665 (0.98) | 574 (0.34) | 1,464 (0.86) |
| volatility | axiotypic | 84.9 | 79.5 (0.94) | 85.2 (1.00) | 52.1 (0.61) | 84.5 (0.99) |

### Seconds from the start of a process to its end

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 0.549 | 0.797 (1.45) | 0.779 (1.42) | 0.730 (1.33) | 0.724 (1.32) |
| radon | axiotypic | 1.71 | 1.97 (1.16) | 2.21 (1.30) | 2.00 (1.17) | 2.76 (1.62) |
| logistic | axiotypic | 11.9 | 10.4 (0.87) | 12.4 (1.04) | 6.90 (0.58) | 11.5 (0.97) |
| items | axiotypic | 22.5 | 23.1 (1.03) | 23.1 (1.03) | 14.3 (0.64) | 21.3 (0.95) |
| visits | axiotypic | 4.68 | 4.34 (0.93) | 5.13 (1.10) | 3.35 (0.72) | 4.85 (1.04) |
| growth | axiotypic | 22.8 | 23.6 (1.03) | 23.2 (1.02) | 19.3 (0.85) | 21.7 (0.95) |
| curve | axiotypic | 31.1 | 26.7 (0.86) | 30.3 (0.98) | 17.7 (0.57) | 36.2 (1.17) |
| volatility | axiotypic | 71.3 | 80.0 (1.12) | 78.0 (1.09) | 58.9 (0.83) | 107 (1.51) |

## Compared with the baseline on the same machine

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

This run compares `18b8861149b5978be4fcb56e27255a38f467d4a6ddd5b6ef9cde2941f9e41b4d` with `v0.27.0`, the baseline that the run was given.

### What each job found

| Suite | Runner | Result |
| --- | --- | --- |
| bayesian/benchmarks/PyMCComparison | ubuntu-26.04 | **Slower:** schools (time per gradient), curve (time per gradient) |
| bayesian/benchmarks/PyMCComparison | ubuntu-26.04-arm | **Slower:** schools (time per gradient), schools (time per step) |
| bayesian/benchmarks/PyMCComparison | windows-2025-vs2026 | **Slower:** schools (time per gradient), curve (time per step) |
| bayesian/benchmarks/PyMCComparison | windows-11-vs2026-arm | **Slower:** schools (time per gradient) |
| bayesian/benchmarks/PyMCComparison | xcode-27 | **Slower:** schools (time per gradient) |
| numerics/benchmarks/SciPyComparison | ubuntu-26.04 | No slowdown |
| numerics/benchmarks/SciPyComparison | ubuntu-26.04-arm | No slowdown |
| numerics/benchmarks/SciPyComparison | windows-2025-vs2026 | No slowdown |
| numerics/benchmarks/SciPyComparison | windows-11-vs2026-arm | No slowdown |
| numerics/benchmarks/SciPyComparison | xcode-27 | No slowdown |

## bayesian/benchmarks/PyMCComparison: this commit on each runner

### Machines

|  | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | --- | --- | --- | --- |
| processor | Neoverse-V3 | AMD EPYC 7763 64-Core Processor | Cobalt 100 | INTEL(R) XEON(R) PLATINUM 8573C | Apple M1 (Virtual) |
| logicalProcessors | 4 | 4 | 4 | 4 | 3 |
| vectorBits | 128 | 256 | 128 | 512 | 128 |
| os | Ubuntu 26.04.1 LTS | Ubuntu 26.04.1 LTS | Microsoft Windows 10.0.26200 | Microsoft Windows 10.0.26100 | macOS 27.0.1 |
| architecture | Arm64 | X64 | Arm64 | X64 | Arm64 |
| dotNet | .NET 11.0.1 | .NET 11.0.1 | .NET 11.0.1 | .NET 11.0.1 | .NET 11.0.1 |
| python |  |  |  |  |  |
| packages |  |  |  |  |  |
| blas |  |  |  |  |  |
| library | 18b8861149b5 | 18b8861149b5 | 18b8861149b5 | 18b8861149b5 | 18b8861149b5 |
| inputs | de2c6bf18b0d | de2c6bf18b0d | de2c6bf18b0d | de2c6bf18b0d | de2c6bf18b0d |
| settings | matched 1000/1000/0.9; defaults axiotypic 500/1000/0.9, nutpie 400/1000/0.8, pymc 1000/1000/0.8; launch 1000/1000/0.9 | matched 1000/1000/0.9; defaults axiotypic 500/1000/0.9, nutpie 400/1000/0.8, pymc 1000/1000/0.8; launch 1000/1000/0.9 | matched 1000/1000/0.9; defaults axiotypic 500/1000/0.9, nutpie 400/1000/0.8, pymc 1000/1000/0.8; launch 1000/1000/0.9 | matched 1000/1000/0.9; defaults axiotypic 500/1000/0.9, nutpie 400/1000/0.8, pymc 1000/1000/0.8; launch 1000/1000/0.9 | matched 1000/1000/0.9; defaults axiotypic 500/1000/0.9, nutpie 400/1000/0.8, pymc 1000/1000/0.8; launch 1000/1000/0.9 |
| harness | 1f60b028b2e9 | 1f60b028b2e9 | 1f60b028b2e9 | 1f60b028b2e9 | 1f60b028b2e9 |
| repeats | 5 | 5 | 5 | 5 | 5 |

### Sampler warnings

| Machine | Settings | Model | Engine | Divergences | Draws at the depth limit | Largest R-hat | Smallest bulk ESS |
| --- | --- | --- | --- | ---: | ---: | ---: | ---: |
| ubuntu-26.04-arm | matched | radon | axiotypic | 0 | 0 | 1.010 | 616 |
| ubuntu-26.04-arm | matched | items | axiotypic | 0 | 0 | 1.032 | 168 |
| ubuntu-26.04-arm | matched | visits | axiotypic | 0 | 0 | 1.032 | 224 |
| ubuntu-26.04-arm | matched | growth | axiotypic | 2 | 0 | 1.006 | 1,217 |
| ubuntu-26.04-arm | defaults | items | axiotypic | 0 | 0 | 1.026 | 296 |
| ubuntu-26.04-arm | defaults | visits | axiotypic | 0 | 0 | 1.019 | 165 |
| ubuntu-26.04 | matched | radon | axiotypic | 0 | 0 | 1.011 | 634 |
| ubuntu-26.04 | matched | items | axiotypic | 0 | 0 | 1.032 | 168 |
| ubuntu-26.04 | matched | visits | axiotypic | 0 | 0 | 1.014 | 213 |
| ubuntu-26.04 | defaults | radon | axiotypic | 1 | 0 | 1.007 | 576 |
| ubuntu-26.04 | defaults | items | axiotypic | 0 | 0 | 1.026 | 296 |
| ubuntu-26.04 | defaults | visits | axiotypic | 0 | 0 | 1.032 | 247 |
| ubuntu-26.04 | defaults | growth | axiotypic | 1 | 0 | 1.004 | 1,729 |
| windows-11-vs2026-arm | matched | schools | axiotypic | 2 | 0 | 1.003 | 2,148 |
| windows-11-vs2026-arm | matched | items | axiotypic | 0 | 0 | 1.010 | 314 |
| windows-11-vs2026-arm | matched | visits | axiotypic | 0 | 0 | 1.017 | 274 |
| windows-11-vs2026-arm | matched | growth | axiotypic | 1 | 0 | 1.006 | 1,884 |
| windows-11-vs2026-arm | defaults | items | axiotypic | 0 | 0 | 1.023 | 279 |
| windows-11-vs2026-arm | defaults | visits | axiotypic | 0 | 0 | 1.038 | 106 |
| windows-11-vs2026-arm | defaults | growth | axiotypic | 2 | 0 | 1.004 | 2,002 |
| windows-11-vs2026-arm | defaults | volatility | axiotypic | 1 | 0 | 1.009 | 1,599 |
| windows-2025-vs2026 | matched | items | axiotypic | 0 | 0 | 1.018 | 295 |
| windows-2025-vs2026 | matched | visits | axiotypic | 0 | 0 | 1.025 | 213 |
| windows-2025-vs2026 | matched | growth | axiotypic | 1 | 0 | 1.008 | 2,115 |
| windows-2025-vs2026 | matched | volatility | axiotypic | 1 | 0 | 1.010 | 1,556 |
| windows-2025-vs2026 | defaults | items | axiotypic | 0 | 0 | 1.028 | 282 |
| windows-2025-vs2026 | defaults | visits | axiotypic | 0 | 0 | 1.020 | 148 |
| windows-2025-vs2026 | defaults | growth | axiotypic | 10 | 0 | 1.006 | 869 |
| windows-2025-vs2026 | defaults | volatility | axiotypic | 0 | 0 | 1.011 | 1,530 |
| xcode-27 | matched | items | axiotypic | 0 | 0 | 1.019 | 277 |
| xcode-27 | matched | visits | axiotypic | 0 | 0 | 1.032 | 185 |
| xcode-27 | defaults | radon | axiotypic | 0 | 0 | 1.010 | 620 |
| xcode-27 | defaults | items | axiotypic | 0 | 0 | 1.018 | 313 |
| xcode-27 | defaults | visits | axiotypic | 0 | 0 | 1.027 | 120 |

Counts are sums over all repeats, and the last two columns give the worst repeat. A row is here for a divergence,
a draw at the depth limit, an R-hat above 1.01 or a bulk ESS below 400.

In the next tables, a number in brackets is the value divided by the one for the first machine.

### Seconds to sample with matched settings

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 0.0365 | 0.0846 (2.32) | 0.0576 (1.58) | 0.0970 (2.66) | 0.0592 (1.62) |
| radon | axiotypic | 0.724 | 1.22 (1.69) | 1.02 (1.41) | 1.10 (1.53) | 1.75 (2.42) |
| logistic | axiotypic | 7.75 | 11.3 (1.46) | 11.3 (1.45) | 7.17 (0.93) | 14.1 (1.82) |
| items | axiotypic | 16.6 | 25.7 (1.55) | 20.0 (1.21) | 16.8 (1.02) | 27.5 (1.66) |
| visits | axiotypic | 2.91 | 3.72 (1.28) | 4.15 (1.42) | 2.54 (0.87) | 4.21 (1.44) |
| growth | axiotypic | 11.8 | 11.4 (0.97) | 14.7 (1.25) | 9.00 (0.77) | 11.9 (1.01) |
| curve | axiotypic | 26.9 | 34.9 (1.30) | 29.7 (1.11) | 27.0 (1.01) | 39.9 (1.49) |
| volatility | axiotypic | 71.6 | 121 (1.70) | 80.6 (1.13) | 83.2 (1.16) | 119 (1.66) |

### Microseconds per step with matched settings

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 0.369 | 0.856 (2.32) | 0.589 (1.60) | 0.966 (2.61) | 0.579 (1.57) |
| radon | axiotypic | 2.58 | 4.36 (1.69) | 3.27 (1.27) | 3.83 (1.49) | 5.91 (2.29) |
| logistic | axiotypic | 73.9 | 107 (1.45) | 107 (1.45) | 67.6 (0.91) | 133 (1.80) |
| items | axiotypic | 55.4 | 85.8 (1.55) | 67.0 (1.21) | 56.8 (1.02) | 87.1 (1.57) |
| visits | axiotypic | 15.5 | 19.8 (1.28) | 20.8 (1.34) | 13.9 (0.90) | 23.6 (1.52) |
| growth | axiotypic | 16.9 | 16.7 (0.98) | 21.7 (1.28) | 13.1 (0.77) | 18.7 (1.11) |
| curve | axiotypic | 432 | 584 (1.35) | 500 (1.16) | 433 (1.00) | 644 (1.49) |
| volatility | axiotypic | 24.4 | 41.3 (1.69) | 29.5 (1.21) | 29.1 (1.19) | 41.2 (1.69) |

### Seconds to sample with default settings

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 0.0284 | 0.0628 (2.21) | 0.0349 (1.23) | 0.0674 (2.37) | 0.0457 (1.61) |
| radon | axiotypic | 0.613 | 1.02 (1.67) | 0.780 (1.27) | 0.876 (1.43) | 0.962 (1.57) |
| logistic | axiotypic | 6.00 | 8.62 (1.44) | 8.86 (1.48) | 5.41 (0.90) | 8.63 (1.44) |
| items | axiotypic | 12.6 | 19.6 (1.56) | 15.5 (1.24) | 13.5 (1.07) | 14.8 (1.18) |
| visits | axiotypic | 2.41 | 3.10 (1.29) | 2.84 (1.18) | 2.08 (0.86) | 2.45 (1.02) |
| growth | axiotypic | 8.61 | 8.90 (1.03) | 11.0 (1.28) | 7.49 (0.87) | 7.61 (0.88) |
| curve | axiotypic | 21.2 | 26.9 (1.27) | 23.8 (1.12) | 21.7 (1.02) | 22.0 (1.04) |
| volatility | axiotypic | 57.8 | 95.7 (1.66) | 66.4 (1.15) | 67.0 (1.16) | 82.4 (1.43) |

### Microseconds per step with default settings

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 0.373 | 0.832 (2.23) | 0.478 (1.28) | 0.921 (2.47) | 0.597 (1.60) |
| radon | axiotypic | 2.75 | 4.25 (1.55) | 3.33 (1.21) | 3.82 (1.39) | 4.09 (1.49) |
| logistic | axiotypic | 74.6 | 107 (1.44) | 111 (1.49) | 69.8 (0.94) | 107 (1.43) |
| items | axiotypic | 55.6 | 86.2 (1.55) | 67.4 (1.21) | 58.5 (1.05) | 62.4 (1.12) |
| visits | axiotypic | 15.8 | 20.9 (1.32) | 20.9 (1.32) | 13.3 (0.84) | 15.9 (1.01) |
| growth | axiotypic | 17.6 | 16.7 (0.95) | 21.7 (1.24) | 13.6 (0.77) | 15.3 (0.87) |
| curve | axiotypic | 450 | 585 (1.30) | 512 (1.14) | 440 (0.98) | 475 (1.05) |
| volatility | axiotypic | 27.6 | 45.9 (1.66) | 26.9 (0.97) | 29.1 (1.05) | 34.8 (1.26) |

### Microseconds per gradient on one thread

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 1.07 | 1.46 (1.36) | 1.36 (1.27) | 1.53 (1.43) | 0.986 (0.92) |
| radon | axiotypic | 7.90 | 7.98 (1.01) | 10.3 (1.30) | 7.18 (0.91) | 8.69 (1.10) |
| logistic | axiotypic | 286 | 286 (1.00) | 376 (1.31) | 153 (0.53) | 301 (1.05) |
| items | axiotypic | 213 | 229 (1.08) | 260 (1.22) | 128 (0.60) | 213 (1.00) |
| visits | axiotypic | 56.7 | 44.4 (0.78) | 73.6 (1.30) | 30.6 (0.54) | 54.6 (0.96) |
| growth | axiotypic | 57.1 | 38.2 (0.67) | 72.6 (1.27) | 28.4 (0.50) | 38.2 (0.67) |
| curve | axiotypic | 1,591 | 1,326 (0.83) | 1,834 (1.15) | 865 (0.54) | 1,538 (0.97) |
| volatility | axiotypic | 74.1 | 98.8 (1.33) | 85.1 (1.15) | 68.0 (0.92) | 79.7 (1.08) |

### Seconds from the start of a process to its end

| Model | Engine | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| schools | axiotypic | 0.638 | 0.769 (1.21) | 0.853 (1.34) | 1.01 (1.58) | 0.681 (1.07) |
| radon | axiotypic | 1.37 | 2.56 (1.86) | 2.18 (1.59) | 2.34 (1.71) | 2.61 (1.90) |
| logistic | axiotypic | 8.61 | 12.0 (1.40) | 12.4 (1.44) | 8.64 (1.00) | 12.3 (1.43) |
| items | axiotypic | 17.0 | 26.4 (1.56) | 21.0 (1.24) | 18.8 (1.11) | 20.0 (1.18) |
| visits | axiotypic | 3.63 | 4.94 (1.36) | 4.85 (1.33) | 4.28 (1.18) | 5.66 (1.56) |
| growth | axiotypic | 12.0 | 11.7 (0.97) | 15.5 (1.29) | 10.9 (0.91) | 13.1 (1.09) |
| curve | axiotypic | 28.5 | 38.2 (1.34) | 33.0 (1.16) | 29.3 (1.03) | 34.0 (1.19) |
| volatility | axiotypic | 63.0 | 109 (1.72) | 77.6 (1.23) | 80.8 (1.28) | 78.6 (1.25) |

## bayesian/benchmarks/PyMCComparison: compared with the baseline on the same machine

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

### 44f0b1ee458c and 18b8861149b5

AMD EPYC 7763 64-Core Processor, 4 processors, Ubuntu 26.04.1 LTS, X64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 1.18 (1.15 to 1.20), then 1.17 (1.16 to 1.19) **slower** | 1.10 (1.07 to 1.12) *unclear* | 1.00 (1.00 to 1.00) |
| radon | 0.87 (0.86 to 0.90) faster | 0.87 (0.86 to 0.90) faster | 0.94 (0.88 to 1.15) *unclear* |
| logistic | 1.00 (1.00 to 1.00) | 1.00 (1.00 to 1.07) | 1.00 (1.00 to 1.00) |
| items | 0.90 (0.89 to 0.91) faster | 0.90 (0.88 to 0.91) | 0.98 (0.72 to 1.72) *unclear* |
| visits | 0.95 (0.94 to 0.97) | 0.95 (0.92 to 0.97) | 1.08 (0.82 to 2.52) *unclear* |
| growth | 0.37 (0.37 to 0.39) faster | 0.38 (0.37 to 0.41) faster | 0.89 (0.72 to 1.10) *unclear* |
| curve | 1.15 (1.15 to 1.16), then 1.15 (1.15 to 1.16) **slower** | 1.12 (1.10 to 1.14) *unclear* | 1.00 (1.00 to 1.00) |
| volatility | 0.98 (0.97 to 0.98) | 0.96 (0.92 to 1.01) | 1.00 (0.84 to 1.32) *unclear* |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

Slower both times: schools (time per gradient), curve (time per gradient).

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

## numerics/benchmarks/SciPyComparison: this commit on each runner

### Machines

|  | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | --- | --- | --- | --- |
| processor | Neoverse-N2 | AMD EPYC 9V45 96-Core Processor | Cobalt 100 | AMD EPYC 7763 64-Core Processor | Apple M1 (Virtual) |
| logicalProcessors | 4 | 4 | 4 | 4 | 3 |
| vectorBits | 128 | 512 | 128 | 256 | 128 |
| os | Ubuntu 26.04.1 LTS | Ubuntu 26.04.1 LTS | Microsoft Windows 10.0.26200 | Microsoft Windows 10.0.26100 | macOS 27.0.1 |
| architecture | Arm64 | X64 | Arm64 | X64 | Arm64 |
| dotNet | .NET 11.0.1 | .NET 11.0.1 | .NET 11.0.1 | .NET 11.0.1 | .NET 11.0.1 |
| python |  |  |  |  |  |
| packages |  |  |  |  |  |
| blas |  |  |  |  |  |
| library | 18b8861149b5 | 18b8861149b5 | 18b8861149b5 | 18b8861149b5 | 18b8861149b5 |
| inputs | aa762e65ce9e | aa762e65ce9e | aa762e65ce9e | aa762e65ce9e | aa762e65ce9e |
| settings |  |  |  |  |  |
| harness | 53c6cc2e0fe2 | 53c6cc2e0fe2 | 53c6cc2e0fe2 | 53c6cc2e0fe2 | 53c6cc2e0fe2 |
| repeats | 3 | 3 | 3 | 3 | 3 |

In the next tables, a number in brackets is the value divided by the one for the first machine.

### Microseconds for one call, on one thread

| Case | Size | Library | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: |
| bootstrap | 100 observations | Axiotypic | 5,620 | 3,234 (0.58) | 5,776 (1.03) | 5,933 (1.06) | 3,808 (0.68) |
| bootstrap | 1,000 observations | Axiotypic | 49,497 | 26,774 (0.54) | 49,380 (1.00) | 47,656 (0.96) | 30,352 (0.61) |
| fourier | 1,024 values | Axiotypic | 16.2 | 5.15 (0.32) | 16.2 (1.00) | 10.0 (0.62) | 11.0 (0.68) |
| fourier | 100,000 values | Axiotypic | 17,179 | 6,812 (0.40) | 16,824 (0.98) | 10,988 (0.64) | 12,520 (0.73) |
| l-bfgs-b | 10 coordinates | Axiotypic | 87.3 | 52.5 (0.60) | 86.6 (0.99) | 82.4 (0.94) | 60.9 (0.70) |
| l-bfgs-b | 1,000 coordinates | Axiotypic | 4,095 | 1,196 (0.29) | 4,085 (1.00) | 3,005 (0.73) | 4,250 (1.04) |
| least-squares | 5 columns | Axiotypic | 14.3 | 7.87 (0.55) | 14.3 (0.99) | 14.6 (1.02) | 11.3 (0.79) |
| least-squares | 100 columns | Axiotypic | 14,079 | 3,929 (0.28) | 13,760 (0.98) | 11,017 (0.78) | 12,609 (0.90) |
| rk45 | 2 equations | Axiotypic | 21.7 | 15.4 (0.71) | 22.3 (1.03) | 25.4 (1.17) | 24.8 (1.14) |
| rk45 | 200 equations | Axiotypic | 970 | 289 (0.30) | 963 (0.99) | 584 (0.60) | 666 (0.69) |

### Microseconds for one call, with the default number of threads

| Case | Size | Library | ubuntu-26.04-arm | ubuntu-26.04 | windows-11-vs2026-arm | windows-2025-vs2026 | xcode-27 |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: |
| bootstrap | 100 observations | Axiotypic | 1,416 | 1,591 (1.12) | 1,438 (1.02) | 3,841 (2.71) | 1,893 (1.34) |
| bootstrap | 1,000 observations | Axiotypic | 9,865 | 11,812 (1.20) | 14,910 (1.51) | 28,744 (2.91) | 9,864 (1.00) |

## numerics/benchmarks/SciPyComparison: compared with the baseline on the same machine

### 44f0b1ee458c and 18b8861149b5

Neoverse-N2, 4 processors, Ubuntu 26.04.1 LTS, Arm64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Case | Time on one thread | Time on all threads |
| --- | --- | --- |
| bootstrap, 100 observations | 0.99 (0.95 to 1.00) | 1.00 (0.79 to 1.13) *unclear* |
| bootstrap, 1,000 observations | 1.01 (0.99 to 1.01) | 1.00 (1.00 to 1.02) |
| fourier, 1,024 values | 1.00 (0.99 to 1.02) |  |
| fourier, 100,000 values | 1.01 (0.98 to 1.02) |  |
| l-bfgs-b, 10 coordinates | 0.98 (0.95 to 1.00) |  |
| l-bfgs-b, 1,000 coordinates | 1.00 (1.00 to 1.00) |  |
| least-squares, 5 columns | 1.00 (0.99 to 1.01) |  |
| least-squares, 100 columns | 1.00 (1.00 to 1.00) |  |
| rk45, 2 equations | 0.99 (0.98 to 1.01) |  |
| rk45, 200 equations | 1.00 (0.99 to 1.02) |  |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

No slowdown beyond the limit in any case.
### 44f0b1ee458c and 18b8861149b5

AMD EPYC 9V45 96-Core Processor, 4 processors, Ubuntu 26.04.1 LTS, X64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Case | Time on one thread | Time on all threads |
| --- | --- | --- |
| bootstrap, 100 observations | 1.00 (1.00 to 1.25) *unclear* | 1.01 (0.99 to 1.32) *unclear* |
| bootstrap, 1,000 observations | 1.00 (0.99 to 1.00) | 1.00 (0.70 to 1.01) |
| fourier, 1,024 values | 1.00 (0.98 to 1.02) |  |
| fourier, 100,000 values | 1.00 (0.97 to 1.01) |  |
| l-bfgs-b, 10 coordinates | 1.00 (0.96 to 1.03) |  |
| l-bfgs-b, 1,000 coordinates | 1.00 (1.00 to 1.02) |  |
| least-squares, 5 columns | 1.00 (0.98 to 1.00) |  |
| least-squares, 100 columns | 0.99 (0.97 to 1.03) |  |
| rk45, 2 equations | 1.00 (0.98 to 1.00) |  |
| rk45, 200 equations | 1.02 (0.99 to 1.03) |  |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

No slowdown beyond the limit in any case.
### 44f0b1ee458c and 18b8861149b5

Cobalt 100, 4 processors, Microsoft Windows 10.0.26200, Arm64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Case | Time on one thread | Time on all threads |
| --- | --- | --- |
| bootstrap, 100 observations | 1.00 (1.00 to 1.00) | 1.00 (0.98 to 1.27) *unclear* |
| bootstrap, 1,000 observations | 0.85 (0.83 to 1.06) | 1.00 (1.00 to 1.00) |
| fourier, 1,024 values | 1.00 (0.99 to 1.00) |  |
| fourier, 100,000 values | 1.00 (0.99 to 1.01) |  |
| l-bfgs-b, 10 coordinates | 0.98 (0.97 to 1.00) |  |
| l-bfgs-b, 1,000 coordinates | 1.00 (1.00 to 1.00) |  |
| least-squares, 5 columns | 1.00 (0.99 to 1.00) |  |
| least-squares, 100 columns | 1.00 (0.99 to 1.01) |  |
| rk45, 2 equations | 1.00 (0.98 to 1.01) |  |
| rk45, 200 equations | 1.00 (0.99 to 1.00) |  |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

No slowdown beyond the limit in any case.
### 44f0b1ee458c and 18b8861149b5

AMD EPYC 7763 64-Core Processor, 4 processors, Microsoft Windows 10.0.26100, X64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Case | Time on one thread | Time on all threads |
| --- | --- | --- |
| bootstrap, 100 observations | 0.80 (0.73 to 1.01) | 1.00 (0.98 to 1.59) *unclear* |
| bootstrap, 1,000 observations | 1.00 (0.99 to 1.01) | 1.67 (1.01 to 1.72) *unclear* |
| fourier, 1,024 values | 1.00 (1.00 to 1.01) |  |
| fourier, 100,000 values | 1.01 (1.01 to 1.03) |  |
| l-bfgs-b, 10 coordinates | 1.00 (0.99 to 1.07) |  |
| l-bfgs-b, 1,000 coordinates | 1.00 (1.00 to 1.00) |  |
| least-squares, 5 columns | 0.99 (0.99 to 1.00) |  |
| least-squares, 100 columns | 1.00 (0.97 to 1.04) |  |
| rk45, 2 equations | 0.99 (0.96 to 1.08) |  |
| rk45, 200 equations | 1.00 (0.97 to 1.03) |  |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

No slowdown beyond the limit in any case.
### 44f0b1ee458c and 18b8861149b5

Apple M1 (Virtual), 3 processors, macOS 27.0.1, Arm64, .NET 11.0.1. 9 pairs of processes for each result.

Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.

| Case | Time on one thread | Time on all threads |
| --- | --- | --- |
| bootstrap, 100 observations | 0.97 (0.78 to 1.01) | 0.99 (0.85 to 1.05) |
| bootstrap, 1,000 observations | 0.96 (0.70 to 1.35) *unclear* | 1.00 (0.99 to 1.08) |
| fourier, 1,024 values | 1.00 (0.97 to 1.01) |  |
| fourier, 100,000 values | 1.00 (0.99 to 1.01) |  |
| l-bfgs-b, 10 coordinates | 0.97 (0.93 to 1.06) |  |
| l-bfgs-b, 1,000 coordinates | 1.00 (1.00 to 1.00) |  |
| least-squares, 5 columns | 1.00 (1.00 to 1.00) |  |
| least-squares, 100 columns | 1.00 (0.99 to 1.01) |  |
| rk45, 2 equations | 1.00 (0.98 to 1.02) |  |
| rk45, 200 equations | 1.00 (0.98 to 1.08) |  |

A result above the limit has its whole interval above 1.1, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times.

No slowdown beyond the limit in any case.

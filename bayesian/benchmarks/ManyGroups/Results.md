# Results of every fit and chain

The `report` command of [Study.cs](Study.cs) wrote these tables from the files in `results`. The [README](README.md)
explains them. Compare times only between fits that passed.

## One gradient

| Model | Parameters | Rows | Axiotypic (µs) | nutpie (µs) | Ratio | Operations that take at least 80% |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| `growth` | 970 | 1,500 | 466 | 211 | 2.2 | BetaBinomial 75%, BetaShapeFromLogit 17% |
| `growth` | 4,990 | 7,800 | 2,603 | 1,129 | 2.3 | BetaBinomial 73%, BetaShapeFromLogit 17% |
| `growth` | 15,084 | 23,700 | 8,037 | 3,323 | 2.4 | BetaBinomial 72%, BetaShapeFromLogit 17% |
| `linear` | 1,006 | 4,000 | 53 | 16 | 3.3 | Gather (look up by group) 26%, Add 23%, Multiply 22%, NormalData 14% |
| `linear` | 5,006 | 20,000 | 252 | 87 | 2.9 | Gather (look up by group) 20%, Multiply 20%, Add 18%, NormalData 15%, Sum and clear a block 12% |
| `linear` | 15,006 | 60,000 | 849 | 270 | 3.1 | Multiply 20%, Gather (look up by group) 20%, Add 17%, NormalData 15%, Sum and clear a block 12% |
| `items` | 1,000 | 9,400 | 183 | 474 | 0.4 | BinomialOfLogit 67%, Gather (look up by group) 15% |
| `items` | 5,000 | 49,400 | 1,123 | 1,583 | 0.7 | BinomialOfLogit 68%, Gather (look up by group) 13% |
| `items` | 15,000 | 149,400 | 3,538 | 4,764 | 0.7 | BinomialOfLogit 68%, Gather (look up by group) 13% |

## Fits

| Model | Parameters | Sampler | Form | Warm-up | Draws | Seed | Time (s) | Steps per warm-up iteration | Steps per draw | R-hat | Bulk ESS | Smallest for | Tail ESS | Divergences | ESS per 1,000 retained gradients | ESS per 1,000 gradients | Result |
| --- | ---: | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- | ---: | ---: | ---: | ---: | --- |
| `linear` | 1,006 | nutpie | standard | 1,000 | 1,000 | 1 | 1.5 | 27 | 26 | 1.008 | 807 | `a` | 1612 | 0 | 7.84 | 3.86 | Passed |
| `linear` | 1,006 | nutpie | standard | 1,000 | 1,000 | 2 | 1.4 | 27 | 26 | 1.007 | 659 | `a` | 1368 | 0 | 6.27 | 3.10 | Passed |
| `linear` | 1,006 | nutpie | standard | 1,000 | 1,000 | 3 | 1.0 | 27 | 26 | 1.007 | 730 | `a` | 1289 | 0 | 7.07 | 3.43 | Passed |
| `linear` | 1,006 | Axiotypic | standard | 1,000 | 1,000 | 1 | 5.6 | 52 | 31 | 1.005 | 1071 | `a` | 1770 | 0 | 8.64 | 3.21 | Passed |
| `linear` | 1,006 | Axiotypic, step at target | standard | 0 | 1,000 | 1 | 1.9 |  | 31 | 1.001 | 1090 | `s0` | 1807 | 0 | 8.79 | 8.79 | Passed |
| `linear` | 1,006 | Axiotypic | standard | 1,000 | 1,000 | 2 | 5.3 | 51 | 31 | 1.003 | 1044 | `s0` | 1786 | 0 | 8.42 | 3.19 | Passed |
| `linear` | 1,006 | Axiotypic, step at target | standard | 0 | 1,000 | 2 | 2.6 |  | 31 | 1.004 | 1228 | `a` | 1991 | 0 | 9.91 | 9.91 | Passed |
| `linear` | 1,006 | Axiotypic | standard | 1,000 | 1,000 | 3 | 5.4 | 55 | 31 | 1.005 | 1114 | `a` | 1776 | 0 | 8.98 | 3.26 | Passed |
| `linear` | 1,006 | Axiotypic, step at target | standard | 0 | 1,000 | 3 | 1.9 |  | 27 | 1.005 | 953 | `a` | 1414 | 0 | 8.82 | 8.82 | Passed |
| `items` | 1,000 | nutpie | standard | 1,000 | 1,000 | 1 | 20.2 | 25 | 26 | 1.006 | 588 | `mean` | 924 | 0 | 5.60 | 2.85 | Passed |
| `items` | 1,000 | nutpie | standard | 1,000 | 1,000 | 2 | 21.2 | 26 | 26 | 1.013 | 443 | `mean` | 902 | 0 | 4.25 | 2.14 | Failed: R-hat |
| `items` | 1,000 | nutpie | standard | 1,000 | 1,000 | 3 | 19.7 | 25 | 26 | 1.004 | 513 | `mean` | 1132 | 0 | 4.91 | 2.49 | Passed |
| `items` | 1,000 | Axiotypic | standard | 1,000 | 1,000 | 1 | 19.3 | 43 | 31 | 1.004 | 869 | `mean` | 1414 | 0 | 7.01 | 2.95 | Passed |
| `items` | 1,000 | Axiotypic, step at target | standard | 0 | 1,000 | 1 | 7.5 |  | 31 | 1.003 | 773 | `mean` | 1609 | 0 | 6.24 | 6.24 | Passed |
| `items` | 1,000 | Axiotypic | standard | 1,000 | 1,000 | 2 | 16.5 | 43 | 31 | 1.004 | 742 | `mean` | 1363 | 0 | 5.98 | 2.52 | Passed |
| `items` | 1,000 | Axiotypic, step at target | standard | 0 | 1,000 | 2 | 6.9 |  | 31 | 1.007 | 916 | `mean` | 1269 | 0 | 7.39 | 7.39 | Passed |
| `items` | 1,000 | Axiotypic | standard | 1,000 | 1,000 | 3 | 15.9 | 40 | 31 | 1.005 | 757 | `mean` | 1361 | 0 | 6.11 | 2.66 | Passed |
| `items` | 1,000 | Axiotypic, step at target | standard | 0 | 1,000 | 3 | 7.2 |  | 30 | 1.005 | 722 | `mean` | 1389 | 0 | 5.93 | 5.93 | Passed |
| `growth` | 970 | nutpie | standard | 1,000 | 1,000 | 1 | 19.0 | 38 | 31 | 1.156 | 24 | `a` | 56 | 22 | 0.20 | 0.09 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | nutpie | standard | 1,000 | 1,000 | 2 | 16.6 | 39 | 31 | 1.078 | 48 | `a` | 138 | 22 | 0.39 | 0.17 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | nutpie | standard | 1,000 | 1,000 | 3 | 21.3 | 37 | 31 | 1.051 | 83 | `curve.z[0]` | 147 | 29 | 0.67 | 0.30 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic | standard | 1,000 | 1,000 | 1 | 320.1 | 202 | 159 | 1.006 | 841 | `s0` | 1607 | 15 | 1.32 | 0.58 | Failed: divergences |
| `growth` | 970 | Axiotypic, step at target | standard | 0 | 1,000 | 1 | 99.6 |  | 127 | 1.013 | 737 | `s0` | 1428 | 21 | 1.45 | 1.45 | Failed: divergences, R-hat |
| `growth` | 970 | Axiotypic | standard | 1,000 | 1,000 | 2 | 240.2 | 200 | 149 | 1.006 | 809 | `s0` | 1058 | 22 | 1.35 | 0.58 | Failed: divergences |
| `growth` | 970 | Axiotypic, step at target | standard | 0 | 1,000 | 2 | 87.9 |  | 127 | 1.006 | 904 | `s0` | 1921 | 35 | 1.79 | 1.79 | Failed: divergences |
| `growth` | 970 | Axiotypic | standard | 1,000 | 1,000 | 3 | 277.1 | 204 | 163 | 1.005 | 786 | `s0` | 1412 | 3 | 1.21 | 0.54 | Failed: divergences |
| `growth` | 970 | Axiotypic, step at target | standard | 0 | 1,000 | 3 | 66.0 |  | 127 | 1.010 | 853 | `s1` | 1552 | 10 | 1.68 | 1.68 | Failed: divergences |
| `linear` | 5,006 | nutpie | standard | 500 | 500 | 1 | 4.1 | 42 | 31 | 1.019 | 242 | `a` | 473 | 0 | 3.91 | 1.66 | Failed: R-hat, bulk ESS |
| `linear` | 5,006 | nutpie | standard | 500 | 500 | 2 | 3.6 | 37 | 31 | 1.029 | 221 | `s0` | 676 | 0 | 3.57 | 1.62 | Failed: R-hat, bulk ESS |
| `linear` | 5,006 | Axiotypic | standard | 500 | 500 | 1 | 32.0 | 141 | 31 | 1.022 | 295 | `a` | 610 | 0 | 4.76 | 0.86 | Failed: R-hat, bulk ESS |
| `linear` | 5,006 | Axiotypic | standard | 500 | 500 | 2 | 27.1 | 133 | 31 | 1.014 | 259 | `a` | 508 | 0 | 4.17 | 0.79 | Failed: R-hat, bulk ESS |
| `linear` | 15,006 | Axiotypic | standard | 500 | 500 | 1 | 144.9 | 209 | 47 | 1.029 | 182 | `a` | 369 | 0 | 1.91 | 0.35 | Failed: R-hat, bulk ESS, tail ESS |
| `items` | 5,000 | nutpie | standard | 500 | 500 | 1 | 55.7 | 35 | 31 | 1.049 | 60 | `mean` | 175 | 0 | 0.96 | 0.45 | Failed: R-hat, bulk ESS, tail ESS |
| `items` | 5,000 | nutpie | standard | 500 | 500 | 2 | 72.4 | 40 | 31 | 1.082 | 33 | `mean` | 48 | 0 | 0.54 | 0.24 | Failed: R-hat, bulk ESS, tail ESS |
| `items` | 5,000 | Axiotypic | standard | 500 | 500 | 1 | 109.4 | 113 | 63 | 1.028 | 135 | `mean` | 389 | 0 | 1.07 | 0.38 | Failed: R-hat, bulk ESS, tail ESS |
| `items` | 5,000 | Axiotypic | standard | 500 | 500 | 2 | 110.5 | 120 | 63 | 1.044 | 129 | `mean` | 258 | 0 | 1.02 | 0.35 | Failed: R-hat, bulk ESS, tail ESS |
| `items` | 15,000 | Axiotypic | standard | 500 | 500 | 1 | 780.4 | 199 | 101 | 1.046 | 58 | `mean` | 120 | 0 | 0.29 | 0.10 | Failed: R-hat, bulk ESS, tail ESS |
| `growth` | 4,990 | nutpie | standard | 500 | 500 | 1 | 104.0 | 62 | 61 | 1.166 | 20 | `curve.z[0]` | 52 | 2 | 0.16 | 0.08 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 4,990 | nutpie | standard | 500 | 500 | 2 | 105.9 | 63 | 60 | 1.075 | 43 | `a` | 84 | 2 | 0.36 | 0.18 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic | means | 1,000 | 1,000 | 1 | 137.5 | 109 | 79 | 1.501 | 8 | `b` | 19 | 38 | 0.02 | 0.01 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic | means | 1,000 | 1,000 | 2 | 165.8 | 124 | 99 | 1.407 | 9 | `b` | 13 | 51 | 0.02 | 0.01 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic | means | 1,000 | 1,000 | 3 | 159.4 | 121 | 93 | 1.236 | 13 | `b` | 19 | 195 | 0.03 | 0.01 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic | mixed | 1,000 | 1,000 | 1 | 225.2 | 151 | 185 | 1.402 | 9 | `a` | 14 | 20 | 0.01 | 0.01 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic | mixed | 1,000 | 1,000 | 2 | 155.6 | 144 | 119 | 1.289 | 12 | `a` | 68 | 144 | 0.03 | 0.01 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic | mixed | 1,000 | 1,000 | 3 | 176.0 | 148 | 127 | 1.157 | 20 | `a` | 26 | 5 | 0.04 | 0.02 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic, WindowedFisher | standard | 1,000 | 1,000 | 1 | 75.0 | 79 | 55 | 1.025 | 187 | `a` | 313 | 1 | 0.85 | 0.35 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic, WindowedFisher | standard | 1,000 | 1,000 | 2 | 84.9 | 78 | 47 | 1.037 | 106 | `b` | 73 | 89 | 0.56 | 0.21 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 4,990 | Axiotypic | standard | 500 | 500 | 1 | 2011.9 | 521 | 510 | 1.006 | 586 | `s0` | 874 | 10 | 0.57 | 0.28 | Failed: divergences |
| `linear` | 1,006 | Axiotypic, Position, first mass: gradient | standard | 1,000 | 1,000 | 1 |  | 37 | 31 | 1.002 | 997 | `a` | 1642 | 0 | 8.04 | 3.67 | Passed |
| `linear` | 1,006 | Axiotypic, Position, first mass: gradient | standard | 1,000 | 1,000 | 2 |  | 35 | 31 | 1.003 | 1127 | `s0` | 2103 | 0 | 9.12 | 4.28 | Passed |
| `linear` | 1,006 | Axiotypic, Position, first mass: gradient | standard | 1,000 | 1,000 | 3 |  | 32 | 31 | 1.003 | 1174 | `a` | 1853 | 0 | 9.53 | 4.65 | Passed |
| `items` | 1,000 | Axiotypic, Position, first mass: gradient | standard | 1,000 | 1,000 | 1 |  | 32 | 31 | 1.015 | 788 | `mean` | 1402 | 0 | 6.35 | 3.13 | Failed: R-hat |
| `items` | 1,000 | Axiotypic, Position, first mass: gradient | standard | 1,000 | 1,000 | 2 |  | 31 | 31 | 1.004 | 912 | `mean` | 1549 | 0 | 7.37 | 3.70 | Passed |
| `items` | 1,000 | Axiotypic, Position, first mass: gradient | standard | 1,000 | 1,000 | 3 |  | 32 | 31 | 1.005 | 659 | `mean` | 1525 | 0 | 5.32 | 2.63 | Passed |
| `linear` | 5,006 | Axiotypic, Position, first mass: gradient | standard | 500 | 500 | 1 |  | 64 | 31 | 1.011 | 255 | `a` | 426 | 0 | 4.11 | 1.34 | Failed: R-hat, bulk ESS |
| `linear` | 5,006 | Axiotypic, Position, first mass: gradient | standard | 500 | 500 | 2 |  | 56 | 31 | 1.019 | 248 | `s0` | 449 | 0 | 4.00 | 1.43 | Failed: R-hat, bulk ESS |
| `items` | 5,000 | Axiotypic, Position, first mass: gradient | standard | 500 | 500 | 1 |  | 60 | 63 | 1.031 | 159 | `mean` | 283 | 0 | 1.27 | 0.65 | Failed: R-hat, bulk ESS, tail ESS |
| `items` | 5,000 | Axiotypic, Position, first mass: gradient | standard | 500 | 500 | 2 |  | 54 | 63 | 1.024 | 183 | `mean` | 406 | 0 | 1.45 | 0.78 | Failed: R-hat, bulk ESS |
| `growth` | 970 | nutpie, low_rank | standard | 1,000 | 1,000 | 1 | 211.8 | 41 | 31 | 1.023 | 103 | `a` | 94 | 5 | 0.83 | 0.36 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | nutpie, low_rank | standard | 1,000 | 1,000 | 2 | 224.3 | 74 | 31 | 1.082 | 50 | `a` | 26 | 113 | 0.41 | 0.12 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic, LowRankFisher | standard | 1,000 | 1,000 | 1 | 89.5 | 79 | 39 | 1.053 | 71 | `a` | 67 | 6 | 0.45 | 0.15 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic, LowRankFisher | standard | 1,000 | 1,000 | 2 | 68.2 | 74 | 38 | 1.120 | 25 | `curve.z[0]` | 102 | 0 | 0.17 | 0.06 | Failed: R-hat, bulk ESS, tail ESS |
| `items` | 1,000 | Axiotypic | item means | 1,000 | 1,000 | 1 | 16.7 | 36 | 25 | 1.001 | 1434 | `s0` | 1790 | 0 | 14.34 | 5.86 | Passed |
| `items` | 1,000 | Axiotypic | item means | 1,000 | 1,000 | 2 | 16.5 | 36 | 31 | 1.002 | 1570 | `s0` | 2512 | 0 | 12.67 | 5.88 | Passed |
| `items` | 1,000 | Axiotypic | item means | 1,000 | 1,000 | 3 | 17.1 | 37 | 23 | 1.003 | 1335 | `s0` | 2118 | 0 | 14.28 | 5.55 | Passed |
| `items` | 5,000 | Axiotypic | item means | 500 | 500 | 1 | 81.3 | 80 | 31 | 1.004 | 764 | `s0` | 1121 | 0 | 12.32 | 3.44 | Passed |
| `items` | 5,000 | Axiotypic | item means | 500 | 500 | 2 | 84.8 | 85 | 31 | 1.002 | 786 | `s0` | 1123 | 0 | 12.67 | 3.40 | Passed |
| `linear` | 5,006 | nutpie | standard | 1,000 | 2,000 | 1 | 14.2 | 37 | 31 | 1.005 | 1123 | `a` | 2000 | 0 | 4.53 | 2.82 | Passed |
| `linear` | 5,006 | nutpie | standard | 1,000 | 2,000 | 2 | 10.8 | 35 | 31 | 1.003 | 945 | `a` | 1667 | 0 | 3.81 | 2.44 | Passed |
| `linear` | 5,006 | Axiotypic | standard | 1,000 | 2,000 | 1 | 65.6 | 87 | 31 | 1.002 | 964 | `a` | 1955 | 0 | 3.89 | 1.61 | Passed |
| `linear` | 5,006 | Axiotypic | standard | 1,000 | 2,000 | 2 | 63.4 | 83 | 31 | 1.004 | 1070 | `a` | 2040 | 0 | 4.32 | 1.84 | Passed |
| `growth` | 970 | Axiotypic, Position, first mass: gradient | standard | 1,000 | 1,000 | 1 |  | 183 | 158 | 1.007 | 868 | `s0` | 835 | 31 | 1.37 | 0.64 | Failed: divergences |
| `growth` | 970 | Axiotypic, Position, first mass: gradient | standard | 1,000 | 1,000 | 2 |  | 177 | 159 | 1.006 | 653 | `s0` | 1521 | 3 | 1.03 | 0.49 | Failed: divergences |
| `growth` | 970 | Axiotypic | whole curve | 1,000 | 1,000 | 1 | 96.1 | 95 | 63 | 1.004 | 720 | `s0` | 1704 | 0 | 2.86 | 1.14 | Passed |
| `growth` | 970 | Axiotypic | whole curve | 1,000 | 1,000 | 2 | 93.2 | 93 | 63 | 1.006 | 1165 | `s0` | 2181 | 1 | 4.62 | 1.87 | Failed: divergences |
| `growth` | 970 | Axiotypic | whole curve | 1,000 | 1,000 | 3 | 92.5 | 88 | 63 | 1.004 | 1347 | `s0` | 2070 | 0 | 5.35 | 2.23 | Passed |
| `growth` | 4,990 | Axiotypic | whole curve | 500 | 500 | 1 | 586.9 | 254 | 127 | 1.010 | 655 | `s0` | 1190 | 2 | 2.58 | 0.86 | Failed: divergences |
| `growth` | 4,990 | Axiotypic | whole curve | 500 | 500 | 2 | 1024.0 | 369 | 127 | 1.008 | 503 | `s1` | 1138 | 1 | 1.98 | 0.51 | Failed: divergences |
| `growth` | 970 | nutpie | whole curve | 1,000 | 1,000 | 1 | 18.9 | 33 | 31 | 1.008 | 662 | `curve.z[4]` | 1024 | 0 | 5.34 | 2.58 | Passed |
| `growth` | 970 | nutpie | whole curve | 1,000 | 1,000 | 2 | 25.2 | 34 | 31 | 1.010 | 574 | `curve.z[4]` | 1151 | 0 | 4.63 | 2.21 | Failed: R-hat |
| `growth` | 970 | nutpie | whole curve | 1,000 | 1,000 | 3 | 20.5 | 33 | 31 | 1.009 | 694 | `curve.z[4]` | 1016 | 0 | 5.60 | 2.71 | Passed |
| `growth` | 970 | Axiotypic, WindowedFisher | whole curve | 1,000 | 1,000 | 1 | 71.0 | 66 | 31 | 1.007 | 556 | `curve.z[4]` | 865 | 0 | 4.49 | 1.43 | Passed |
| `growth` | 970 | Axiotypic, WindowedFisher | whole curve | 1,000 | 1,000 | 2 | 65.5 | 64 | 31 | 1.010 | 546 | `s0` | 925 | 0 | 4.39 | 1.43 | Failed: R-hat |
| `growth` | 970 | Axiotypic, WindowedFisher | whole curve | 1,000 | 1,000 | 3 | 73.3 | 64 | 31 | 1.012 | 483 | `curve.z[4]` | 822 | 0 | 3.89 | 1.27 | Failed: R-hat |
| `growth` | 970 | Axiotypic, LowRankFisher | standard | 500 | 1,000 | 1 | 84.6 | 118 | 46 | 1.023 | 145 | `a` | 234 | 3 | 0.78 | 0.34 | Failed: divergences, R-hat, bulk ESS, tail ESS |
| `growth` | 970 | Axiotypic, LowRankFisher | standard | 500 | 1,000 | 2 | 80.3 | 111 | 39 | 1.013 | 161 | `a` | 416 | 0 | 1.03 | 0.43 | Failed: R-hat, bulk ESS |
| `growth` | 970 | Axiotypic | standard | 500 | 1,000 | 1 | 268.0 | 251 | 186 | 1.004 | 1099 | `s0` | 2071 | 4 | 1.48 | 0.88 | Failed: divergences |
| `growth` | 970 | Axiotypic | standard | 500 | 1,000 | 2 | 274.8 | 239 | 160 | 1.005 | 789 | `s0` | 1353 | 10 | 1.23 | 0.70 | Failed: divergences |
| `growth` | 970 | nutpie, second run | whole curve | 1,000 | 1,000 | 1 | 25.8 | 33 | 31 | 1.006 | 539 | `curve.z[4]` | 914 | 0 | 4.35 | 2.09 | Passed |
| `growth` | 970 | nutpie, second run | whole curve | 1,000 | 1,000 | 2 | 30.3 | 34 | 31 | 1.006 | 573 | `curve.z[4]` | 1232 | 0 | 4.62 | 2.21 | Passed |
| `growth` | 970 | nutpie, second run | whole curve | 1,000 | 1,000 | 3 | 24.5 | 33 | 31 | 1.010 | 647 | `curve.z[4]` | 1061 | 0 | 5.22 | 2.53 | Failed: R-hat |

## Forms and masses

| Model | Parameters | Form | Mass | Warm-up | Draws | Seeds | Passed | Passed by the control | Bulk ESS per retained gradient / control, geometric mean | Bulk ESS per gradient / control, geometric mean |
| --- | ---: | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 3 | 0 | 0 | 0.02 | 0.02 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 3 | 0 | 0 | 0.02 | 0.02 |
| `growth` | 970 | standard | WindowedFisher | 1,000 | 1,000 | 2 | 0 | 0 | 0.52 | 0.47 |
| `linear` | 1,006 | standard | Position, first mass: gradient | 1,000 | 1,000 | 3 | 3 | 3 | 1.02 | 1.30 |
| `items` | 1,000 | standard | Position, first mass: gradient | 1,000 | 1,000 | 3 | 2 | 3 | 0.99 | 1.15 |
| `linear` | 5,006 | standard | Position, first mass: gradient | 500 | 500 | 2 | 0 | 0 | 0.91 | 1.68 |
| `items` | 5,000 | standard | Position, first mass: gradient | 500 | 500 | 2 | 0 | 0 | 1.29 | 1.94 |
| `growth` | 970 | standard | LowRankFisher | 1,000 | 1,000 | 2 | 0 | 0 | 0.21 | 0.16 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 3 | 3 | 3 | 2.16 | 2.13 |
| `items` | 5,000 | item means | Position | 500 | 500 | 2 | 2 | 0 | 11.94 | 9.31 |
| `growth` | 970 | standard | Position, first mass: gradient | 1,000 | 1,000 | 2 | 0 | 0 | 0.89 | 0.96 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 3 | 2 | 0 | 3.19 | 2.97 |
| `growth` | 4,990 | whole curve | Position | 500 | 500 | 1 | 0 | 0 | 4.49 | 3.02 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 3 | 1 | 0 | 3.28 | 2.44 |
| `growth` | 970 | standard | LowRankFisher | 500 | 1,000 | 2 | 0 | 0 | 0.67 | 0.49 |

## Spread and steps

| Model | Parameters | Form | Parameter | Posterior standard deviation | Standard deviation given all others | Ratio | Steps per draw, mean over seeds |
| --- | ---: | --- | --- | ---: | ---: | ---: | ---: |
| `growth` | 970 | standard | `a` | 0.3 | 0.013 | 23.2 | 157 |
| `growth` | 970 | whole curve | `curve.z[4]` | 0.73 | 0.15 | 4.8 | 63 |
| `growth` | 970 | means | `b` | 0.22 | 0.015 | 14.8 | 90 |
| `growth` | 970 | mixed | `curve.z[0]` | 1 | 0.067 | 15.2 | 143 |
| `growth` | 4,990 | standard | `a` | 0.29 | 0.0056 | 51.1 | 510 |
| `growth` | 4,990 | whole curve | `curve.z[4]` | 0.62 | 0.067 | 9.3 | 127 |
| `linear` | 1,006 | standard | `a` | 0.046 | 0.016 | 2.9 | 31 |
| `linear` | 5,006 | standard | `a` | 0.021 | 0.0071 | 3.0 | 31 |
| `linear` | 15,006 | standard | `a` | 0.012 | 0.0041 | 2.9 | 47 |
| `items` | 1,000 | standard | `mean` | 0.11 | 0.024 | 4.4 | 31 |
| `items` | 1,000 | item means | `s0` | 0.041 | 0.027 | 1.5 | 26 |
| `items` | 5,000 | standard | `mean` | 0.1 | 0.011 | 10.0 | 63 |
| `items` | 5,000 | item means | `s0` | 0.019 | 0.012 | 1.6 | 31 |
| `items` | 15,000 | standard | `mean` | 0.13 | 0.0061 | 21.4 | 101 |

## Steps by group of fits

| Model | Parameters | Form | Mass | Warm-up | Draws | Chains | Acceptance, range | Step that meets the target / final step, geometric mean | Range | Steps per draw at the final step | At the target | Trial transitions | Divergences at the final step | Divergences at the target |
| --- | ---: | --- | --- | ---: | ---: | ---: | --- | ---: | --- | ---: | ---: | ---: | ---: | ---: |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 12 | 0.893–0.931 | 1.06 | 0.86–1.26 | 31 | 30 | 1200 | 0 | 0 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 12 | 0.909–0.940 | 1.09 | 1.01–1.42 | 31 | 31 | 1200 | 0 | 0 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 12 | 0.841–0.975 | 1.16 | 0.90–1.72 | 158 | 127 | 1200 | 4 | 5 |
| `linear` | 5,006 | standard | Position | 500 | 500 | 8 | 0.891–0.936 | 1.07 | 0.92–1.16 | 31 | 31 | 800 | 0 | 0 |
| `linear` | 15,006 | standard | Position | 500 | 500 | 4 | 0.896–0.921 | 0.98 | 0.96–1.00 | 47 | 59 | 400 | 0 | 0 |
| `items` | 5,000 | standard | Position | 500 | 500 | 8 | 0.907–0.934 | 1.09 | 0.97–1.21 | 63 | 55 | 800 | 0 | 0 |
| `items` | 15,000 | standard | Position | 500 | 500 | 4 | 0.921–0.941 | 1.11 | 1.03–1.16 | 101 | 95 | 400 | 0 | 0 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 12 | 0.656–0.973 | 1.07 | 0.63–1.79 | 90 | 80 | 1200 | 38 | 14 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 12 | 0.764–0.981 | 1.16 | 0.73–1.84 | 143 | 126 | 1200 | 15 | 8 |
| `growth` | 970 | standard | WindowedFisher | 1,000 | 1,000 | 8 | 0.786–0.961 | 1.13 | 0.80–1.43 | 51 | 35 | 800 | 6 | 3 |
| `growth` | 4,990 | standard | Position | 500 | 500 | 4 | 0.910–0.960 | 1.20 | 1.08–1.39 | 508 | 334 | 400 | 3 | 8 |
| `growth` | 970 | standard | LowRankFisher | 1,000 | 1,000 | 8 | 0.846–0.969 | 1.01 | 0.67–1.71 | 38 | 36 | 800 | 4 | 2 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 12 | 0.877–0.928 | 1.03 | 0.89–1.21 | 26 | 27 | 1200 | 0 | 0 |
| `items` | 5,000 | item means | Position | 500 | 500 | 8 | 0.888–0.924 | 1.02 | 0.92–1.15 | 31 | 31 | 800 | 0 | 0 |
| `linear` | 5,006 | standard | Position | 1,000 | 2,000 | 8 | 0.891–0.931 | 1.03 | 0.89–1.12 | 31 | 31 | 800 | 0 | 0 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 12 | 0.880–0.966 | 1.22 | 0.96–1.54 | 63 | 63 | 1200 | 0 | 1 |
| `growth` | 4,990 | whole curve | Position | 500 | 500 | 8 | 0.898–0.959 | 1.23 | 0.93–1.62 | 127 | 127 | 800 | 0 | 2 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 12 | 0.878–0.952 | 1.07 | 0.86–1.40 | 31 | 31 | 1200 | 0 | 1 |
| `growth` | 970 | standard | LowRankFisher | 500 | 1,000 | 8 | 0.901–0.979 | 1.24 | 0.97–2.17 | 43 | 31 | 800 | 0 | 0 |
| `growth` | 970 | standard | Position | 500 | 1,000 | 8 | 0.907–0.959 | 1.22 | 0.98–1.47 | 173 | 126 | 800 | 1 | 5 |

## Low-rank corrections

| Model | Parameters | Warm-up | Draws | Seed | Rank in each chain while it kept draws |
| --- | ---: | ---: | ---: | ---: | --- |
| `growth` | 970 | 1,000 | 1,000 | 1 | 0, 0, 0, 0 |
| `growth` | 970 | 1,000 | 1,000 | 2 | 0, 0, 0, 0 |
| `growth` | 970 | 500 | 1,000 | 1 | 4, 4, 4, 4 |
| `growth` | 970 | 500 | 1,000 | 2 | 4, 4, 4, 4 |

## Longer final windows

| Model | Form | Mass | Warm-up | Chains | Updates | Tuned step / step that meets the target, geometric mean | Spread of the log ratio |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: |
| `linear` | standard | Position | 1,000 | 12 | 50 | 0.93 | 0.13 |
| `linear` | standard | Position | 1,000 | 12 | 100 | 0.99 | 0.11 |
| `linear` | standard | Position | 1,000 | 12 | 200 | 1.02 | 0.09 |
| `linear` | standard | Position | 1,000 | 12 | 400 | 1.02 | 0.09 |
| `items` | standard | Position | 1,000 | 12 | 50 | 0.92 | 0.07 |
| `items` | standard | Position | 1,000 | 12 | 100 | 0.97 | 0.08 |
| `items` | standard | Position | 1,000 | 12 | 200 | 0.99 | 0.06 |
| `items` | standard | Position | 1,000 | 12 | 400 | 0.98 | 0.06 |
| `growth` | standard | Position | 1,000 | 12 | 50 | 0.81 | 0.26 |
| `growth` | standard | Position | 1,000 | 12 | 100 | 0.91 | 0.13 |
| `growth` | standard | Position | 1,000 | 12 | 200 | 0.97 | 0.07 |
| `growth` | standard | Position | 1,000 | 12 | 400 | 1.00 | 0.07 |
| `growth` | means | Position | 1,000 | 12 | 50 | 0.81 | 0.18 |
| `growth` | means | Position | 1,000 | 12 | 100 | 0.94 | 0.21 |
| `growth` | means | Position | 1,000 | 12 | 200 | 0.94 | 0.20 |
| `growth` | means | Position | 1,000 | 12 | 400 | 0.99 | 0.21 |
| `growth` | mixed | Position | 1,000 | 12 | 50 | 0.85 | 0.25 |
| `growth` | mixed | Position | 1,000 | 12 | 100 | 0.96 | 0.25 |
| `growth` | mixed | Position | 1,000 | 12 | 200 | 1.06 | 0.16 |
| `growth` | mixed | Position | 1,000 | 12 | 400 | 1.00 | 0.18 |
| `growth` | standard | WindowedFisher | 1,000 | 8 | 50 | 0.99 | 0.20 |
| `growth` | standard | WindowedFisher | 1,000 | 8 | 100 | 1.01 | 0.16 |
| `growth` | standard | WindowedFisher | 1,000 | 8 | 200 | 1.02 | 0.12 |
| `growth` | standard | WindowedFisher | 1,000 | 8 | 400 | 1.08 | 0.10 |
| `growth` | standard | LowRankFisher | 1,000 | 8 | 50 | 0.94 | 0.14 |
| `growth` | standard | LowRankFisher | 1,000 | 8 | 100 | 1.00 | 0.09 |
| `growth` | standard | LowRankFisher | 1,000 | 8 | 200 | 1.08 | 0.07 |
| `growth` | standard | LowRankFisher | 1,000 | 8 | 400 | 1.07 | 0.08 |
| `items` | item means | Position | 1,000 | 12 | 50 | 0.90 | 0.11 |
| `items` | item means | Position | 1,000 | 12 | 100 | 0.94 | 0.07 |
| `items` | item means | Position | 1,000 | 12 | 200 | 0.98 | 0.10 |
| `items` | item means | Position | 1,000 | 12 | 400 | 0.98 | 0.08 |
| `growth` | whole curve | Position | 1,000 | 12 | 50 | 0.79 | 0.14 |
| `growth` | whole curve | Position | 1,000 | 12 | 100 | 0.83 | 0.07 |
| `growth` | whole curve | Position | 1,000 | 12 | 200 | 0.93 | 0.07 |
| `growth` | whole curve | Position | 1,000 | 12 | 400 | 0.96 | 0.05 |
| `growth` | whole curve | WindowedFisher | 1,000 | 12 | 50 | 0.95 | 0.10 |
| `growth` | whole curve | WindowedFisher | 1,000 | 12 | 100 | 0.97 | 0.09 |
| `growth` | whole curve | WindowedFisher | 1,000 | 12 | 200 | 0.99 | 0.06 |
| `growth` | whole curve | WindowedFisher | 1,000 | 12 | 400 | 1.02 | 0.06 |
| `growth` | standard | LowRankFisher | 500 | 8 | 50 | 0.92 | 0.16 |
| `growth` | standard | LowRankFisher | 500 | 8 | 100 | 0.96 | 0.14 |
| `growth` | standard | LowRankFisher | 500 | 8 | 200 | 0.94 | 0.10 |
| `growth` | standard | LowRankFisher | 500 | 8 | 400 | 0.93 | 0.06 |
| `growth` | standard | Position | 500 | 8 | 50 | 0.83 | 0.16 |
| `growth` | standard | Position | 500 | 8 | 100 | 0.91 | 0.14 |
| `growth` | standard | Position | 500 | 8 | 200 | 1.00 | 0.09 |
| `growth` | standard | Position | 500 | 8 | 400 | 1.01 | 0.06 |

## Gradients in warm-up

| Model | Parameters | Seed | First mass | Stage ends | Gradients for each iteration | Gradients for each chain | Share before the first new mass |
| --- | ---: | ---: | --- | --- | --- | ---: | ---: |
| `linear` | 1,006 | 1 | unit | 100, 150, 250, 450, 950, 1000 | 275, 30, 28, 28, 27, 30 | 52,508 | 52% |
| `linear` | 1,006 | 1 | gradient | 100, 150, 250, 450, 950, 1000 | 121, 32, 28, 28, 27, 29 | 36,968 | 33% |
| `linear` | 1,006 | 2 | unit | 100, 150, 250, 450, 950, 1000 | 258, 32, 30, 27, 27, 29 | 50,872 | 51% |
| `linear` | 1,006 | 2 | gradient | 100, 150, 250, 450, 950, 1000 | 99, 30, 29, 27, 27, 28 | 34,926 | 28% |
| `linear` | 1,006 | 3 | unit | 100, 150, 250, 450, 950, 1000 | 297, 31, 28, 28, 27, 29 | 54,547 | 54% |
| `linear` | 1,006 | 3 | gradient | 100, 150, 250, 450, 950, 1000 | 71, 31, 29, 28, 27, 29 | 32,308 | 22% |
| `items` | 1,000 | 1 | unit | 100, 150, 250, 450, 950, 1000 | 165, 33, 29, 29, 29, 31 | 42,698 | 39% |
| `items` | 1,000 | 1 | gradient | 100, 150, 250, 450, 950, 1000 | 51, 32, 36, 29, 29, 29 | 31,953 | 16% |
| `items` | 1,000 | 2 | unit | 100, 150, 250, 450, 950, 1000 | 165, 33, 30, 29, 28, 32 | 42,707 | 39% |
| `items` | 1,000 | 2 | gradient | 100, 150, 250, 450, 950, 1000 | 44, 31, 29, 29, 29, 30 | 30,736 | 14% |
| `items` | 1,000 | 3 | unit | 100, 150, 250, 450, 950, 1000 | 138, 34, 30, 29, 29, 30 | 40,092 | 34% |
| `items` | 1,000 | 3 | gradient | 100, 150, 250, 450, 950, 1000 | 54, 33, 30, 29, 29, 32 | 31,743 | 17% |
| `linear` | 5,006 | 1 | unit | 100, 150, 250, 450, 500 | 551, 43, 39, 36, 40 | 70,497 | 78% |
| `linear` | 5,006 | 1 | gradient | 100, 150, 250, 450, 500 | 163, 45, 41, 37, 40 | 32,096 | 51% |
| `linear` | 5,006 | 2 | unit | 100, 150, 250, 450, 500 | 511, 44, 38, 37, 41 | 66,494 | 77% |
| `linear` | 5,006 | 2 | gradient | 100, 150, 250, 450, 500 | 121, 46, 39, 36, 45 | 27,862 | 44% |
| `items` | 5,000 | 1 | unit | 100, 150, 250, 450, 500 | 351, 65, 51, 50, 65 | 56,692 | 62% |
| `items` | 5,000 | 1 | gradient | 100, 150, 250, 450, 500 | 87, 59, 50, 49, 70 | 29,920 | 29% |
| `items` | 5,000 | 2 | unit | 100, 150, 250, 450, 500 | 365, 64, 50, 62, 55 | 59,876 | 61% |
| `items` | 5,000 | 2 | gradient | 100, 150, 250, 450, 500 | 51, 53, 60, 50, 68 | 27,248 | 19% |
| `growth` | 970 | 1 | unit | 100, 150, 250, 450, 950, 1000 | 403, 256, 253, 185, 150, 226 | 201,832 | 20% |
| `growth` | 970 | 1 | gradient | 100, 150, 250, 450, 950, 1000 | 237, 245, 222, 178, 160, 182 | 182,995 | 13% |
| `growth` | 970 | 2 | unit | 100, 150, 250, 450, 950, 1000 | 385, 273, 211, 180, 161, 204 | 199,984 | 19% |
| `growth` | 970 | 2 | gradient | 100, 150, 250, 450, 950, 1000 | 186, 201, 193, 181, 163, 236 | 177,484 | 10% |

## Every chain

| Model | Parameters | Form | Mass | Warm-up | Draws | Seed | Chain | Final step | Acceptance | Steps per draw | Step that meets the target | Ratio | Steps per draw there |
| --- | ---: | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 1 | 0 | 0.1918 | 0.893 | 31 | 0.1654 | 0.86 | 31 |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 1 | 1 | 0.1636 | 0.921 | 31 | 0.1751 | 1.07 | 31 |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 1 | 2 | 0.1701 | 0.921 | 31 | 0.1887 | 1.11 | 31 |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 1 | 3 | 0.1834 | 0.906 | 31 | 0.1693 | 0.92 | 31 |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 2 | 0 | 0.1675 | 0.921 | 31 | 0.1775 | 1.06 | 31 |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 2 | 1 | 0.1840 | 0.905 | 31 | 0.1822 | 0.99 | 31 |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 2 | 2 | 0.1802 | 0.906 | 31 | 0.1870 | 1.04 | 31 |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 2 | 3 | 0.1711 | 0.920 | 31 | 0.1973 | 1.15 | 31 |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 3 | 0 | 0.1754 | 0.914 | 31 | 0.2211 | 1.26 | 15 |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 3 | 1 | 0.1624 | 0.928 | 31 | 0.1932 | 1.19 | 31 |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 3 | 2 | 0.1580 | 0.931 | 31 | 0.1787 | 1.13 | 31 |
| `linear` | 1,006 | standard | Position | 1,000 | 1,000 | 3 | 3 | 0.1787 | 0.913 | 31 | 0.1878 | 1.05 | 31 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 1 | 0 | 0.1566 | 0.919 | 31 | 0.1600 | 1.02 | 31 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 1 | 1 | 0.1651 | 0.909 | 31 | 0.1702 | 1.03 | 31 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 1 | 2 | 0.1693 | 0.912 | 31 | 0.1706 | 1.01 | 31 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 1 | 3 | 0.1587 | 0.919 | 31 | 0.1603 | 1.01 | 31 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 2 | 0 | 0.1574 | 0.923 | 31 | 0.1728 | 1.10 | 31 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 2 | 1 | 0.1594 | 0.922 | 31 | 0.1697 | 1.06 | 31 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 2 | 2 | 0.1573 | 0.926 | 31 | 0.1762 | 1.12 | 31 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 2 | 3 | 0.1697 | 0.910 | 31 | 0.1849 | 1.09 | 31 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 3 | 0 | 0.1407 | 0.940 | 31 | 0.2004 | 1.42 | 29 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 3 | 1 | 0.1703 | 0.909 | 31 | 0.1824 | 1.07 | 31 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 3 | 2 | 0.1659 | 0.914 | 31 | 0.1740 | 1.05 | 31 |
| `items` | 1,000 | standard | Position | 1,000 | 1,000 | 3 | 3 | 0.1617 | 0.918 | 31 | 0.1813 | 1.12 | 31 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 1 | 0 | 0.0280 | 0.937 | 127 | 0.0312 | 1.11 | 127 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 1 | 1 | 0.0168 | 0.975 | 255 | 0.0289 | 1.72 | 127 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 1 | 2 | 0.0327 | 0.913 | 127 | 0.0319 | 0.98 | 127 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 1 | 3 | 0.0296 | 0.904 | 126 | 0.0301 | 1.02 | 127 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 2 | 0 | 0.0249 | 0.938 | 180 | 0.0316 | 1.27 | 127 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 2 | 1 | 0.0282 | 0.937 | 127 | 0.0314 | 1.11 | 127 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 2 | 2 | 0.0249 | 0.949 | 165 | 0.0341 | 1.37 | 126 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 2 | 3 | 0.0355 | 0.841 | 126 | 0.0318 | 0.90 | 127 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 3 | 0 | 0.0222 | 0.960 | 255 | 0.0285 | 1.29 | 127 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 3 | 1 | 0.0254 | 0.941 | 142 | 0.0304 | 1.20 | 126 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 3 | 2 | 0.0269 | 0.934 | 127 | 0.0296 | 1.10 | 127 |
| `growth` | 970 | standard | Position | 1,000 | 1,000 | 3 | 3 | 0.0284 | 0.944 | 127 | 0.0307 | 1.08 | 127 |
| `linear` | 5,006 | standard | Position | 500 | 500 | 1 | 0 | 0.1405 | 0.891 | 31 | 0.1289 | 0.92 | 31 |
| `linear` | 5,006 | standard | Position | 500 | 500 | 1 | 1 | 0.1160 | 0.929 | 31 | 0.1294 | 1.12 | 31 |
| `linear` | 5,006 | standard | Position | 500 | 500 | 1 | 2 | 0.1239 | 0.915 | 31 | 0.1385 | 1.12 | 31 |
| `linear` | 5,006 | standard | Position | 500 | 500 | 1 | 3 | 0.1136 | 0.928 | 31 | 0.1304 | 1.15 | 31 |
| `linear` | 5,006 | standard | Position | 500 | 500 | 2 | 0 | 0.1188 | 0.926 | 31 | 0.1349 | 1.14 | 31 |
| `linear` | 5,006 | standard | Position | 500 | 500 | 2 | 1 | 0.1291 | 0.906 | 31 | 0.1275 | 0.99 | 31 |
| `linear` | 5,006 | standard | Position | 500 | 500 | 2 | 2 | 0.1328 | 0.901 | 31 | 0.1300 | 0.98 | 31 |
| `linear` | 5,006 | standard | Position | 500 | 500 | 2 | 3 | 0.1096 | 0.936 | 31 | 0.1269 | 1.16 | 31 |
| `linear` | 15,006 | standard | Position | 500 | 500 | 1 | 0 | 0.1002 | 0.896 | 63 | 0.0999 | 1.00 | 63 |
| `linear` | 15,006 | standard | Position | 500 | 500 | 1 | 1 | 0.0922 | 0.921 | 63 | 0.0882 | 0.96 | 63 |
| `linear` | 15,006 | standard | Position | 500 | 500 | 1 | 2 | 0.1053 | 0.904 | 31 | 0.1031 | 0.98 | 48 |
| `linear` | 15,006 | standard | Position | 500 | 500 | 1 | 3 | 0.1037 | 0.896 | 33 | 0.1005 | 0.97 | 63 |
| `items` | 5,000 | standard | Position | 500 | 500 | 1 | 0 | 0.0824 | 0.934 | 63 | 0.0911 | 1.11 | 63 |
| `items` | 5,000 | standard | Position | 500 | 500 | 1 | 1 | 0.0921 | 0.928 | 63 | 0.0970 | 1.05 | 63 |
| `items` | 5,000 | standard | Position | 500 | 500 | 1 | 2 | 0.0798 | 0.932 | 63 | 0.0915 | 1.15 | 63 |
| `items` | 5,000 | standard | Position | 500 | 500 | 1 | 3 | 0.0994 | 0.907 | 63 | 0.0968 | 0.97 | 63 |
| `items` | 5,000 | standard | Position | 500 | 500 | 2 | 0 | 0.1009 | 0.916 | 63 | 0.1100 | 1.09 | 31 |
| `items` | 5,000 | standard | Position | 500 | 500 | 2 | 1 | 0.0858 | 0.921 | 63 | 0.0885 | 1.03 | 63 |
| `items` | 5,000 | standard | Position | 500 | 500 | 2 | 2 | 0.0861 | 0.923 | 63 | 0.0968 | 1.12 | 63 |
| `items` | 5,000 | standard | Position | 500 | 500 | 2 | 3 | 0.0874 | 0.934 | 63 | 0.1054 | 1.21 | 31 |
| `items` | 15,000 | standard | Position | 500 | 500 | 1 | 0 | 0.0417 | 0.941 | 127 | 0.0486 | 1.16 | 127 |
| `items` | 15,000 | standard | Position | 500 | 500 | 1 | 1 | 0.0574 | 0.921 | 63 | 0.0591 | 1.03 | 63 |
| `items` | 15,000 | standard | Position | 500 | 500 | 1 | 2 | 0.0507 | 0.926 | 87 | 0.0566 | 1.12 | 63 |
| `items` | 15,000 | standard | Position | 500 | 500 | 1 | 3 | 0.0412 | 0.935 | 127 | 0.0469 | 1.14 | 127 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 1 | 0 | 0.0509 | 0.914 | 64 | 0.0511 | 1.00 | 64 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 1 | 1 | 0.0499 | 0.863 | 63 | 0.0500 | 1.00 | 63 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 1 | 2 | 0.0321 | 0.949 | 127 | 0.0429 | 1.34 | 64 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 1 | 3 | 0.0487 | 0.809 | 62 | 0.0435 | 0.89 | 73 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 2 | 0 | 0.0422 | 0.902 | 66 | 0.0329 | 0.78 | 126 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 2 | 1 | 0.0459 | 0.795 | 77 | 0.0407 | 0.89 | 127 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 2 | 2 | 0.0352 | 0.967 | 127 | 0.0622 | 1.77 | 63 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 2 | 3 | 0.0297 | 0.932 | 127 | 0.0358 | 1.21 | 77 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 3 | 0 | 0.0654 | 0.656 | 54 | 0.0412 | 0.63 | 68 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 3 | 1 | 0.0672 | 0.843 | 63 | 0.0516 | 0.77 | 63 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 3 | 2 | 0.0249 | 0.973 | 127 | 0.0445 | 1.79 | 63 |
| `growth` | 970 | means | Position | 1,000 | 1,000 | 3 | 3 | 0.0296 | 0.964 | 127 | 0.0416 | 1.40 | 110 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 1 | 0 | 0.0164 | 0.981 | 255 | 0.0303 | 1.84 | 127 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 1 | 1 | 0.0225 | 0.973 | 232 | 0.0334 | 1.49 | 126 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 1 | 2 | 0.0405 | 0.876 | 126 | 0.0400 | 0.99 | 126 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 1 | 3 | 0.0310 | 0.937 | 127 | 0.0403 | 1.30 | 127 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 2 | 0 | 0.0448 | 0.764 | 102 | 0.0329 | 0.73 | 127 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 2 | 1 | 0.0258 | 0.954 | 127 | 0.0381 | 1.48 | 126 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 2 | 2 | 0.0471 | 0.833 | 119 | 0.0414 | 0.88 | 127 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 2 | 3 | 0.0350 | 0.950 | 127 | 0.0384 | 1.10 | 127 |
| `growth` | 970 | standard | WindowedFisher | 1,000 | 1,000 | 1 | 0 | 0.0796 | 0.961 | 63 | 0.1137 | 1.43 | 31 |
| `growth` | 970 | standard | WindowedFisher | 1,000 | 1,000 | 1 | 1 | 0.0986 | 0.931 | 63 | 0.1135 | 1.15 | 31 |
| `growth` | 970 | standard | WindowedFisher | 1,000 | 1,000 | 1 | 2 | 0.1123 | 0.929 | 32 | 0.1208 | 1.08 | 31 |
| `growth` | 970 | standard | WindowedFisher | 1,000 | 1,000 | 1 | 3 | 0.0974 | 0.936 | 63 | 0.1157 | 1.19 | 31 |
| `growth` | 970 | standard | WindowedFisher | 1,000 | 1,000 | 2 | 0 | 0.0884 | 0.951 | 63 | 0.1073 | 1.21 | 43 |
| `growth` | 970 | standard | WindowedFisher | 1,000 | 1,000 | 2 | 1 | 0.1096 | 0.915 | 33 | 0.1099 | 1.00 | 34 |
| `growth` | 970 | standard | WindowedFisher | 1,000 | 1,000 | 2 | 2 | 0.0873 | 0.946 | 63 | 0.1095 | 1.25 | 36 |
| `growth` | 970 | standard | WindowedFisher | 1,000 | 1,000 | 2 | 3 | 0.1355 | 0.786 | 29 | 0.1090 | 0.80 | 40 |
| `growth` | 4,990 | standard | Position | 500 | 500 | 1 | 0 | 0.0121 | 0.910 | 509 | 0.0130 | 1.08 | 251 |
| `growth` | 4,990 | standard | Position | 500 | 500 | 1 | 1 | 0.0092 | 0.960 | 511 | 0.0128 | 1.39 | 328 |
| `growth` | 4,990 | standard | Position | 500 | 500 | 1 | 2 | 0.0101 | 0.947 | 510 | 0.0125 | 1.25 | 477 |
| `growth` | 4,990 | standard | Position | 500 | 500 | 1 | 3 | 0.0114 | 0.939 | 510 | 0.0130 | 1.13 | 279 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 3 | 0 | 0.0375 | 0.909 | 127 | 0.0386 | 1.03 | 127 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 3 | 1 | 0.0312 | 0.950 | 127 | 0.0374 | 1.20 | 125 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 3 | 2 | 0.0362 | 0.921 | 127 | 0.0380 | 1.05 | 126 |
| `growth` | 970 | mixed | Position | 1,000 | 1,000 | 3 | 3 | 0.0259 | 0.944 | 127 | 0.0335 | 1.29 | 127 |
| `growth` | 970 | standard | LowRankFisher | 1,000 | 1,000 | 1 | 0 | 0.1146 | 0.880 | 31 | 0.1119 | 0.98 | 32 |
| `growth` | 970 | standard | LowRankFisher | 1,000 | 1,000 | 1 | 1 | 0.1519 | 0.846 | 31 | 0.1024 | 0.67 | 59 |
| `growth` | 970 | standard | LowRankFisher | 1,000 | 1,000 | 1 | 2 | 0.1233 | 0.906 | 31 | 0.1148 | 0.93 | 31 |
| `growth` | 970 | standard | LowRankFisher | 1,000 | 1,000 | 1 | 3 | 0.0643 | 0.969 | 63 | 0.1097 | 1.71 | 32 |
| `growth` | 970 | standard | LowRankFisher | 1,000 | 1,000 | 2 | 0 | 0.1150 | 0.926 | 31 | 0.1171 | 1.02 | 31 |
| `growth` | 970 | standard | LowRankFisher | 1,000 | 1,000 | 2 | 1 | 0.1047 | 0.924 | 54 | 0.1091 | 1.04 | 39 |
| `growth` | 970 | standard | LowRankFisher | 1,000 | 1,000 | 2 | 2 | 0.1245 | 0.900 | 31 | 0.1150 | 0.92 | 31 |
| `growth` | 970 | standard | LowRankFisher | 1,000 | 1,000 | 2 | 3 | 0.1104 | 0.919 | 34 | 0.1181 | 1.07 | 31 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 1 | 0 | 0.1975 | 0.899 | 31 | 0.1832 | 0.93 | 31 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 1 | 1 | 0.1940 | 0.903 | 31 | 0.1932 | 1.00 | 31 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 1 | 2 | 0.2149 | 0.889 | 15 | 0.2034 | 0.95 | 29 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 1 | 3 | 0.2083 | 0.892 | 23 | 0.1851 | 0.89 | 31 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 2 | 0 | 0.1685 | 0.928 | 31 | 0.1841 | 1.09 | 31 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 2 | 1 | 0.1904 | 0.909 | 31 | 0.1885 | 0.99 | 31 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 2 | 2 | 0.1956 | 0.903 | 31 | 0.1950 | 1.00 | 31 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 2 | 3 | 0.1804 | 0.919 | 31 | 0.2036 | 1.13 | 30 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 3 | 0 | 0.2123 | 0.890 | 17 | 0.2322 | 1.09 | 15 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 3 | 1 | 0.1839 | 0.917 | 31 | 0.2229 | 1.21 | 15 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 3 | 2 | 0.1835 | 0.916 | 31 | 0.1973 | 1.08 | 31 |
| `items` | 1,000 | item means | Position | 1,000 | 1,000 | 3 | 3 | 0.2204 | 0.877 | 15 | 0.2212 | 1.00 | 15 |
| `items` | 5,000 | item means | Position | 500 | 500 | 1 | 0 | 0.1417 | 0.893 | 31 | 0.1299 | 0.92 | 31 |
| `items` | 5,000 | item means | Position | 500 | 500 | 1 | 1 | 0.1179 | 0.924 | 31 | 0.1238 | 1.05 | 31 |
| `items` | 5,000 | item means | Position | 500 | 500 | 1 | 2 | 0.1457 | 0.888 | 31 | 0.1336 | 0.92 | 31 |
| `items` | 5,000 | item means | Position | 500 | 500 | 1 | 3 | 0.1231 | 0.919 | 31 | 0.1283 | 1.04 | 31 |
| `items` | 5,000 | item means | Position | 500 | 500 | 2 | 0 | 0.1190 | 0.924 | 31 | 0.1374 | 1.15 | 31 |
| `items` | 5,000 | item means | Position | 500 | 500 | 2 | 1 | 0.1360 | 0.893 | 31 | 0.1377 | 1.01 | 31 |
| `items` | 5,000 | item means | Position | 500 | 500 | 2 | 2 | 0.1282 | 0.912 | 31 | 0.1388 | 1.08 | 31 |
| `items` | 5,000 | item means | Position | 500 | 500 | 2 | 3 | 0.1309 | 0.910 | 31 | 0.1361 | 1.04 | 31 |
| `linear` | 5,006 | standard | Position | 1,000 | 2,000 | 1 | 0 | 0.1189 | 0.922 | 31 | 0.1306 | 1.10 | 31 |
| `linear` | 5,006 | standard | Position | 1,000 | 2,000 | 1 | 1 | 0.1346 | 0.899 | 31 | 0.1199 | 0.89 | 31 |
| `linear` | 5,006 | standard | Position | 1,000 | 2,000 | 1 | 2 | 0.1237 | 0.918 | 31 | 0.1329 | 1.07 | 31 |
| `linear` | 5,006 | standard | Position | 1,000 | 2,000 | 1 | 3 | 0.1216 | 0.919 | 31 | 0.1268 | 1.04 | 31 |
| `linear` | 5,006 | standard | Position | 1,000 | 2,000 | 2 | 0 | 0.1318 | 0.901 | 31 | 0.1374 | 1.04 | 31 |
| `linear` | 5,006 | standard | Position | 1,000 | 2,000 | 2 | 1 | 0.1134 | 0.931 | 31 | 0.1274 | 1.12 | 31 |
| `linear` | 5,006 | standard | Position | 1,000 | 2,000 | 2 | 2 | 0.1305 | 0.907 | 31 | 0.1318 | 1.01 | 31 |
| `linear` | 5,006 | standard | Position | 1,000 | 2,000 | 2 | 3 | 0.1392 | 0.891 | 31 | 0.1309 | 0.94 | 31 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 1 | 0 | 0.0569 | 0.966 | 63 | 0.0876 | 1.54 | 63 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 1 | 1 | 0.0679 | 0.954 | 63 | 0.0934 | 1.38 | 63 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 1 | 2 | 0.0654 | 0.955 | 63 | 0.0875 | 1.34 | 63 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 1 | 3 | 0.0724 | 0.942 | 63 | 0.0940 | 1.30 | 63 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 2 | 0 | 0.0771 | 0.934 | 63 | 0.0843 | 1.09 | 63 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 2 | 1 | 0.0671 | 0.951 | 63 | 0.0923 | 1.37 | 63 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 2 | 2 | 0.0785 | 0.933 | 63 | 0.0932 | 1.19 | 63 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 2 | 3 | 0.0757 | 0.935 | 63 | 0.0876 | 1.16 | 63 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 3 | 0 | 0.0854 | 0.919 | 63 | 0.0897 | 1.05 | 63 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 3 | 1 | 0.0944 | 0.880 | 63 | 0.0909 | 0.96 | 63 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 3 | 2 | 0.0811 | 0.924 | 63 | 0.0888 | 1.09 | 63 |
| `growth` | 970 | whole curve | Position | 1,000 | 1,000 | 3 | 3 | 0.0686 | 0.949 | 63 | 0.0869 | 1.27 | 63 |
| `growth` | 4,990 | whole curve | Position | 500 | 500 | 1 | 0 | 0.0428 | 0.921 | 127 | 0.0440 | 1.03 | 127 |
| `growth` | 4,990 | whole curve | Position | 500 | 500 | 1 | 1 | 0.0356 | 0.949 | 127 | 0.0455 | 1.28 | 127 |
| `growth` | 4,990 | whole curve | Position | 500 | 500 | 1 | 2 | 0.0390 | 0.941 | 127 | 0.0488 | 1.25 | 127 |
| `growth` | 4,990 | whole curve | Position | 500 | 500 | 1 | 3 | 0.0490 | 0.898 | 127 | 0.0455 | 0.93 | 127 |
| `growth` | 4,990 | whole curve | Position | 500 | 500 | 2 | 0 | 0.0398 | 0.935 | 127 | 0.0469 | 1.18 | 127 |
| `growth` | 4,990 | whole curve | Position | 500 | 500 | 2 | 1 | 0.0329 | 0.956 | 127 | 0.0477 | 1.45 | 127 |
| `growth` | 4,990 | whole curve | Position | 500 | 500 | 2 | 2 | 0.0395 | 0.937 | 127 | 0.0495 | 1.25 | 127 |
| `growth` | 4,990 | whole curve | Position | 500 | 500 | 2 | 3 | 0.0312 | 0.959 | 127 | 0.0506 | 1.62 | 126 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 1 | 0 | 0.1706 | 0.878 | 31 | 0.1468 | 0.86 | 31 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 1 | 1 | 0.1351 | 0.928 | 31 | 0.1546 | 1.15 | 31 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 1 | 2 | 0.1357 | 0.929 | 31 | 0.1609 | 1.19 | 31 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 1 | 3 | 0.1467 | 0.916 | 31 | 0.1486 | 1.01 | 31 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 2 | 0 | 0.1535 | 0.904 | 31 | 0.1446 | 0.94 | 31 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 2 | 1 | 0.1572 | 0.906 | 31 | 0.1433 | 0.91 | 31 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 2 | 2 | 0.1600 | 0.900 | 31 | 0.1580 | 0.99 | 31 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 2 | 3 | 0.1126 | 0.952 | 31 | 0.1574 | 1.40 | 31 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 3 | 0 | 0.1328 | 0.932 | 31 | 0.1653 | 1.24 | 31 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 3 | 1 | 0.1454 | 0.918 | 31 | 0.1557 | 1.07 | 31 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 3 | 2 | 0.1676 | 0.884 | 31 | 0.1586 | 0.95 | 31 |
| `growth` | 970 | whole curve | WindowedFisher | 1,000 | 1,000 | 3 | 3 | 0.1219 | 0.941 | 31 | 0.1569 | 1.29 | 31 |
| `growth` | 970 | standard | LowRankFisher | 500 | 1,000 | 1 | 0 | 0.1021 | 0.932 | 60 | 0.1241 | 1.22 | 31 |
| `growth` | 970 | standard | LowRankFisher | 500 | 1,000 | 1 | 1 | 0.0630 | 0.979 | 63 | 0.1364 | 2.17 | 31 |
| `growth` | 970 | standard | LowRankFisher | 500 | 1,000 | 1 | 2 | 0.1319 | 0.917 | 31 | 0.1433 | 1.09 | 31 |
| `growth` | 970 | standard | LowRankFisher | 500 | 1,000 | 1 | 3 | 0.1219 | 0.901 | 31 | 0.1183 | 0.97 | 31 |
| `growth` | 970 | standard | LowRankFisher | 500 | 1,000 | 2 | 0 | 0.1181 | 0.942 | 31 | 0.1450 | 1.23 | 31 |
| `growth` | 970 | standard | LowRankFisher | 500 | 1,000 | 2 | 1 | 0.1208 | 0.919 | 31 | 0.1347 | 1.11 | 31 |
| `growth` | 970 | standard | LowRankFisher | 500 | 1,000 | 2 | 2 | 0.0968 | 0.945 | 63 | 0.1325 | 1.37 | 31 |
| `growth` | 970 | standard | LowRankFisher | 500 | 1,000 | 2 | 3 | 0.1336 | 0.905 | 31 | 0.1469 | 1.10 | 31 |
| `growth` | 970 | standard | Position | 500 | 1,000 | 1 | 0 | 0.0225 | 0.959 | 255 | 0.0331 | 1.47 | 127 |
| `growth` | 970 | standard | Position | 500 | 1,000 | 1 | 1 | 0.0358 | 0.907 | 127 | 0.0350 | 0.98 | 127 |
| `growth` | 970 | standard | Position | 500 | 1,000 | 1 | 2 | 0.0242 | 0.959 | 236 | 0.0356 | 1.47 | 127 |
| `growth` | 970 | standard | Position | 500 | 1,000 | 1 | 3 | 0.0277 | 0.935 | 127 | 0.0349 | 1.26 | 127 |
| `growth` | 970 | standard | Position | 500 | 1,000 | 2 | 0 | 0.0282 | 0.914 | 127 | 0.0280 | 0.99 | 126 |
| `growth` | 970 | standard | Position | 500 | 1,000 | 2 | 1 | 0.0227 | 0.951 | 255 | 0.0311 | 1.37 | 125 |
| `growth` | 970 | standard | Position | 500 | 1,000 | 2 | 2 | 0.0262 | 0.935 | 131 | 0.0331 | 1.26 | 126 |
| `growth` | 970 | standard | Position | 500 | 1,000 | 2 | 3 | 0.0314 | 0.930 | 127 | 0.0337 | 1.07 | 127 |

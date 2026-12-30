# How to count ties in a Pearson permutation test

**Use [`PermutationTest.PearsonPairings`][guide] for Pearson correlation.** [PR #1540][pr] added the method to the
[unshipped API][api]. It compares the sums of products exactly and returns the usual coefficient. The general
`Pairings` callback keeps its tolerance because a narrower rule can split genuine ties.

The [trial](Check.cs) reproduces the original investigation. Its callback results below describe `Pairings` with
`Stats.PearsonCorrelation`. The exact counts provide a check on `PearsonPairings`.

## What caused the discrepancy?

The [SciPy comparison][comparison] used two copies of `[0, 1, 2, 3, 4, 1000000]`. Under the hypothesis that the pairings
are exchangeable, each of the 720 orders of the second sample has the same probability. For a one-sided test of positive
association, count the orders whose correlation is at least the observed correlation, then divide by 720.

Only the original order attains 1. A perfect positive correlation requires the same order, and all six values differ.
Holding the largest value in place leaves 120 ways to arrange the other five. All 120 correlations fall within
`2.4e-11` of 1 to the precision shown. They are close because the largest pair accounts for most of the variation.

Both libraries visited every order. The difference came when they compared each result with the observed value.

- [SciPy][scipy] allows for rounding by treating differences of up to about `2.22e-14` at 1 as ties. The gap to the
  next correlation here is about `1.2e-12`. SciPy counts one order and gives **p = 0.001389**.
- The [Axiotypic callback][counts] uses the same allowance. Unless both results are whole numbers, it also allows
  `1e-10` times the smaller of the absolute observed statistic and the range of the statistics, including the observed
  one. That gives `1e-10` here. The callback counts 120 orders and gives **p = 0.166667**.

At a 5% threshold these results lead to opposite decisions. This constructed example measures the possible effect.
It gives no estimate of how often the problem occurs in practice.

## Would a smaller tolerance work?

Replace the last value in both samples by the number in the first column. Each entry counts orders in the upper tail
out of 720. The Narrow and Strict columns use the same [Pearson calculation][pearson] as the callback. Narrow
keeps only the first allowance. Strict compares the returned numbers with no allowance. The SciPy column comes from a
separate run of SciPy 1.18.1.

| Last value | `Pairings` | Narrow | Strict | SciPy | Exact products |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 10,000 | 1 | 1 | 1 | 1 | 1 |
| 100,000 | 1 | 1 | 1 | 1 | 1 |
| 200,000 | 14 | 1 | 1 | 1 | 1 |
| 500,000 | 120 | 1 | 1 | 1 | 1 |
| 1,000,000 | 120 | 1 | 1 | 1 | 1 |
| 10,000,000 | 120 | 5 | 1 | 5 | 1 |
| 100,000,000 | 120 | 120 | 1 | 120 | 1 |
| 1,000,000,000 | 120 | 120 | 120 | 120 | 1 |

At ten million even the narrower allowance merges distinct values. At one billion the rounded coefficients themselves
lose the distinction. No choice of tolerance on those coefficients can recover it.

### Ties can also disappear near zero

Take `x = [0, 1, 2, 3, 4, 10]` and `y = [4, 1, 0, 3, 5, 2]`. Their sum of products is 50. The product of the sums divided
by six is also 50, so their correlation is zero. Of the 720 orders, 354 have a larger sum of products, 12 tie and
354 have a smaller sum. The correct upper count is 366.

The callback returned a correlation of about `1.33e-17`. Both allowances shrink with the observed value. It counted
355 orders. SciPy and the exact comparison counted 366. An absolute tolerance near zero would still leave the problem
near 1.

### Why the wider allowance exists

The [existing test][tests] uses two groups of six observations recorded in tenths. Start with the integers
`[2, 5, 7, 4, 3, 5]` and `[3, 4, 5, 5, 4, 7]`, divide each by ten and add the same origin to every observation.
Changing the origin leaves each difference of means unchanged in exact arithmetic. With equal group sizes and a fixed
total, comparing the sums of the first group in whole tenths gives the independent count of 659 out of 924 partitions.

| Origin | Axiotypic callback | Narrow | SciPy | Whole tenths |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 659 | 659 | 659 | 659 |
| 1,000 | 659 | 542 | 542 | 659 |
| 10,000 | 659 | 583 | 583 | 659 |
| 100,000 | 531 | 531 | 531 | 659 |

Subtracting nearly equal means can leave rounding errors large enough to split a real tie. The wider rule helps at
1,000 and 10,000. It also has a limit. A generic callback returns one `double` and supplies no information about the
precision of the observations or the arithmetic that produced it.

## Compare the order before rounding

Write D for the sum of products of paired values. The numerator of [Pearson's correlation][formula] is
`D - sum(x) * sum(y) / n`. Its denominator is the square root of the product of the two sums of squared deviations.
For two finite, nonconstant samples, the denominator is positive. Rearranging one sample changes only D. It follows that
the sign of the change in D tells us exactly which tail to count, including equality.

In the trial, [`ExactDotProduct.Compute`][dot] forms the observed sum once. For each pairing the trial forms the new sum,
subtracts the original with [`ExactProductSum`][sum] and returns the sign of the difference to `Pairings`. The observed
comparison is zero. Values of −1, 0 and 1 stay distinct under both tie rules. The trial restores the Pearson coefficient
in `Statistic` for the caller. Converting either sum to `double` before comparing them can lose the difference again.

**Input precision matters.** Exact here means exact for the supplied numbers. Pair `[0, 1, 2]` with `[1, 3, 2]` in
whole tenths and the upper count is 3 of 6. Supply `[0.1, 0.3, 0.2]` as binary floating-point values and the exact
count for those stored values is 2 of 6. The two gaps between successive tenths are slightly different in binary.
Preserve integer counts or decimal inputs when that distinction is artificial.

## What changed in the library

Replace `Pairings(x, y, Stats.PearsonCorrelation, ...)` with `PearsonPairings(x, y, ...)`. The new method keeps the
same enumeration, [parallel workers][seeded], progress, cancellation and tail rules. A sampled test still adds the
observed assignment to the count. An exhaustive test visits every order.

Both samples must use the same type. At runtime the method accepts `double`, `int`, `long` and `decimal`. It preserves
the supplied values when it forms products. The [performance study][performance] explains when 128-bit sums suffice
and how the method preserves exact comparisons for larger sums.

The argument about a fixed denominator only holds when rearranging the pairings. For other statistics,
[issue #1614][ordering] proposes letting the caller specify how to order results.

## Repeat the checks

From the repository root with the SDK in [global.json](../../global.json), run the [C# trial](Check.cs).

```shell
dotnet run --file notes/permutation-ties/Check.cs -c Release --
```

The trial includes the internal arithmetic files directly so that it can test them without a change to the libraries.
It checks the counts above for Pearson, repeated values, a negative association, both tails and a sample spanning the
smallest positive and largest finite doubles. A second calculation converts each column to integers in a common unit
and compares the sums with `BigInteger`. The two methods agreed with a generator and with one and three seeded workers,
both for every order and for a random sample with a budget one below the number of orders. The two calculations share
the permutation code. The known counts and the independent enumerations below check that part separately.

For the SciPy columns, use the [locked reference project][versions]. Run the following in its Python environment.
Pass only one sample to `permutation_test` for a pairing test so it holds the other sample fixed.

```python
from itertools import combinations, permutations
from math import prod

import numpy as np
from scipy import stats


def compare(x, y):
    test = stats.permutation_test(
        (np.array(y, dtype=float),), lambda b: stats.pearsonr(x, b).statistic,
        permutation_type="pairings", alternative="greater", vectorized=False, n_resamples=720,
    )
    observed = sum(map(prod, zip(x, y)))
    count = sum(sum(map(prod, zip(x, p))) >= observed for p in permutations(y))
    print(x[-1], round(720 * test.pvalue), count)


for last in (10_000, 100_000, 200_000, 500_000, 10**6, 10**7, 10**8, 10**9):
    values = [0, 1, 2, 3, 4, last]
    compare(values, values)
compare([0, 1, 2, 3, 4, 10], [4, 1, 0, 3, 5, 2])

a, b = [2, 5, 7, 4, 3, 5], [3, 4, 5, 5, 4, 7]
count = sum(sum(group) >= sum(a) for group in combinations(a + b, 6))
for origin in (0, 1000, 10_000, 100_000):
    data = tuple(np.array([float(f"{origin}.{d}") for d in group]) for group in (a, b))
    test = stats.permutation_test(
        data, lambda x, y: x.mean() - y.mean(), permutation_type="independent",
        alternative="greater", vectorized=False, n_resamples=924,
    )
    print(origin, round(924 * test.pvalue), count)
```

[comparison]: ../scipy-comparison.md#when-counting-every-permutation-still-gives-a-different-answer
[counts]: ../../numerics/src/Axiotypic.Statistics/PermutationTest.cs
[dot]: ../../numerics/src/Axiotypic.Numerics/ExactDotProduct.cs
[formula]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.pearsonr.html
[guide]: ../../numerics/Statistical-resampling.md#compare-pearson-correlations-without-rounding-the-scores
[pearson]: ../../numerics/src/Axiotypic.Statistics/Stats.Correlation.cs
[scipy]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.permutation_test.html
[seeded]: ../../numerics/src/Axiotypic.Statistics/PermutationTest.Seeded.cs
[sum]: ../../numerics/src/Axiotypic.Numerics/ExactProductSum.cs
[tests]: ../../numerics/test/Axiotypic.Statistics.Tests/StatisticalResamplingTests.cs
[api]: ../../numerics/src/Axiotypic.Statistics/PublicAPI.Unshipped.txt
[pr]: https://github.com/axiotypic/axiotypic-dotnet/pull/1540
[performance]: ../../numerics/benchmarks/Statistical-resampling-performance.md#exact-pearson-permutation-tests
[ordering]: https://github.com/axiotypic/axiotypic-dotnet/issues/1614
[versions]: ../../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/pyproject.toml

# Reference checks for two-way tables

These tests follow [the worked checks](../../../docs/categorical-models-checks.md). The survey aggregates and the binary
discordant counts come from that plan. All other counts are synthetic. The row-major fixtures in
[TwoWayTableTests](TwoWayTableTests.cs), [MatchedTableTests](MatchedTableTests.cs) and
[ExactTableTests](ExactTableTests.cs) have no missing or excluded cells. Rows and columns follow the written order. The
[F# consumer](../Axiotypic.Statistics.FSharp.Tests/TableInferenceTests.fs) checks the same conventions. No downloaded
input, random seed or external program is needed.

Compare counts, dimensions and degrees of freedom exactly. The small deterministic calculations use double
precision with an absolute tolerance of 10⁻¹⁰. Check zero, infinity and NaN separately. The large-count case checks
signs because its cross products differ by one at the limit of 32-bit counts.

The exact tests compare with whole-number fractions, so they use a relative tolerance. It is 64 + 2S steps of 2⁻⁵³, where
S adds, for each cell, the distance from the expected count and the size of the count times the logarithm of the ratio
of the two. These are the parts that round in the exponent of a probability. The
[distribution references](../Axiotypic.Numerics.Tests/ReferenceValues/README.md) use the same rule far from the mean.

| Case | Independent calculation |
| --- | --- |
| C04 | Use successes 309 and 319 with denominators 500 and 600. Square the difference divided by the pooled standard error for 8.29792139. Rounding the error to 0.0300 first gives 8.28160494. For the corrected statistic subtract half the grand total from the absolute cross-product difference before squaring. Sum twice each observed count times its log ratio to the fitted count for 8.32231955. Use the four reciprocal counts for the variance of the log odds ratio. |
| C05 | Row totals of 20 and columns of 21, 18 and 21 give fitted counts 7, 6 and 7. Check both residual scales, adjacent and reference odds and direct powers against the [power divergence family](https://doi.org/10.1111/j.2517-6161.1984.tb01318.x). For the synthetic knee example use the specified margins. Calculate each split from sums of count times log count, including the marginal and total terms. Check the sum again on a rectangular table. |
| C06 | Collapse the last two categories of a synthetic table of 205 pairs. Discordances 28 and 20 give 64/48 before correction and 49/48 after. For the three categories the differences are 8, −4 and −4. Invert the two-by-two [null covariance](https://support.sas.com/resources/papers/proceedings/pdfs/sgf2008/382-2008.pdf) by hand. Compare with a symmetric table and a directed cycle with equal margins. |
| C06, exact | With rows of 5 and 8 and ten successes, the first cell is 2 to 5 in 10, 80, 140 and 56 of 286 ways. At 3, the tails are 90 and 276 ways, and 146 ways are no more likely. For the 48 pairs that differ, add up binomial coefficients and divide by 2⁴⁸. |
| C46, two by two | [A script](../Axiotypic.Numerics.Tests/ReferenceValues/exact_tests.py) lists every table with the same totals and adds up fractions of whole numbers, with exact comparisons for ties. It covers ties, empty rows and columns, no pairs that differ and p-values below 10⁻²⁰⁰. SciPy agrees. |
| C08 | Choose denominators to reproduce the reversal in the plan. Enumerate allocations with weights equal to the product of the numbers of ways to choose successes and failures. For two degrees of freedom enumerate the six equally likely labeled pairs in each stratum, compute the covariance over all 36 combinations and invert it by hand. |

## Comparisons still requiring source review

The aggregate and synthetic checks do not establish replication of the original tables in
[Christensen, third edition](https://doi.org/10.1007/978-3-031-69038-9). Before comparing them, verify the inputs,
category order and recoding independently under the [reference data policy](../../../docs/categorical-models-checks.md#reference-data-policy).

- C04 needs confirmation of the original survey coding and intermediate rounding.
- C05 needs the exercise and personality, knee and college counts and the original split order.
- C06 needs the complete three-category responses and the printed subtable labels. The exact tests use the totals and
  the count in the plan, and not the printed p-values of the exercises.
- C46 needs the printed tables of section 14.1. Tables with more than two rows or columns need a separate enumeration.
- C08 needs the original denominators, classroom counts and stratified exercise tables. The synthetic reversal and
  covariance calculation supply no evidence about the original model comparisons.

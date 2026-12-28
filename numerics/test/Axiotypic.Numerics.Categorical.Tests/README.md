# Count table references

These tests use original integer tables. They need no external data or software. Compare counts, totals, indices,
support and cross products exactly, with zero tolerance. Rows and cells are numbered from zero. In the tests a
case number identifies the method being exercised. Each comparison to original measurements remains separate.

| Method | Independent integer reference | Test |
| --- | --- | --- |
| C01 | Take the outer product of (2, 5, 3) and (3, 1, 6). Each margin is ten times its factor. At each cell, count times 100 equals the product of the two margins. | [TableProjectionTests](TableProjectionTests.cs) |
| C08 | Within two strata compare 8/10 with 21/30 and 12/30 with 3/10. The first group has the higher rate in each stratum. Pooling reverses the order to 20/40 versus 24/40. | [TableProjectionTests](TableProjectionTests.cs) |
| C09 | Use the synthetic profiles with severe counts (9, 29, 19, 37) and totals (55, 63, 51, 65). Independently subtract to recover the other four cells. The three pair margins each sum to 234. Check all six permutations. | [SamplingPlanTests](SamplingPlanTests.cs) and [TableProjectionTests](TableProjectionTests.cs) |
| C29 | In four binary dimensions exclude cells 3 and 11. The remaining 14 include legal zeros. Dropping the first dimension merges the two exclusions. Dropping the next one admits a legal contributor. | [SamplingPlanTests](SamplingPlanTests.cs) and [TableProjectionTests](TableProjectionTests.cs) |

[TableFrameTests](TableFrameTests.cs) compares row keys to dense positions independently of row order. The
[unequal-length example](TableProjectionTests.cs) uses strides 12, 4 and 1, then 6, 3 and 1 after moving the last
axis first.

## Symbolic models

[TableHierarchyTests](TableHierarchyTests.cs), [TableDesignTests](TableDesignTests.cs) and
[TableReductionTests](TableReductionTests.cs) use synthetic data. For these cases compare keys, terms, widths,
mappings, integer products and counts exactly. Match the log offset to the same binary64 transformation of 2.
The column-space check uses integer row operations on matrices whose entries are −1, 0 or 1. Check the rank of
each coding and of their concatenation against the same expected dimension. This is a test of the space spanned
by the candidate columns, independent of any numerical fitter.

| Method | Reference for compilation |
| --- | --- |
| C09 | The intercept, A, B, C, AB, AC and BC have positive-level totals 234, 116, 128, 94, 65, 56 and 66. Conditioning on AB protects four terms. |
| C11 | For four binary factors, partial sums of the binomial coefficients give widths 5, 11, 15 and 16. Check every signed product by parity. |
| C15 | For sizes 2, 2, 3 and 6, the RSA margin uses 24 columns. For all 15 rows in the [model grid](../../../docs/categorical-models-checks.md#worked-model-grids), compare the width with 72 minus the listed residual degrees of freedom. |
| C29 | In a 2 by 2 by 4 table, exclude positions 3 and 7. The last H level implies the second S level. Keep both equal active columns, giving 13 candidates, 14 active cells and exact rank 12. |
| C35 | Compare additive and saturated 3 by 4 spaces of dimensions 6 and 12, and all-pair and saturated 2 by 3 by 2 spaces of dimensions 10 and 12. Check the off-diagonal log offset in a triangular table after excluding an empty profile. |

For C15 with RSO and OA, cross each of the two outcome contrasts with the four RS indicators and the five
contrasts for A. Together with the 24 fixed profiles this gives 24 + 2 × (4 + 5) = 42 columns. Removing RSO
leaves 40. Removing SO and RO leaves 36, including the entire fixed RSA margin.

## Outstanding source comparisons

Keep the [worked checks](https://github.com/axiotypic/axiotypic-dotnet/issues/1023) for Christensen's third edition
separate from these synthetic checks. Before comparing the original figures, follow the
[source review rules](../../../docs/numerical-validation.md#where-real-data-comes-from), confirm permission, reconcile
two independent readings by key and have another reviewer check the measurements.

- C01 needs the original joint and marginal frequencies from Table 1.1.
- C08 needs the original stratum denominators and the classroom and exercise tables from chapter 3.
- C09 needs the injury counts and profile totals of Example 3.2.4. The synthetic 234 observations do not qualify it.
- C11 needs the original muscle-tension and opinion tables, their level orders and generating margins.
- C15 needs the original four-way cells and fixed totals in Tables 3.1, 4.7 and 4.9.
- C29 needs the health categories, impossible combinations and observed zeros of Table 8.1.
- C35 needs the original contrast conventions, classroom and injury measurements and unordered ratings in Table 10.1.

Production rank selection, fitted means and inference require the later fitting and inference work.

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
unequal-length example uses strides 12, 4 and 1, then 6, 3 and 1 after moving the last axis first.

## Outstanding source comparisons

Keep the [worked checks](https://github.com/axiotypic/axiotypic-dotnet/issues/1023) for Christensen's third edition
separate from these synthetic checks. Before comparing the original figures, follow the
[source review rules](../../../docs/numerical-validation.md#where-real-data-comes-from), confirm permission, reconcile
two independent readings by key and have another reviewer check the measurements.

- C01 needs the original joint and marginal frequencies from Table 1.1.
- C08 needs the original stratum denominators and the classroom and exercise tables from chapter 3.
- C09 needs the injury counts and profile totals of Example 3.2.4. The synthetic 234 observations do not qualify it.
- C29 needs the health categories, impossible combinations and observed zeros of Table 8.1.

Model ranks, fitted means and inference require the later fitting and inference work. These tests cover table inputs
and transformations only.

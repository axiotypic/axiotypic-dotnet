# Exact SHAP reference values

[ReferenceTests](../ReferenceTests.cs) reads [exact.json](exact.json) offline. It checks the starting value, each
prediction and every signed contribution. The file contains the reference rows, queries and zero-based column
groups as well as the results. All inputs are synthetic. The .NET build and tests need no Python installation.

## Reproduce the comparison

From this directory, use [uv](https://docs.astral.sh/uv/) to run [generate.py](generate.py). The first command
checks the committed file. The second replaces it. The last runs just the .NET comparison and prints the largest
absolute differences for each method and case.

```shell
uv run --locked generate.py --check
uv run --locked generate.py
dotnet test --project .. --output Detailed -- --filter-class Axiotypic.MachineLearning.Explainability.ReferenceTests
```

The run on 29 December 2026 used uv 0.13.14, CPython 3.13.18, SHAP 0.54.1 and NumPy 2.6.0 on Windows x64.
[uv.lock](uv.lock) pins the Python packages. The generator uses [ExactExplainer][exact] with the identity link.
For each subset it keeps the query values of the included inputs. Each reference row supplies the remaining
inputs together. The [Independent masker][masker] receives `max_samples` equal to the full row count. The script
checks the retained rows and their order. The probability example has 105 rows, above the default limit of 100.

## Compare the same quantities

- **Linear.** Python evaluates `5 + 2x - 3y`. .NET fits least squares on four corners. The reference rows
  `(0, 0)` and `(2, 2)` give a mean of 4. At `(4, 0)`, the two contributions are `2 × (4 - 1) = 6` and
  `-3 × (0 - 1) = 3`. [LinearTests](../LinearTests.cs) also checks these numbers by hand.
- **Product.** From three zeros to three ones, only the last input to enter changes the product. Each input is
  last in two of the six orders and contributes 1/3. The second query gives a negative product.
- **Grouped.** Columns 0 and 2 are complementary indicators. Python masks the first as a single category and
  reconstructs the second after masking. .NET switches both together. The term `3 × a × b` vanishes for every
  valid pair of indicators. Masking the columns separately could make both one.
- **Probability.** Both implementations average positive-label probabilities over a grid. The .NET classifier
  returns the log odds `-0.45 + 0.3x - 0.7y + 0.55z`. The explainer requests the probability scale.

All four cases check enumeration and paired orders. For three inputs, seed 4 gives orders 210, 102 and 120.
Their reverses complete all six orders. For two inputs, each pair covers both orders. This choice removes
sampling error so the same exact references apply. The linear case also checks the slope calculation.
[PermutationTests](../PermutationTests.cs) checks the variation among pairs separately.

## Precision and results

The generator rounds outputs to 12 decimal places after calculation. Before comparison we allowed half a unit
in the last decimal place (5e-13) plus 5e-14 for double arithmetic on these small examples. The absolute limit
is 5.5e-13 per number. The table gives the largest absolute differences across methods and queries on .NET 11.0.1.

| Case | Starting value | Prediction | Contribution |
| --- | ---: | ---: | ---: |
| Linear | 0 | 0 | 0 |
| Product | 0 | 0 | 3.333e-13 |
| Grouped | 0 | 0 | 3.333e-13 |
| Probability | 4.780e-13 | 4.778e-13 | 4.032e-13 |

[exact]: https://shap.readthedocs.io/en/latest/generated/shap.ExactExplainer.html
[masker]: https://shap.readthedocs.io/en/latest/generated/shap.maskers.Independent.html

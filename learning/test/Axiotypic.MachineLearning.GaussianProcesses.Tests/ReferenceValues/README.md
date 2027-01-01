# Gaussian process reference values

[`ScikitLearnReferenceTests`](../ScikitLearnReferenceTests.cs) compares our exact Gaussian process with
`exact_gaussian_process.json`. `exact_gaussian_process.py` writes that file from
[scikit-learn's `GaussianProcessRegressor`](https://scikit-learn.org/stable/modules/generated/sklearn.gaussian_process.GaussianProcessRegressor.html).
The .NET build and tests only read the JSON, so they do not need Python.

The top of the script says how scikit-learn's kernels and noise setting map to ours. The example data is made up,
from a fixed seed. The JSON holds the inputs, the results, the tolerances and the package versions.

## Update the values

Install [uv](https://docs.astral.sh/uv/), then run the script from this directory:

```shell
uv run --locked exact_gaussian_process.py
```

With nothing changed, the script should leave the JSON as it was. A different processor can change the last digits,
because the linear algebra library picks its code to suit the processor. To move to newer packages, edit
`pyproject.toml` and run `uv lock` first. Commit `uv.lock` and the JSON together, and check any value that moved.

## Cases

There are 117 cases: every combination of 13 kernels, three noise variances and three datasets.

- The kernels are the constant, linear and squared exponential kernels, and every sum of two or three of them. The
  exponential, Matérn 3/2 and Matérn 5/2 kernels each appear alone and with the constant and linear kernels.
- The noise variances are 0.0001, 0.3 and 100. The kernel variances are between 0.7 and 2.5.
- The datasets have one input column, three input columns, and two input columns with each input repeated three times.

Each dataset has five queries: a training input, two other points, one of those points again, and a point outside
the data.

## Tolerances

The script sets each tolerance from the training covariance and the example data. It does not use our results.

Write `A` for the training covariance of `n` observations with the noise on its diagonal, `y` for the responses, `b`
for the covariances between a query and the training inputs, and `p` for the prior variance at the query. The
condition number `κ` is the largest eigenvalue of `A` divided by the smallest. It says how much solving a system
with `A` can magnify a small relative error.

Rounding in a Cholesky solution has the same effect as a small change to `A`. We allow each program a change of
`n × ε` relative to the size of `A`, where `ε` is 2⁻⁵², so two programs can differ by `u = 2 × n × ε`. The
[proven worst case](https://doi.org/10.1137/1.9780898718027) grows with `n²`. Rounding errors mostly cancel, so
`n × ε` is a common and stricter estimate. A change of relative size `u` moves each result by at most:

| Quantity | Tolerance |
| --- | --- |
| Mean | `u κ √(p yᵀA⁻¹y)` |
| Variance of the curve | `u κ p` |
| Variance of a new observation | `u κ (p + noise)` |
| Joint covariance of two queries | `u κ √(p₁ p₂)`, the geometric mean of their two variance tolerances |
| Log marginal likelihood | `u (κ (yᵀA⁻¹y + n) / 2 + Σ\|log Lᵢᵢ\| + n log(2π) / 2)` |

The first four follow from `bᵀA⁻¹b ≤ p`, which holds because a posterior variance is never negative. The last adds
the rounding of the terms in the sum, where `L` is the Cholesky factor of `A`.

The script stops if any variance tolerance is more than 1% of the noise variance. Every case can therefore tell the
variance of the curve from the variance of a new observation.

## What this does not cover

For a covariance close to singular, our library switches to higher-precision arithmetic. scikit-learn has no such step,
so its own rounding error would hide any fault in ours. Some cases with the smallest noise use this step for a variance,
but they cannot test it closely. `ExactGaussianProcessTests` checks it against exact results.

# Learning reference values

[`SparseRidgeTests`](../SparseRidgeTests.cs) compares our sparse ridge regression with `sparse_ridge.json`.
`sparse_ridge.py` writes that file. The .NET build and tests only read the JSON, so they do not need Python.

The script solves each problem with fractions, so it does not round until it writes each result as a double. It then
checks the results against two solvers of
[scikit-learn's `Ridge`](https://scikit-learn.org/stable/modules/generated/sklearn.linear_model.Ridge.html), one for dense
and one for sparse features. That shows that the penalty and the intercept mean the same as in scikit-learn.

The example data is made up, from a fixed seed. The five problems have:

- more rows than columns;
- more columns than rows;
- columns on scales from 0.001 to 1,000;
- a constant column and an empty one;
- a column that is a multiple of another.

The test does not use a fixed tolerance. Each fit reports a bound on its distance from the exact fit, and the test checks
that the distance is within that bound, for tolerances from 0.1 to 10⁻¹². It allows 10⁻¹³ for rounding in the
predictions, which are about 40.

## Update the values

Install [uv](https://docs.astral.sh/uv/), then run the script from this directory:

```shell
uv run --locked sparse_ridge.py
```

With nothing changed, the script should leave the JSON as it was. To move to newer packages, edit `pyproject.toml` and run
`uv lock` first. Commit `uv.lock` and the JSON together.

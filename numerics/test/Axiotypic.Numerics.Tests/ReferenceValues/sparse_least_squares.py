"""Regenerate sparse_least_squares.json and compare sparse solvers with uv run --locked sparse_least_squares.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import sparse
from scipy.sparse.linalg import lsmr, lsqr


def solve(a, b, tolerance):
    options = dict(atol=tolerance, btol=tolerance, conlim=0)
    for solver, limit in [(lsqr, "iter_lim"), (lsmr, "maxiter")]:
        x, stop, iterations, *_ = solver(a, b, **options, **{limit: 1000})
        assert stop in (1, 2)
        residual = b - a @ x
        print(solver.__name__, iterations, np.linalg.norm(residual), np.linalg.norm(a.T @ residual))
        yield x


def reference(name, rows, response):
    a = np.array(rows, dtype=float)
    b = np.array(response, dtype=float)
    x = np.linalg.lstsq(a, b, rcond=None)[0]
    residual = b - a @ x
    # A backward tolerance of 1e-13 and small integer designs, except for the column scaled by 1e-4.
    tolerance = 2e-8 if name == "scaled" else 2e-11
    print(name)
    for estimate in solve(sparse.csr_array(a), b, 1e-13):
        np.testing.assert_allclose(estimate, x, atol=tolerance, rtol=0)
        r = b - a @ estimate
        np.testing.assert_allclose(r, residual, atol=2e-11, rtol=0)
        np.testing.assert_allclose(a.T @ r, 0, atol=2e-11, rtol=0)
    return dict(name=name, design=a.ravel().tolist(), response=response, coefficients=x.tolist(),
                tolerance=tolerance, residualNorm=np.linalg.norm(residual),
                normalResidualNorm=np.linalg.norm(a.T @ residual))


def compare():
    # Each observation combines three adjacent coefficients, wrapping at the last column.
    n = 256
    i = np.arange(8 * n)
    a = sparse.csr_array((np.tile([4., -2., 1.], len(i)), (np.repeat(i, 3), (i[:, None] + np.arange(3)).ravel() % n)),
                         shape=(len(i), n))
    x = np.arange(n) % 13 - 6.
    noise = np.repeat([1., -1.], 4 * n)
    for name, design, error in [("compatible", a, 0), ("noisy", a, noise),
                                ("unequal columns", a @ sparse.diags_array(1. + np.arange(n) % 8), noise)]:
        print(name)
        for estimate in solve(design, design @ x + error, 1e-8):
            # The two blocks of noise cancel in each column, so x is still the exact solution.
            np.testing.assert_allclose(estimate, x, atol=1e-4, rtol=0)


def main():
    cases = [
        reference("square", [[2, 0, 1], [0, 3, 0], [1, 0, 1]], [4, 6, 3]),
        reference("tall", [[1, 0], [0, 1], [1, 1]], [1, 2, 4]),
        reference("wide", [[1, 0, 1, 0], [0, 2, 1, 0]], [1, 3]),
        reference("dependent", [[1, 2, 0], [0, 0, 1], [2, 4, 0], [0, 0, 0]], [2, -3, 5, 1]),
        reference("scaled", [[1e-4, 0], [0, 1], [0, 2]], [2e-4, -3, -6]),
    ]
    data = dict(numpy=version("numpy"), scipy=version("scipy"), cases=cases)
    Path(__file__).with_suffix(".json").write_text(json.dumps(data, indent=2, allow_nan=False) + "\n",
                                                  encoding="utf-8", newline="\n")
    compare()


if __name__ == "__main__":
    main()

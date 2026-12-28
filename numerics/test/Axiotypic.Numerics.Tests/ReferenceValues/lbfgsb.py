"""Generate lbfgsb.json with uv run --locked lbfgsb.py."""

import json
from importlib.metadata import version
from itertools import product
from pathlib import Path

import numpy as np
from scipy import optimize


def bounds(values):
    # JSON null denotes the open end of a one-sided bound.
    return [float(x) if np.isfinite(x) else None for x in values]


def solve(name, objective, derivative, start, lower, upper):
    fit = optimize.minimize(objective, start, jac=derivative, method="L-BFGS-B",
                            bounds=optimize.Bounds(lower, upper),
                            options=dict(gtol=1e-11, ftol=1e-15, maxiter=3000, maxls=80))
    gradient = derivative(fit.x)
    projected = fit.x - np.clip(fit.x - gradient, lower, upper)
    if not (fit.success and np.linalg.norm(projected, np.inf) <= 1e-6):
        raise ValueError(f"{name}: {fit.message}, gradient {projected}")
    return dict(name=name, start=start, lower=bounds(lower), upper=bounds(upper),
                point=fit.x, value=fit.fun, gradient=gradient)


def enumerate_faces(a, b, lower, upper):
    # For each face solve the remaining unconstrained problem. The exact
    # minimizer must be feasible and minimize on at least one face.
    choices = []
    for lo, hi in zip(lower, upper, strict=True):
        ends = [x for x in (lo, hi) if np.isfinite(x)]
        choices.append([lo] if lo == hi else [*ends, np.nan])

    best, cost = None, np.inf
    for face in product(*choices):
        point = np.array(face)
        free = np.isnan(point)
        rhs = b - a[:, ~free] @ point[~free]
        point[free] = np.linalg.lstsq(a[:, free], rhs, rcond=None)[0]
        if (point < lower).any() or (point > upper).any():
            continue
        loss = np.linalg.norm(a @ point - b)
        if loss < cost:
            best, cost = point, loss
    assert best is not None
    return best


def least_squares(name, a, b, start, lower, upper):
    def loss(point):
        residual = a @ point - b
        return 0.5 * (residual @ residual)

    result = solve(name, loss, lambda x: a.T @ (a @ x - b), start, lower, upper)
    # lsq_linear excludes equality bounds. Eliminate the fixed columns.
    fixed = lower == upper
    rhs = b - a[:, fixed] @ lower[fixed]
    fit = optimize.lsq_linear(a[:, ~fixed], rhs, bounds=(lower[~fixed], upper[~fixed]),
                              method="bvls", tol=1e-13)
    assert fit.success
    expected = lower.copy()
    expected[~fixed] = fit.x
    independent = enumerate_faces(a, b, lower, upper)
    np.testing.assert_allclose(expected, independent, rtol=1e-10, atol=1e-11)
    np.testing.assert_allclose(result["point"], independent, rtol=2e-6, atol=1e-7)
    return dict(**result, matrix=a, response=b, scipyLinear=expected, numpyPoint=independent)


def linear_cases():
    rng = np.random.default_rng(8234)
    for n in (2, 3, 5, 6):
        a = rng.normal(size=(2 * n + 3, n))
        b = a @ rng.normal(size=n) + 0.25 * rng.normal(size=a.shape[0])
        lo, hi = np.full(n, -0.45), np.full(n, 0.25)
        start = rng.normal(size=n) * 3
        yield least_squares(f"box-{n}", a, b, start, lo, hi)
        yield least_squares(f"nonnegative-{n}", a, b, start, np.zeros(n), np.full(n, np.inf))
        lo[::3], hi[1::3] = -np.inf, np.inf
        yield least_squares(f"mixed-{n}", a, b, start, lo, hi)
        lo[0], hi[0] = 1.25, 1.25
        yield least_squares(f"fixed-{n}", a, b, start, lo, hi)
    # The unconstrained minimum clips to [1, 0]. Coupling moves x1 to 1.
    yield least_squares("coupled", np.array([[1., 1.], [1., 0.]]), np.array([2., 2.]),
                        np.array([0., 0.]), np.array([-1., -3.]), np.array([1., 3.]))


def nonlinear_cases():
    for n in (2, 5, 10):
        lo = np.full(n, -1.5)
        for label, upper in (("interior", 2.0), ("constrained", 0.75)):
            hi = np.full(n, upper)
            yield solve(f"{label}-{n}", optimize.rosen, optimize.rosen_der, np.zeros(n), lo, hi)


def main():
    document = dict(versions={name: version(name) for name in ("numpy", "scipy")},
                    leastSquares=list(linear_cases()), rosenbrock=list(nonlinear_cases()))
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(document, default=lambda a: a.tolist(), allow_nan=False, indent=2) + "\n",
        encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

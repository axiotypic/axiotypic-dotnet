"""Regenerate levenberg_marquardt.json with uv run --locked levenberg_marquardt.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy.optimize import least_squares


def solve(name, initial, residual, **case):
    # Complex-step differentiation provides a derivative independent of either .NET implementation.
    fit = least_squares(residual, initial, method="lm", jac="cs", x_scale="jac",
                        ftol=1e-14, gtol=1e-14, xtol=1e-14, max_nfev=2000)
    if not fit.success:
        raise RuntimeError(name)
    return dict(name=name, initial=initial, point=fit.x.tolist(), residuals=fit.fun.tolist(),
                norm=float(np.linalg.norm(fit.fun)), cost=float(fit.cost), **case)


def curve(name, model, truth, start, count):
    x = np.linspace(0, 4, count)
    # Deterministic departure from the ideal curve yields a nonzero minimum.
    y = model(truth, x) + 0.002 * np.sin(17 * x + 0.25)
    return solve(name, start, lambda p: model(p, x) - y, x=x.tolist(), y=y.tolist())


def chain(n):
    def residual(p):
        return np.r_[10 * (p[1:] - p[:-1]**2), p[:-1] - 1]

    # Longer chains also have a local minimum near the reflected end point.
    start = [-1.2, 1.0] if n == 2 else [0.0] * n
    result = solve(f"rosenbrock-{n}", start, residual)
    np.testing.assert_allclose(result["point"], 1.0, atol=1e-12)
    return result


def linear(m, n, seed, scaled=False):
    rng = np.random.default_rng(seed)
    scale = np.geomspace(1e-6, 1e6, n) if scaled else np.ones(n)
    a = rng.normal(size=(m, n))
    y = rng.normal(size=m)
    design = a * scale
    point = np.linalg.lstsq(a, y, rcond=None)[0] / scale
    result = solve(f"linear-{m}-{n}", [0.0] * n, lambda p: design @ p - y,
                   design=design.ravel().tolist(), y=y.tolist(), numpy=point.tolist())
    np.testing.assert_allclose(result["point"], point, atol=1e-14, rtol=1e-10)
    return result


def examples():
    yield curve("exponential", lambda p, t: p[0] * np.exp(-p[1] * t) + p[2],
                [3.2, 0.8, -0.4], [1.1, 0.3, 0], 29)
    yield curve("saturation", lambda p, t: p[0] * t / (p[1] + t),
                [8, 1.5], [4, 0.25], 17)
    yield curve("logistic", lambda p, t: p[0] / (1 + np.exp(p[1] * (p[2] - t))),
                [2, 4, 1.3], [1, 2, 2], 31)
    yield curve("gaussian", lambda p, t: p[0] * np.exp(-((t-p[1]) / p[2])**2) + p[3],
                [1.8, 2.2, 0.6, 0.5], [1.3, 2, 1.1, 0.1], 43)
    yield curve("damped-cosine", lambda p, t: p[0] * np.exp(-p[1] * t) * np.cos(p[2] * t),
                [4, 1, 3.7], [2.2, 0.3, 3], 55)
    for n in (2, 3, 8, 16):
        yield chain(n)
    yield linear(9, 1, 123)
    yield linear(12, 3, 871)
    yield linear(25, 7, 137)
    yield linear(21, 5, 32, scaled=True)


document = {
    "versions": {package: version(package) for package in ("numpy", "scipy")},
    "cases": list(examples()),
}
Path(__file__).with_suffix(".json").write_text(
    json.dumps(document, indent=1, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)

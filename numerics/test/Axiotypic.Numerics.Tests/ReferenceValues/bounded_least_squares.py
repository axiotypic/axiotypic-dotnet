"""Regenerate bounded_least_squares.json with uv run --locked bounded_least_squares.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy.optimize import least_squares


def decay(name, initial, y, point, rss, gradient):
    t = np.arange(len(y))

    def residual(p):
        return p[0] * np.exp(-p[1] * t) - y

    fit = least_squares(residual, initial, bounds=(0, np.inf), method="trf", jac="cs",
                        ftol=1e-14, xtol=1e-14, gtol=1e-14)
    if not fit.success:
        raise RuntimeError(name)
    # At a stationary point a relative cost tolerance of 1e-14 can leave errors of order
    # sqrt(1e-14) in the parameters. The rate column has norm below ten at both solutions.
    np.testing.assert_allclose(fit.x, point, atol=1e-7, rtol=0)
    np.testing.assert_allclose(2 * fit.cost, rss, atol=1e-12, rtol=0)
    np.testing.assert_allclose(fit.grad, gradient, atol=1e-6, rtol=0)
    return dict(name=name, initial=initial, y=y, point=fit.x.tolist(), rss=float(2 * fit.cost),
                gradient=fit.grad.tolist(), active=fit.active_mask.tolist())


# Synthetic observations. At (4, log 2) the residual (1, -4, 4, 0) / 32 is orthogonal
# to both columns. For increasing observations the best nonincreasing fit is their mean.
document = {
    "versions": {package: version(package) for package in ("numpy", "scipy")},
    "cases": [
        decay("interior", [3, 0], [3.96875, 2.125, 0.875, 0.5], [4, np.log(2)], 33 / 1024, [0, 0]),
        decay("lower", [1, 0.4], [1, 2, 3, 4], [2.5, 0], 5, [0, 12.5]),
    ],
}
Path(__file__).with_suffix(".json").write_text(
    json.dumps(document, indent=1, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)

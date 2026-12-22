"""Write root_finding.json with uv run --locked root_finding.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import optimize

# (name, lower bound, upper bound, coefficients in descending order)
polynomials = [
    ("line", -3, 1, [3, 1]),
    ("square-root", 1, 2, [1, 0, -2]),
    ("negative-square-root", -2, -1, [1, 0, -2]),
    ("decreasing", 4, 8, [-1, 4, 2]),
    ("left-root", -5, 0, [1, 0, -8, 5]),
    ("central-root", 0, 1, [1, 0, -8, 5]),
    ("right-root", 1, 5, [1, 0, -8, 5]),
    ("quartic", -1, 0, [1, 0, -4, 0, 1]),
    ("quintic", 1, 2, [1, 0, 0, 0, -1, -1]),
    ("ninth-power", 0, 30, [1, *([0] * 8), -123]),
    ("large-residuals", 0, 2, [1e220, 0, -2e220]),
    ("small-residuals", 0, 2, [1e-220, 0, -2e-220]),
]

functions = [
    ("fixed-point", 0, 1, lambda x: np.cos(x) - x),
    ("oscillation", 0.4, 0.7, lambda x: np.cos(9 * x) - x),
    ("lambert", 0, 10, lambda x: x * np.exp(x) - 1),
    ("sine", 3, 4, np.sin),
    ("log", 0.001, 10, lambda x: np.log(x) - 1),
    ("negative-log", -40, 0, lambda x: np.exp(x) - 1e-12),
    ("saturated", -1, 1, lambda x: np.tanh(1000 * x) + 0.5),
    ("arctangent", 0, 1e5, lambda x: np.arctan(x) - 1.56),
    ("flat", 0, 1, lambda x: (x - 1 / 3) ** 3),
    ("large-position", 0, 2e180, lambda x: (x / 1e180) ** 2 - 2),
    ("small-position", 0, 2e-180, lambda x: (x / 1e-180) ** 2 - 2),
]


def solve(name, lower, upper, function):
    options = dict(xtol=1e-250, rtol=2e-15, maxiter=500)
    brent = optimize.brentq(function, lower, upper, **options)
    bisection = optimize.bisect(function, lower, upper, **options)
    np.testing.assert_allclose(brent, bisection, atol=1e-249, rtol=1e-14)
    return dict(name=name, lower=lower, upper=upper, brentq=brent, bisect=bisection)


def polynomial(name, lower, upper, coefficients):
    case = solve(name, lower, upper, lambda x: np.polyval(coefficients, x))
    # Independent calculation via the companion matrix, with a single real root in the bracket.
    roots = np.roots(coefficients)
    root, = [z.real for z in roots if z.imag == 0 and lower < z.real < upper]
    np.testing.assert_allclose(root, case["brentq"], atol=0, rtol=1e-13)
    return {**case, "coefficients": coefficients, "numpy": float(root)}


document = {
    "versions": {package: version(package) for package in ("numpy", "scipy")},
    "cases": [polynomial(*args) for args in polynomials] + [solve(*args) for args in functions],
}
Path(__file__).with_name("root_finding.json").write_text(
    json.dumps(document, indent=1, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)

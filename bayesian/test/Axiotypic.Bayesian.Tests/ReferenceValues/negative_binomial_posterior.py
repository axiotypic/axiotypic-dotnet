"""Write the exact posterior of a small negative binomial model.

Run `uv run --locked negative_binomial_posterior.py` in this directory. README.md gives the model. No result comes from
a simulation. The script stops if a finer or wider grid, or SciPy's own density and integration, gives another answer.
"""

import json
from importlib.metadata import version
from math import exp, inf
from pathlib import Path

from mpmath import mp, mpf
from scipy.integrate import dblquad
from scipy.stats import nbinom

# Invented counts, with a mean of 3.4 and a variance of 12.0.
COUNTS = [3, 0, 10, 0, 5, 1, 2, 6]
# The mean has a gamma prior and the precision an exponential one.
MEAN_SHAPE, MEAN_RATE, PRECISION_RATE = 2, mpf("0.5"), mpf("0.5")
# The logarithms of the mean and the precision: the space between points, and the first and last point for each.
GRIDS = {
    "main": (mpf(1) / 8, (-8, 5), (-14, 6)),
    "finer": (mpf(1) / 16, (-8, 5), (-14, 6)),
    "wider": (mpf(1) / 8, (-12, 7), (-20, 8)),
}
POWERS = {"mean": (1, 0), "precision": (0, 1)}


def density(mean, precision):
    """Return the prior times the likelihood, without factors that depend on neither argument."""
    value = mean ** (MEAN_SHAPE - 1) * mp.exp(-MEAN_RATE * mean - PRECISION_RATE * precision)
    for count in COUNTS:
        value *= (precision / (precision + mean)) ** precision * (mean / (precision + mean)) ** count
        for k in range(count):
            value *= precision + k
    return value


def points(step, limits):
    first, last = (int(limit / step) for limit in limits)
    return [mp.exp(step * i) for i in range(first, last + 1)]


def moments(step, means, precisions):
    """Add equally spaced points in both logarithms. The sum converges fast because the ends are close to zero."""
    # The product of the arguments is the change of variables from their logarithms.
    weights = [
        (m, r, m * r * density(m, r)) for m in points(step, means) for r in points(step, precisions)
    ]
    total = mp.fsum(w for _, _, w in weights)
    return {
        name: [mp.fsum(m ** (a * p) * r ** (b * p) * w for m, r, w in weights) / total for p in (1, 2)]
        for name, (a, b) in POWERS.items()
    }


def check(expected, actual, tolerance, source):
    for name, values in expected.items():
        for value, other in zip(values, actual[name], strict=True):
            if abs(other / value - 1) > tolerance:
                raise SystemExit(f"{source} gives {other} for {name}, not {value}.")


def scipy_moments():
    def integral(m_power, r_power):
        def value(r, m):
            likelihood = nbinom.pmf(COUNTS, r, r / (r + m)).prod()
            return m ** (m_power + 1) * r**r_power * exp(-(m + r) / 2) * likelihood

        return dblquad(value, 0, inf, 0, inf, epsabs=0, epsrel=1e-9)[0]

    total = integral(0, 0)
    return {name: [integral(a * p, b * p) / total for p in (1, 2)] for name, (a, b) in POWERS.items()}


mp.dps = 30
results = {name: moments(*grid) for name, grid in GRIDS.items()}
for name in ("finer", "wider"):
    check(results["main"], results[name], 1e-14, f"The {name} grid")
check(results["main"], scipy_moments(), 1e-7, "SciPy")

lines = [
    f'  "versions": {json.dumps({name: version(name) for name in ("mpmath", "scipy")})}',
    f'  "counts": {json.dumps(COUNTS)}',
    *(f'  "{name}": {json.dumps([float(v) for v in values])}' for name, values in results["main"].items()),
]
Path(__file__).with_suffix(".json").write_text("{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")
